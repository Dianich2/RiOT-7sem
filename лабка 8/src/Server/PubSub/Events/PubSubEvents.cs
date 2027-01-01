
namespace Server.PubSub.Events;

public sealed class PubSubEvent
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public required string EventType { get; init; }

    public required int EntityId { get; init; }

    public DateTime Timestamp { get; init; } = DateTime.UtcNow;

    public string? ClientId { get; init; }

    public Dictionary<string, string> Data { get; init; } = new();
}
