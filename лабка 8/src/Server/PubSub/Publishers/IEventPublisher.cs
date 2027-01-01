
using Server.PubSub.Brokers;
using Server.PubSub.Events;

namespace Server.PubSub.Publishers;

public interface IEventPublisher
{
    Task<PublicationResult> PublishAsync(
        PubSubEvent eventMessage,
        CancellationToken cancellationToken = default
    );
}
