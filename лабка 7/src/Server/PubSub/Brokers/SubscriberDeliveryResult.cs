
namespace Server.PubSub.Brokers;

public sealed class SubscriberDeliveryResult
{
    public required string SubscriberName { get; init; }

    public required bool Success { get; init; }

    public required int Attempts { get; init; }

    public string? Error { get; init; }

    public required DateTime StartedAt { get; init; }

    public required DateTime CompletedAt { get; init; }
}
