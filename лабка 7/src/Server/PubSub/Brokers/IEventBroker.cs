
using Server.PubSub.Events;
using Server.PubSub.Subscribers;

namespace Server.PubSub.Brokers;

public interface IEventBroker
{
    string Name { get; }

    void Subscribe(string eventType, IEventSubscriber subscriber);

    Task<PublicationResult> PublishAsync(
        PubSubEvent eventMessage,
        CancellationToken cancellationToken = default
    );

    int PendingDeliveryCount { get; }

    Task<int> RetryPendingAsync(
        CancellationToken cancellationToken = default);

}
