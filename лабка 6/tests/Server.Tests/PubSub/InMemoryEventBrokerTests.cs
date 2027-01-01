
using Microsoft.Extensions.Logging.Abstractions;
using Server.PubSub.Brokers;
using Server.PubSub.Events;
using Server.PubSub.Subscribers;
using Xunit;

namespace Server.Tests.PubSub;

public sealed class InMemoryEventBrokerTests
{

    private sealed class TestSubscriber : IEventSubscriber
    {
        private int _receivedCount;
        private int _attemptCount;

        public string Name { get; }

        public bool IsAvailable { get; set; } = true;

        public int ReceivedCount => Volatile.Read(ref _receivedCount);

        public int AttemptCount => Volatile.Read(ref _attemptCount);

        public TestSubscriber(string name)
        {
            Name = name;
        }

        public Task HandleAsync(
            PubSubEvent eventMessage,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            Interlocked.Increment(ref _attemptCount);

            if (!IsAvailable)
                throw new InvalidOperationException("Subscriber is unavailable.");

            Interlocked.Increment(ref _receivedCount);

            return Task.CompletedTask;
        }
    }


    private static InMemoryEventBroker CreateBroker()
    {
        return new InMemoryEventBroker(
            "TestBroker",
            NullLogger<InMemoryEventBroker>.Instance
        );
    }

    [Fact]
    public async Task PublishAsync_DeliversEventToSubscribedSubscriber()
    {
        var broker = CreateBroker();
        var subscriber = new TestSubscriber("TestSubscriber");

        broker.Subscribe(EventTypes.ParticipantRegistered, subscriber);

        var eventMessage = new PubSubEvent
        {
            EventType = EventTypes.ParticipantRegistered,
            EntityId = 1,
            ClientId = "TestClient"
        };

        var result = await broker.PublishAsync(eventMessage);

        Assert.Equal(1, subscriber.ReceivedCount);
        Assert.Equal(1, result.SubscriberCount);
        Assert.Equal(1, result.SuccessCount);
        Assert.Equal(0, result.FailureCount);
        Assert.Equal(eventMessage.Id, result.EventId);
    }

    [Fact]
    public async Task PublishAsync_DoesNotDeliverUnsubscribedEvent()
    {
        var broker = CreateBroker();
        var subscriber = new TestSubscriber("TestSubscriber");

        broker.Subscribe(EventTypes.TicketIssued, subscriber);

        var eventMessage = new PubSubEvent
        {
            EventType = EventTypes.ParticipantRegistered,
            EntityId = 1
        };

        var result = await broker.PublishAsync(eventMessage);

        Assert.Equal(0, subscriber.ReceivedCount);
        Assert.Equal(0, result.SubscriberCount);
        Assert.Equal(0, result.SuccessCount);
        Assert.Equal(0, result.FailureCount);
    }


    [Fact]
    public async Task PublishAsync_DeliversEventToAllSubscribedSubscribers()
    {
        var broker = CreateBroker();

        var firstSubscriber = new TestSubscriber("FirstSubscriber");
        var secondSubscriber = new TestSubscriber("SecondSubscriber");
        var thirdSubscriber = new TestSubscriber("ThirdSubscriber");

        broker.Subscribe(EventTypes.ParticipantRegistered, firstSubscriber);
        broker.Subscribe(EventTypes.ParticipantRegistered, secondSubscriber);
        broker.Subscribe(EventTypes.ParticipantRegistered, thirdSubscriber);

        var eventMessage = new PubSubEvent
        {
            EventType = EventTypes.ParticipantRegistered,
            EntityId = 10,
            ClientId = "TestClient"
        };

        var result = await broker.PublishAsync(eventMessage);

        Assert.Equal(1, firstSubscriber.ReceivedCount);
        Assert.Equal(1, secondSubscriber.ReceivedCount);
        Assert.Equal(1, thirdSubscriber.ReceivedCount);

        Assert.Equal(3, result.SubscriberCount);
        Assert.Equal(3, result.SuccessCount);
        Assert.Equal(0, result.FailureCount);

        Assert.Equal(3, result.Deliveries.Count);
        Assert.All(result.Deliveries, delivery =>
        {
            Assert.True(delivery.Success);
            Assert.Equal(1, delivery.Attempts);
        });
    }


    [Fact]
    public async Task PublishAsync_FailedSubscriberDoesNotBlockOthers()
    {
        var broker = CreateBroker();

        var workingSubscriber = new TestSubscriber("WorkingSubscriber");
        var failedSubscriber = new TestSubscriber("FailedSubscriber")
        {
            IsAvailable = false
        };

        broker.Subscribe(EventTypes.ParticipantRegistered, workingSubscriber);
        broker.Subscribe(EventTypes.ParticipantRegistered, failedSubscriber);

        var eventMessage = new PubSubEvent
        {
            EventType = EventTypes.ParticipantRegistered,
            EntityId = 1
        };

        var result = await broker.PublishAsync(eventMessage);

        Assert.Equal(1, workingSubscriber.ReceivedCount);
        Assert.Equal(0, failedSubscriber.ReceivedCount);
        Assert.Equal(3, failedSubscriber.AttemptCount);

        Assert.Equal(1, result.SuccessCount);
        Assert.Equal(1, result.FailureCount);
        Assert.Equal(1, broker.PendingDeliveryCount);
    }

    [Fact]
    public async Task RetryPendingAsync_DeliversQueuedEventAfterRecovery()
    {
        var broker = CreateBroker();

        var subscriber = new TestSubscriber("RecoveringSubscriber")
        {
            IsAvailable = false
        };

        broker.Subscribe(EventTypes.ParticipantRegistered, subscriber);

        var eventMessage = new PubSubEvent
        {
            EventType = EventTypes.ParticipantRegistered,
            EntityId = 2
        };

        var publishResult = await broker.PublishAsync(eventMessage);

        Assert.Equal(1, publishResult.FailureCount);
        Assert.Equal(3, subscriber.AttemptCount);
        Assert.Equal(1, broker.PendingDeliveryCount);

        subscriber.IsAvailable = true;

        var recoveredCount = await broker.RetryPendingAsync();

        Assert.Equal(1, recoveredCount);
        Assert.Equal(1, subscriber.ReceivedCount);
        Assert.Equal(4, subscriber.AttemptCount);
        Assert.Equal(0, broker.PendingDeliveryCount);
    }

    [Fact]
    public async Task PublishAsync_HandlesConcurrentPublications()
    {
        var broker = CreateBroker();
        var subscriber = new TestSubscriber("ConcurrentSubscriber");

        broker.Subscribe(EventTypes.ParticipantRegistered, subscriber);

        const int eventCount = 10;

        var publishTasks = Enumerable.Range(1, eventCount)
            .Select(i => broker.PublishAsync(new PubSubEvent
            {
                EventType = EventTypes.ParticipantRegistered,
                EntityId = i,
                ClientId = $"Client{i}"
            }))
            .ToArray();

        var results = await Task.WhenAll(publishTasks);

        Assert.Equal(eventCount, subscriber.ReceivedCount);
        Assert.Equal(eventCount, results.Length);

        Assert.All(results, result =>
        {
            Assert.Equal(1, result.SuccessCount);
            Assert.Equal(0, result.FailureCount);
        });

        Assert.Equal(0, broker.PendingDeliveryCount);
    }

}

