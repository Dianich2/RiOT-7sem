
using Microsoft.Extensions.Logging;
using Server.PubSub.Events;

namespace Server.PubSub.Subscribers;

public sealed class LoggerSubscriber : IEventSubscriber
{
    private readonly ILogger<LoggerSubscriber> _logger;

    public string Name => "LoggerSubscriber";

    public LoggerSubscriber(ILogger<LoggerSubscriber> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task HandleAsync(
        PubSubEvent eventMessage,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventMessage);
        cancellationToken.ThrowIfCancellationRequested();

        _logger.LogInformation(
            "Subscriber: {Subscriber} | EventId: {EventId} | EventType: {EventType} | EntityId: {EntityId} | ClientId: {ClientId} | Timestamp: {Timestamp}",
            Name,
            eventMessage.Id,
            eventMessage.EventType,
            eventMessage.EntityId,
            eventMessage.ClientId,
            eventMessage.Timestamp);

        return Task.CompletedTask;
    }
}
