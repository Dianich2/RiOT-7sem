
using Server.PubSub.Events;

namespace Server.PubSub.Subscribers;

public interface IEventSubscriber
{
    string Name { get; }

    Task HandleAsync(
        PubSubEvent eventMessage,
        CancellationToken cancellationToken = default
    );
}
