using Microsoft.EntityFrameworkCore;
using Server.Data;
using Server.PubSub.Brokers;
using Server.PubSub.Publishers;
using Server.PubSub.Subscribers;
using Server.PubSub.Events;
using Server.Consensus.Services;
using System.Text.Json.Serialization;
using Npgsql;
using Microsoft.AspNetCore.Diagnostics;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("PrimaryConnection")
    );
});


builder.Services.AddSingleton<IEventBroker>(serviceProvider =>
    new InMemoryEventBroker(
        BrokerNames.Main,
        serviceProvider.GetRequiredService<ILogger<InMemoryEventBroker>>()
    )
);

builder.Services.AddKeyedSingleton<IEventBroker>(
    BrokerNames.Secondary,
    (serviceProvider, _) =>
        new InMemoryEventBroker(
            BrokerNames.Secondary,
            serviceProvider.GetRequiredService<ILogger<InMemoryEventBroker>>()
        )
);


builder.Services.AddSingleton<IEventPublisher, EventPublisher>();

builder.Services.AddKeyedSingleton<IEventPublisher>(
    BrokerNames.Secondary,
    (serviceProvider, _) =>
        new EventPublisher(
            serviceProvider.GetRequiredKeyedService<IEventBroker>(
                BrokerNames.Secondary
            ),
            serviceProvider.GetRequiredService<ILogger<EventPublisher>>()
        )
);


builder.Services.AddSingleton<LoggerSubscriber>();
builder.Services.AddSingleton<RegistrationSubscriber>();
builder.Services.AddSingleton<NotificationSubscriber>();
builder.Services.AddSingleton<AnalyticsSubscriber>();

builder.Services.AddSingleton<ClusterService>(serviceProvider =>
    new ClusterService(
        Enumerable.Range(1, 5),
        serviceProvider.GetRequiredService<ILogger<ClusterService>>()
    )
);

builder.Services.AddHostedService<LeaderHeartbeatService>();

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(
            new JsonStringEnumConverter());
    });

var app = builder.Build();

app.Logger.LogInformation(
    "Application mode: {Mode}",
    app.Configuration["APP_MODE"] ?? "default");

app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        var exception = context.Features
            .Get<IExceptionHandlerFeature>()?.Error;

        static bool IsDatabaseConnectionError(Exception? error)
        {
            while (error != null)
            {
                if (error is NpgsqlException npgsqlException)
                {
                    if (npgsqlException is PostgresException postgresException)
                    {
                        return postgresException.SqlState == "57P01"
                            || postgresException.SqlState == "57P02"
                            || postgresException.SqlState == "57P03";
                    }

                    return true;
                }

                error = error.InnerException;
            }

            return false;
        }

        if (IsDatabaseConnectionError(exception))
        {
            context.Response.StatusCode =
                StatusCodes.Status503ServiceUnavailable;

            await context.Response.WriteAsJsonAsync(new
            {
                message = "Database is temporarily unavailable."
            });

            return;
        }

        context.Response.StatusCode =
            StatusCodes.Status500InternalServerError;

        await context.Response.WriteAsJsonAsync(new
        {
            message = "Internal server error."
        });
    });
});

var broker = app.Services.GetRequiredService<IEventBroker>();
var secondaryBroker =
    app.Services.GetRequiredKeyedService<IEventBroker>(
        BrokerNames.Secondary
    );

var loggerSubscriber =
    app.Services.GetRequiredService<LoggerSubscriber>();

var registrationSubscriber =
    app.Services.GetRequiredService<RegistrationSubscriber>();

var notificationSubscriber =
    app.Services.GetRequiredService<NotificationSubscriber>();

var analyticsSubscriber =
    app.Services.GetRequiredService<AnalyticsSubscriber>();

broker.Subscribe(EventTypes.ParticipantRegistered, loggerSubscriber);
broker.Subscribe(EventTypes.RegistrationCancelled, loggerSubscriber);
broker.Subscribe(EventTypes.TicketIssued, loggerSubscriber);

broker.Subscribe(EventTypes.ParticipantRegistered, registrationSubscriber);

broker.Subscribe(EventTypes.ParticipantRegistered, notificationSubscriber);
broker.Subscribe(EventTypes.RegistrationCancelled, notificationSubscriber);
broker.Subscribe(EventTypes.TicketIssued, notificationSubscriber);

broker.Subscribe(EventTypes.ParticipantRegistered, analyticsSubscriber);
broker.Subscribe(EventTypes.RegistrationCancelled, analyticsSubscriber);
broker.Subscribe(EventTypes.TicketIssued, analyticsSubscriber);


secondaryBroker.Subscribe(EventTypes.ParticipantRegistered, loggerSubscriber);
secondaryBroker.Subscribe(EventTypes.RegistrationCancelled, loggerSubscriber);
secondaryBroker.Subscribe(EventTypes.TicketIssued, loggerSubscriber);

secondaryBroker.Subscribe(EventTypes.ParticipantRegistered, analyticsSubscriber);
secondaryBroker.Subscribe(EventTypes.RegistrationCancelled, analyticsSubscriber);
secondaryBroker.Subscribe(EventTypes.TicketIssued, analyticsSubscriber);

app.MapGet("/api/diagnostics/instance", () =>
{
    return Results.Text(Environment.MachineName);
});

app.MapGet("/api/diagnostics/balance", async (int? count) =>
{
    var requestCount = Math.Clamp(count ?? 30, 1, 1000);
    const string serviceUrl =
        "http://riot-server:8080/api/diagnostics/instance";

    using var handler = new SocketsHttpHandler
    {
        UseProxy = false
    };

    using var client = new HttpClient(handler)
    {
        Timeout = TimeSpan.FromSeconds(5)
    };

    var distribution = new Dictionary<string, int>();

    for (var i = 0; i < requestCount; i++)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            serviceUrl
        );

        request.Headers.ConnectionClose = true;

        using var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();

        var podName = (await response.Content.ReadAsStringAsync())
            .Trim();

        distribution.TryGetValue(podName, out var currentCount);
        distribution[podName] = currentCount + 1;
    }

    return Results.Ok(new
    {
        totalRequests = requestCount,
        service = "riot-server",
        distribution
    });
});

app.MapGet("/", () => "Server is running");
app.MapControllers();

app.Run();

public partial class Program { }