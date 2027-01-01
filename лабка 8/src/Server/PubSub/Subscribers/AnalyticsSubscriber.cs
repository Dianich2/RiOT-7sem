
using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Server.PubSub.Events;

namespace Server.PubSub.Subscribers;

public sealed class AnalyticsSubscriber : IEventSubscriber
{
    private readonly ConcurrentDictionary<string, int> _eventCounts = new();

    private readonly ILogger<AnalyticsSubscriber> _logger;

    public string Name => "AnalyticsSubscriber";

    public AnalyticsSubscriber(ILogger<AnalyticsSubscriber> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task HandleAsync(
        PubSubEvent eventMessage,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventMessage);
        cancellationToken.ThrowIfCancellationRequested();

        int count = _eventCounts.AddOrUpdate(
            eventMessage.EventType,
            1,
            (_, currentCount) => currentCount + 1
        );

        _logger.LogInformation(
            "Subscriber: {Subscriber} | EventType: {EventType} | Total: {Count} | SUCCESS",
            Name,
            eventMessage.EventType,
            count);

        return Task.CompletedTask;
    }

    public IReadOnlyDictionary<string, int> GetStatistics()
    {
        return new Dictionary<string, int>(_eventCounts);
    }
}
