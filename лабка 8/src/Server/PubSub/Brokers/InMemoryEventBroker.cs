
using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Server.PubSub.Events;
using Server.PubSub.Subscribers;

namespace Server.PubSub.Brokers;

public sealed class InMemoryEventBroker : IEventBroker
{
    private const int MaxAttempts = 3;

    private readonly ConcurrentDictionary<string,
        ConcurrentDictionary<string, IEventSubscriber>> _subscriptions = new();

    private readonly ILogger<InMemoryEventBroker> _logger;

    public string Name { get; }

    private readonly ConcurrentQueue<PendingDelivery> _pendingDeliveries = new();

    public int PendingDeliveryCount => _pendingDeliveries.Count;

    private readonly SemaphoreSlim _retrySemaphore = new(1, 1);

    public InMemoryEventBroker(
        string name,
        ILogger<InMemoryEventBroker> logger)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Broker name is required.", nameof(name));

        Name = name;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public void Subscribe(string eventType, IEventSubscriber subscriber)
    {
        if (string.IsNullOrWhiteSpace(eventType))
            throw new ArgumentException("Event type is required.", nameof(eventType));

        ArgumentNullException.ThrowIfNull(subscriber);

        if (string.IsNullOrWhiteSpace(subscriber.Name))
            throw new ArgumentException("Subscriber name is required.", nameof(subscriber));

        var subscribers = _subscriptions.GetOrAdd(
            eventType,
            _ => new ConcurrentDictionary<string, IEventSubscriber>()
        );

        if (!subscribers.TryAdd(subscriber.Name, subscriber))
            throw new InvalidOperationException(
                $"Subscriber '{subscriber.Name}' is already registered for '{eventType}'."
            );

        _logger.LogInformation(
            "Broker {Broker} | SUBSCRIBE | EventType: {EventType} | Subscriber: {Subscriber}",
            Name, eventType, subscriber.Name);
    }

    public async Task<PublicationResult> PublishAsync(
        PubSubEvent eventMessage,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventMessage);

        if (string.IsNullOrWhiteSpace(eventMessage.EventType))
            throw new ArgumentException("Event type is required.");

        cancellationToken.ThrowIfCancellationRequested();

        _logger.LogInformation(
            "Broker {Broker} | EVENT RECEIVED | EventId: {EventId} | EventType: {EventType}",
            Name, eventMessage.Id, eventMessage.EventType);

        if (!_subscriptions.TryGetValue(eventMessage.EventType, out var subscribers))
            return CreateResult(eventMessage.Id, Array.Empty<SubscriberDeliveryResult>());

        var deliveryTasks = subscribers.Values
            .Select(subscriber => DeliverAsync(subscriber, eventMessage, cancellationToken))
            .ToArray();

        var deliveries = await Task.WhenAll(deliveryTasks);

        return CreateResult(eventMessage.Id, deliveries);
    }

    private async Task<SubscriberDeliveryResult> DeliverAsync(
        IEventSubscriber subscriber,
        PubSubEvent eventMessage,
        CancellationToken cancellationToken,
        bool enqueueOnFailure = true)
    {
        var startedAt = DateTime.UtcNow;

        for (int attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                _logger.LogInformation(
                    "Broker {Broker} | DELIVERY | Subscriber: {Subscriber} | Attempt: {Attempt}",
                    Name, subscriber.Name, attempt);

                await subscriber.HandleAsync(eventMessage, cancellationToken);

                _logger.LogInformation(
                    "Broker {Broker} | SUCCESS | Subscriber: {Subscriber}",
                    Name, subscriber.Name);

                return new SubscriberDeliveryResult
                {
                    SubscriberName = subscriber.Name,
                    Success = true,
                    Attempts = attempt,
                    StartedAt = startedAt,
                    CompletedAt = DateTime.UtcNow
                };
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Broker {Broker} | DELIVERY FAILED | Subscriber: {Subscriber} | Attempt: {Attempt}",
                    Name, subscriber.Name, attempt);



                if (attempt == MaxAttempts)
                {
                    if (enqueueOnFailure)
                    {
                        var pendingDelivery = new PendingDelivery
                        {
                            EventMessage = eventMessage,
                            Subscriber = subscriber,
                            QueuedAt = DateTime.UtcNow,
                            PreviousAttempts = attempt
                        };

                        _pendingDeliveries.Enqueue(pendingDelivery);

                        _logger.LogWarning(
                            "Broker {Broker} | QUEUED | EventId: {EventId} | Subscriber: {Subscriber} | PendingCount: {PendingCount}",
                            Name,
                            eventMessage.Id,
                            subscriber.Name,
                            _pendingDeliveries.Count);
                    }

                    return new SubscriberDeliveryResult
                    {
                        SubscriberName = subscriber.Name,
                        Success = false,
                        Attempts = attempt,
                        Error = ex.Message,
                        StartedAt = startedAt,
                        CompletedAt = DateTime.UtcNow
                    };
                }

                await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
            }
        }

        throw new InvalidOperationException("Unexpected delivery state.");
    }

    private PublicationResult CreateResult(
        Guid eventId,
        IReadOnlyList<SubscriberDeliveryResult> deliveries)
    {
        return new PublicationResult
        {
            EventId = eventId,
            BrokerName = Name,
            SubscriberCount = deliveries.Count,
            SuccessCount = deliveries.Count(d => d.Success),
            FailureCount = deliveries.Count(d => !d.Success),
            Deliveries = deliveries
        };
    }


    public async Task<int> RetryPendingAsync(
        CancellationToken cancellationToken = default)
    {
        await _retrySemaphore.WaitAsync(cancellationToken);

        try
        {
            int pendingCount = _pendingDeliveries.Count;
            int successCount = 0;

            for (int i = 0; i < pendingCount; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!_pendingDeliveries.TryDequeue(out var pendingDelivery))
                {
                    break;
                }

                try
                {
                    var result = await DeliverAsync(
                        pendingDelivery.Subscriber,
                        pendingDelivery.EventMessage,
                        cancellationToken,
                        enqueueOnFailure: false);

                    if (result.Success)
                    {
                        successCount++;

                        _logger.LogInformation(
                            "Broker {Broker} | RECOVERED | EventId: {EventId} | Subscriber: {Subscriber}",
                            Name,
                            pendingDelivery.EventMessage.Id,
                            pendingDelivery.Subscriber.Name);
                    }
                    else
                    {
                        _pendingDeliveries.Enqueue(pendingDelivery);
                    }
                }
                catch
                {
                    _pendingDeliveries.Enqueue(pendingDelivery);
                    throw;
                }
            }

            return successCount;
        }
        finally
        {
            _retrySemaphore.Release();
        }
    }

}
