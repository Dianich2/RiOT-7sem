
namespace Server.PubSub.Brokers;

public sealed class PublicationResult
{
    public required Guid EventId { get; init; }

    public required string BrokerName { get; init; }

    public int SubscriberCount { get; init; }

    public int SuccessCount { get; init; }

    public int FailureCount { get; init; }

    public IReadOnlyList<SubscriberDeliveryResult> Deliveries { get; init; }
        = Array.Empty<SubscriberDeliveryResult>();
}
