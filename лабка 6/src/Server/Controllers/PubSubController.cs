
using Microsoft.AspNetCore.Mvc;
using Server.PubSub.Events;
using Server.PubSub.Publishers;
using Server.PubSub.Subscribers;
using Microsoft.Extensions.DependencyInjection;
using Server.PubSub.Brokers;

namespace Server.Controllers;

[ApiController]
[Route("api/pubsub")]
public sealed class PubSubController : ControllerBase
{
    private readonly IEventPublisher _publisher;
    private readonly RegistrationSubscriber _registrationSubscriber;
    private readonly AnalyticsSubscriber _analyticsSubscriber;
    private readonly IEventPublisher _secondaryPublisher;
    private readonly IEventBroker _mainBroker;
    private readonly IEventBroker _secondaryBroker;

    public PubSubController(
        IEventPublisher publisher,
        RegistrationSubscriber registrationSubscriber,
        AnalyticsSubscriber analyticsSubscriber,
        [FromKeyedServices(BrokerNames.Secondary)] IEventPublisher secondaryPublisher,
        IEventBroker mainBroker,
        [FromKeyedServices(BrokerNames.Secondary)] IEventBroker secondaryBroker)
    {
        _publisher = publisher;
        _registrationSubscriber = registrationSubscriber;
        _analyticsSubscriber = analyticsSubscriber;
        _secondaryPublisher = secondaryPublisher;
        _mainBroker = mainBroker;
        _secondaryBroker = secondaryBroker;
    }

    [HttpPost("publish")]
    public async Task<IActionResult> Publish(
        [FromBody] PubSubEvent eventMessage,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await _publisher.PublishAsync(
                eventMessage,
                cancellationToken);

            return Ok(result);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return StatusCode(503, new
            {
                Message = "Publication was cancelled."
            });
        }
        catch (Exception)
        {
            return StatusCode(503, new
            {
                Message = "Event publication failed."
            });
        }
    }


    [HttpPost("publish/secondary")]
    public async Task<IActionResult> PublishToSecondary(
        [FromBody] PubSubEvent eventMessage,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await _secondaryPublisher.PublishAsync(
                eventMessage,
                cancellationToken
            );

            return Ok(result);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            return StatusCode(503, new
            {
                Message = "Publication was cancelled."
            });
        }
        catch (Exception)
        {
            return StatusCode(503, new
            {
                Message = "Event publication failed."
            });
        }
    }



    [HttpGet("subscribers/registration/status")]
    public IActionResult GetRegistrationSubscriberStatus()
    {
        return Ok(new
        {
            Subscriber = _registrationSubscriber.Name,
            Availability = _registrationSubscriber.IsAvailable
                ? "AVAILABLE"
                : "UNAVAILABLE",
            ProcessedCount = _registrationSubscriber.ProcessedCount
        });
    }

    [HttpPost("subscribers/registration/availability")]
    public IActionResult SetRegistrationSubscriberAvailability(
        [FromQuery] bool available)
    {
        _registrationSubscriber.SetAvailability(available);

        return Ok(new
        {
            Subscriber = _registrationSubscriber.Name,
            Availability = _registrationSubscriber.IsAvailable
                ? "AVAILABLE"
                : "UNAVAILABLE"
        });
    }


    [HttpGet("analytics")]
    public IActionResult GetAnalytics()
    {
        return Ok(new
        {
            Subscriber = _analyticsSubscriber.Name,
            Statistics = _analyticsSubscriber.GetStatistics()
        });
    }


    [HttpGet("brokers/queues")]
    public IActionResult GetBrokerQueues()
    {
        return Ok(new
        {
            MainBroker = new
            {
                Name = _mainBroker.Name,
                PendingCount = _mainBroker.PendingDeliveryCount
            },
            SecondaryBroker = new
            {
                Name = _secondaryBroker.Name,
                PendingCount = _secondaryBroker.PendingDeliveryCount
            }
        });
    }


    [HttpPost("brokers/main/retry")]
    public async Task<IActionResult> RetryMainBroker(
        CancellationToken cancellationToken)
    {
        var recoveredCount =
            await _mainBroker.RetryPendingAsync(cancellationToken);

        return Ok(new
        {
            Broker = _mainBroker.Name,
            RecoveredCount = recoveredCount,
            PendingCount = _mainBroker.PendingDeliveryCount
        });
    }

    [HttpPost("brokers/secondary/retry")]
    public async Task<IActionResult> RetrySecondaryBroker(
        CancellationToken cancellationToken)
    {
        var recoveredCount =
            await _secondaryBroker.RetryPendingAsync(cancellationToken);

        return Ok(new
        {
            Broker = _secondaryBroker.Name,
            RecoveredCount = recoveredCount,
            PendingCount = _secondaryBroker.PendingDeliveryCount
        });
    }



}
