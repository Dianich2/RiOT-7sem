
using Microsoft.Extensions.Logging;
using Server.PubSub.Brokers;
using Server.PubSub.Events;

namespace Server.PubSub.Publishers;

public sealed class EventPublisher : IEventPublisher
{
    private readonly IEventBroker _broker;
    private readonly ILogger<EventPublisher> _logger;

    public EventPublisher(
        IEventBroker broker,
        ILogger<EventPublisher> logger)
    {
        _broker = broker ?? throw new ArgumentNullException(nameof(broker));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<PublicationResult> PublishAsync(
        PubSubEvent eventMessage,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventMessage);

        _logger.LogInformation(
            "Publisher | PUBLISH | EventId: {EventId} | EventType: {EventType} | ClientId: {ClientId}",
            eventMessage.Id,
            eventMessage.EventType,
            eventMessage.ClientId);

        try
        {
            var result = await _broker.PublishAsync(
                eventMessage,
                cancellationToken);

            _logger.LogInformation(
                "Publisher | RESULT | Broker: {Broker} | Subscribers: {Subscribers} | Success: {Success} | Failed: {Failed}",
                result.BrokerName,
                result.SubscriberCount,
                result.SuccessCount,
                result.FailureCount);

            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Publisher | FAILED | EventId: {EventId} | EventType: {EventType}",
                eventMessage.Id,
                eventMessage.EventType);

            throw;
        }
    }
}
