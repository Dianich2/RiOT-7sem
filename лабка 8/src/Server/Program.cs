using Microsoft.EntityFrameworkCore;
using Server.Data;
using Server.Services;
using Server.PubSub.Brokers;
using Server.PubSub.Publishers;
using Server.PubSub.Subscribers;
using Server.PubSub.Events;
using Server.Consensus.Services;
using System.Text.Json.Serialization;
using Npgsql;
using Microsoft.AspNetCore.Diagnostics;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<DatabaseManager>();
builder.Services.AddSingleton<ReplicationService>();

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

app.MapGet("/", () => "Server is running");
app.MapControllers();

app.Run();

public partial class Program { }