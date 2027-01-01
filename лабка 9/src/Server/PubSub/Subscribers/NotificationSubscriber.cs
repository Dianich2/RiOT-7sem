
using Microsoft.Extensions.Logging;
using Server.PubSub.Events;

namespace Server.PubSub.Subscribers;

public sealed class NotificationSubscriber : IEventSubscriber
{
    private readonly ILogger<NotificationSubscriber> _logger;

    public string Name => "NotificationSubscriber";

    public NotificationSubscriber(
        ILogger<NotificationSubscriber> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task HandleAsync(
        PubSubEvent eventMessage,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventMessage);
        cancellationToken.ThrowIfCancellationRequested();

        await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);

        eventMessage.Data.TryGetValue("EventId", out var eventId);
        eventMessage.Data.TryGetValue("ParticipantId", out var participantId);

        _logger.LogInformation(
            "Subscriber: {Subscriber} | NOTIFICATION | EventType: {EventType} | EntityId: {EntityId} | EventId: {EventId} | ParticipantId: {ParticipantId} | SUCCESS",
            Name,
            eventMessage.EventType,
            eventMessage.EntityId,
            eventId,
            participantId);
    }
}
