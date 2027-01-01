
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Server.Data;
using Server.Models;
using Server.Services;

namespace Server.Tests;

public class ReplicationTests
{
    private sealed class TestEnvironment : IDisposable
    {
        private readonly SqliteConnection _primaryConnection;
        private readonly SqliteConnection _replicaConnection;

        private readonly DbContextOptions<AppDbContext> _primaryOptions;
        private readonly DbContextOptions<AppDbContext> _replicaOptions;

        public DatabaseManager Manager { get; }
        public ReplicationService Replication { get; }

        public TestEnvironment()
        {
            _primaryConnection = new SqliteConnection("Data Source=:memory:");
            _replicaConnection = new SqliteConnection("Data Source=:memory:");

            _primaryConnection.Open();
            _replicaConnection.Open();

            _primaryOptions = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(_primaryConnection)
                .Options;

            _replicaOptions = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(_replicaConnection)
                .Options;

            Manager = new DatabaseManager(
                () => new AppDbContext(_primaryOptions),
                () => new AppDbContext(_replicaOptions)
            );

            Replication = new ReplicationService(
                NullLogger<ReplicationService>.Instance,
                Manager
            );

            using var primary = Manager.CreatePrimaryContext();
            using var replica = Manager.CreateReplicaContext();

            primary.Database.EnsureCreated();
            replica.Database.EnsureCreated();

            Seed(primary);
            Seed(replica);

            Manager.SetReplicaSynchronized(true);
        }

        private static void Seed(AppDbContext context)
        {
            context.Venues.Add(new Venue
            {
                Id = 1,
                Name = "Test Venue",
                Address = "Test Address"
            });

            context.Participants.AddRange(
                new Participant
                {
                    Id = 1,
                    Name = "Participant 1",
                    Email = "participant1@test.com"
                },
                new Participant
                {
                    Id = 2,
                    Name = "Participant 2",
                    Email = "participant2@test.com"
                }
            );

            context.Events.Add(new Event
            {
                Id = 1,
                Name = "Test Event",
                Description = "Replication test",
                Date = new DateTime(2026, 10, 12),
                ParticipantCount = 3,
                RegistrationCount = 0,
                VenueId = 1
            });

            context.SaveChanges();
        }

        public AppDbContext Primary() => Manager.CreatePrimaryContext();

        public AppDbContext Replica() => Manager.CreateReplicaContext();

        public void Dispose()
        {
            _primaryConnection.Dispose();
            _replicaConnection.Dispose();
        }
    }

    [Fact]
    public async Task InitialDatabasesAreEqual()
    {
        using var env = new TestEnvironment();
        await using var primary = env.Primary();
        await using var replica = env.Replica();

        var p = await primary.Events.SingleAsync();
        var r = await replica.Events.SingleAsync();

        Assert.Equal(p.Id, r.Id);
        Assert.Equal(p.Name, r.Name);
        Assert.Equal(p.ParticipantCount, r.ParticipantCount);
        Assert.Equal(p.RegistrationCount, r.RegistrationCount);
    }

    [Fact]
    public async Task ReplicationCopiesChangedEvent()
    {
        using var env = new TestEnvironment();

        await using (var primary = env.Primary())
        {
            var ev = await primary.Events.SingleAsync();
            ev.RegistrationCount = 1;
            await primary.SaveChangesAsync();
        }

        await env.Replication.ReplicateEventAsync(1);

        await using var replica = env.Replica();
        var replicated = await replica.Events.SingleAsync();

        Assert.Equal(1, replicated.RegistrationCount);
        Assert.Equal(2, replicated.ParticipantCount - replicated.RegistrationCount);
    }

    [Fact]
    public async Task ReplicationCopiesRegistration()
    {
        using var env = new TestEnvironment();

        int registrationId;

        await using (var primary = env.Primary())
        {
            primary.Registrations.Add(new Registration
            {
                EventId = 1,
                ParticipantId = 1
            });

            var ev = await primary.Events.SingleAsync();
            ev.RegistrationCount = 1;

            await primary.SaveChangesAsync();

            registrationId = await primary.Registrations
                .Select(r => r.Id)
                .SingleAsync();
        }

        await using (var checkPrimary = env.Primary())
        {
            var count = await checkPrimary.Events
                .Where(e => e.Id == 1)
                .Select(e => e.RegistrationCount)
                .SingleAsync();

            Assert.Equal(1, count);
        }

        await env.Replication.ReplicateEventAsync(1);

        await using var replica = env.Replica();

        var registration = await replica.Registrations.SingleAsync();

        Assert.Equal(registrationId, registration.Id);
        Assert.Equal(1, registration.EventId);
        Assert.Equal(1, registration.ParticipantId);
        Assert.Equal(1, (await replica.Events.SingleAsync()).RegistrationCount);
    }

    [Fact]
    public async Task RepeatedReplicationDoesNotDuplicateRegistrations()
    {
        using var env = new TestEnvironment();

        await using (var primary = env.Primary())
        {
            primary.Registrations.Add(new Registration
            {
                EventId = 1,
                ParticipantId = 1
            });

            var ev = await primary.Events.SingleAsync();
            ev.RegistrationCount = 1;

            await primary.SaveChangesAsync();
        }

        await env.Replication.ReplicateEventAsync(1);
        await env.Replication.ReplicateEventAsync(1);

        await using var replica = env.Replica();

        Assert.Equal(1, await replica.Registrations.CountAsync());
    }

    [Fact]
    public async Task PrimaryFailureSwitchesToReplica()
    {
        using var env = new TestEnvironment();

        env.Manager.SetTestAvailability(
            primaryAvailable: false,
            replicaAvailable: true
        );

        var available = await env.Manager.CheckAndFailoverAsync();

        Assert.True(available);
        Assert.Equal("Replica", env.Manager.ActiveDatabase);
    }

    [Fact]
    public async Task OutdatedReplicaCannotBeActivated()
    {
        using var env = new TestEnvironment();

        env.Manager.SetReplicaSynchronized(false);

        env.Manager.SetTestAvailability(
            primaryAvailable: false,
            replicaAvailable: true
        );

        var available = await env.Manager.CheckAndFailoverAsync();

        Assert.False(available);
        Assert.Equal("Primary", env.Manager.ActiveDatabase);
    }

    [Fact]
    public async Task BothDatabasesUnavailableReturnsFalse()
    {
        using var env = new TestEnvironment();

        env.Manager.SetTestAvailability(
            primaryAvailable: false,
            replicaAvailable: false
        );

        var available = await env.Manager.CheckAndFailoverAsync();

        Assert.False(available);
    }

    [Fact]
    public async Task ReverseReplicationRestoresPrimary()
    {
        using var env = new TestEnvironment();

        await using (var replica = env.Replica())
        {
            var ev = await replica.Events.SingleAsync();
            ev.RegistrationCount = 2;

            await replica.SaveChangesAsync();
        }

        await env.Replication.ReplicateEventAsync(1, fromReplica: true);

        await using var primary = env.Primary();
        var restored = await primary.Events.SingleAsync();

        Assert.Equal(2, restored.RegistrationCount);
    }

    [Fact]
    public async Task RegistrationDuringFailoverIsPreservedAfterRecovery()
    {
        using var env = new TestEnvironment();

        env.Manager.SetTestAvailability(
            primaryAvailable: false,
            replicaAvailable: true
        );

        Assert.True(await env.Manager.CheckAndFailoverAsync());
        Assert.Equal("Replica", env.Manager.ActiveDatabase);

        int registrationId;

        await using (var active = env.Manager.CreateActiveContext())
        {
            var ev = await active.Events.SingleAsync();
            ev.RegistrationCount++;

            active.Registrations.Add(new Registration
            {
                EventId = 1,
                ParticipantId = 2
            });

            await active.SaveChangesAsync();

            registrationId = await active.Registrations
                .Select(r => r.Id)
                .SingleAsync();
        }

        // Primary снова доступна.
        env.Manager.SetTestAvailability(
            primaryAvailable: true,
            replicaAvailable: true
        );

        // Обратная синхронизация Replica -> Primary.
        await env.Replication.ReplicateEventAsync(1, fromReplica: true);

        env.Manager.SwitchToPrimary();

        await using var primary = env.Primary();
        await using var replica = env.Replica();

        var primaryEvent = await primary.Events.SingleAsync();
        var replicaEvent = await replica.Events.SingleAsync();

        Assert.Equal("Primary", env.Manager.ActiveDatabase);
        Assert.Equal(replicaEvent.RegistrationCount, primaryEvent.RegistrationCount);
        Assert.Equal(1, primaryEvent.RegistrationCount);

        var restored = await primary.Registrations.SingleAsync();

        Assert.Equal(registrationId, restored.Id);
        Assert.Equal(2, restored.ParticipantId);
        Assert.Equal(
            await primary.Registrations.CountAsync(),
            await replica.Registrations.CountAsync()
        );
    }
}
