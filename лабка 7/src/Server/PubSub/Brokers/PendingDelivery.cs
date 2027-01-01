
using Server.PubSub.Events;
using Server.PubSub.Subscribers;

namespace Server.PubSub.Brokers;

public sealed class PendingDelivery
{
    public required PubSubEvent EventMessage { get; init; }

    public required IEventSubscriber Subscriber { get; init; }

    public required DateTime QueuedAt { get; init; }

    public required int PreviousAttempts { get; init; }
}
