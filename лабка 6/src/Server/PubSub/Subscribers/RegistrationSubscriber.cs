
using Microsoft.Extensions.Logging;
using Server.PubSub.Events;

namespace Server.PubSub.Subscribers;

public sealed class RegistrationSubscriber : IEventSubscriber
{
    private readonly ILogger<RegistrationSubscriber> _logger;

    private int _processedCount;
    private int _isAvailable = 1;

    public bool IsAvailable => Volatile.Read(ref _isAvailable) == 1;

    public string Name => "RegistrationSubscriber";

    public int ProcessedCount => Volatile.Read(ref _processedCount);

    public RegistrationSubscriber(ILogger<RegistrationSubscriber> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task HandleAsync(
        PubSubEvent eventMessage,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventMessage);
        cancellationToken.ThrowIfCancellationRequested();

        if (!IsAvailable)
        {
            throw new InvalidOperationException(
                $"Subscriber '{Name}' is unavailable.");
        }

        await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);

        int count = Interlocked.Increment(ref _processedCount);

        _logger.LogInformation(
            "Subscriber: {Subscriber} | EventType: {EventType} | EntityId: {EntityId} | ProcessedCount: {Count} | SUCCESS",
            Name,
            eventMessage.EventType,
            eventMessage.EntityId,
            count);
    }

    public void SetAvailability(bool available)
    {
        Interlocked.Exchange(ref _isAvailable, available ? 1 : 0);

        _logger.LogWarning(
            "Subscriber: {Subscriber} | Availability: {Availability}",
            Name,
            available ? "AVAILABLE" : "UNAVAILABLE");
    }
}
