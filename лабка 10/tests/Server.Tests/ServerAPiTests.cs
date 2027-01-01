namespace Server.Tests;

using Microsoft.AspNetCore.Mvc.Testing;
using System.Net;
using System.Net.Http.Json;
using Server.Data;
using Microsoft.Extensions.DependencyInjection;
using Server.Models;
using Microsoft.EntityFrameworkCore;
using Server.Contracts;

public class ServerApiTests
{
    // тут в целом тестик на то, что метод работает на 1 клиенте
    [Fact]
    public async Task OneClientReturns201()
    {
        // arrange
        using var factory = new CustomWebApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();

        var newVenue = new Venue
        {
            Name = "Test Venue",
            Address = "Test address Venue"
        };
        db.Venues.Add(newVenue);

        var newEvent = new Event
        {
            Name = "Test Event",
            Description = "Event for tests",
            Date = new DateTime(2026, 9, 20),
            ParticipantCount = 2,
            RegistrationCount = 0,
            Venue = newVenue
        };
        db.Events.Add(newEvent);

        var newParticipant = new Participant
        {
            Name = "Test participant",
            Email = "testParticipant@gmail.com"
        };
        db.Participants.Add(newParticipant);

        await db.SaveChangesAsync();

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Client-Name", "TestClient");

        var req = new
        {
            EventId = newEvent.Id,
            ParticipantId = newParticipant.Id
        };

        // act
        var response = await client.PostAsJsonAsync(
            "/api/registrations",
            req
        );

        // assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    // тут тестик на то, что у нас могут обрабатываться оба клинета, когда у нас хватает мест для обоих
    [Fact]
    public async Task TwoClientsAreHandled()
    {
        // arrange
        using var factory = new CustomWebApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();

        var newVenue = new Venue
        {
            Name = "Test Venue",
            Address = "Test address Venue"
        };
        db.Venues.Add(newVenue);

        var newEvent = new Event
        {
            Name = "Test Event",
            Description = "Event for tests",
            Date = new DateTime(2026, 9, 20),
            ParticipantCount = 2,
            RegistrationCount = 0,
            Venue = newVenue
        };
        db.Events.Add(newEvent);

        var newParticipant1 = new Participant
        {
            Name = "Test participant1",
            Email = "testParticipant1@gmail.com"
        };
        db.Participants.Add(newParticipant1);

        var newParticipant2 = new Participant
        {
            Name = "Test participant2",
            Email = "testParticipant2@gmail.com"
        };
        db.Participants.Add(newParticipant2);

        await db.SaveChangesAsync();

        var client1 = factory.CreateClient();
        client1.DefaultRequestHeaders.Add("X-Client-Name", "TestClient1");

        var client2 = factory.CreateClient();
        client2.DefaultRequestHeaders.Add("X-Client-Name", "TestClient2");

        var req1 = new
        {
            EventId = newEvent.Id,
            ParticipantId = newParticipant1.Id
        };

        var req2 = new
        {
            EventId = newEvent.Id,
            ParticipantId = newParticipant2.Id
        };

        var task1 = client1.PostAsJsonAsync(
            "/api/registrations",
            req1
        );

        var task2 = client2.PostAsJsonAsync(
            "/api/registrations",
            req2
        );

        // act
        var responses = await Task.WhenAll(task1, task2);

        // assert
        Assert.Equal(HttpStatusCode.Created, responses[0].StatusCode);
        Assert.Equal(HttpStatusCode.Created, responses[1].StatusCode);
    }

    // тут тестик показывает что мы действительно обрабатываем запросы клиентов параллельно
    [Fact]
    public async Task TwoClientsAreHandledInParallel()
    {
        // arrange
        using var factory = new CustomWebApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();

        var newVenue = new Venue
        {
            Name = "Test Venue",
            Address = "Test address Venue"
        };
        db.Venues.Add(newVenue);

        var newEvent = new Event
        {
            Name = "Test Event",
            Description = "Event for tests",
            Date = new DateTime(2026, 9, 20),
            ParticipantCount = 2,
            RegistrationCount = 0,
            Venue = newVenue
        };
        db.Events.Add(newEvent);

        var newParticipant1 = new Participant
        {
            Name = "Test participant1",
            Email = "testParticipant1@gmail.com"
        };
        db.Participants.Add(newParticipant1);

        var newParticipant2 = new Participant
        {
            Name = "Test participant2",
            Email = "testParticipant2@gmail.com"
        };
        db.Participants.Add(newParticipant2);

        await db.SaveChangesAsync();

        var client1 = factory.CreateClient();
        client1.DefaultRequestHeaders.Add("X-Client-Name", "TestClient1");

        var client2 = factory.CreateClient();
        client2.DefaultRequestHeaders.Add("X-Client-Name", "TestClient2");

        var req1 = new
        {
            EventId = newEvent.Id,
            ParticipantId = newParticipant1.Id
        };

        var req2 = new
        {
            EventId = newEvent.Id,
            ParticipantId = newParticipant2.Id
        };

        // act
        var task1 = client1.PostAsJsonAsync(
            "/api/registrations",
            req1
        );

        await Task.Delay(20);
        Assert.False(task1.IsCompleted);

        var task2 = client2.PostAsJsonAsync(
            "/api/registrations",
            req2
        );

        var responses = await Task.WhenAll(task1, task2);

        // assert
        Assert.Equal(HttpStatusCode.Created, responses[0].StatusCode);
        Assert.Equal(HttpStatusCode.Created, responses[1].StatusCode);
    }

    // а вот тут тестик на проверку как раз нашего лока
    [Fact]
    public async Task SynchronizationAllowsOnlyOneRegistrationForOneSeat()
    {
        // arrange
        using var factory = new CustomWebApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();

        var newVenue = new Venue
        {
            Name = "Test Venue",
            Address = "Test address Venue"
        };
        db.Venues.Add(newVenue);

        var newEvent = new Event
        {
            Name = "Test Event",
            Description = "Event for tests",
            Date = new DateTime(2026, 9, 20),
            ParticipantCount = 1,
            RegistrationCount = 0,
            Venue = newVenue
        };
        db.Events.Add(newEvent);

        var newParticipant1 = new Participant
        {
            Name = "Test participant1",
            Email = "testParticipant1@gmail.com"
        };
        db.Participants.Add(newParticipant1);

        var newParticipant2 = new Participant
        {
            Name = "Test participant2",
            Email = "testParticipant2@gmail.com"
        };
        db.Participants.Add(newParticipant2);

        await db.SaveChangesAsync();

        var client1 = factory.CreateClient();
        client1.DefaultRequestHeaders.Add("X-Client-Name", "TestClient1");

        var client2 = factory.CreateClient();
        client2.DefaultRequestHeaders.Add("X-Client-Name", "TestClient2");

        var req1 = new
        {
            EventId = newEvent.Id,
            ParticipantId = newParticipant1.Id
        };

        var req2 = new
        {
            EventId = newEvent.Id,
            ParticipantId = newParticipant2.Id
        };

        // act
        var task1 = client1.PostAsJsonAsync(
            "/api/registrations",
            req1
        );

        var task2 = client2.PostAsJsonAsync(
            "/api/registrations",
            req2
        );

        var responses = await Task.WhenAll(task1, task2);

        // assert

        var createdCount = responses.Count(
            response => response.StatusCode == HttpStatusCode.Created
        );

        var conflictCount = responses.Count(
            response => response.StatusCode == HttpStatusCode.Conflict
        );

        using var assertScope = factory.Services.CreateScope();
        var assertDb = assertScope.ServiceProvider.GetRequiredService<AppDbContext>();

        var registrationCount = await assertDb.Registrations.CountAsync(r => r.EventId == newEvent.Id);

        var eventFromDB = await assertDb.Events.FirstAsync(e => e.Id == newEvent.Id);

        Assert.Equal(1, createdCount);
        Assert.Equal(1, conflictCount);
        Assert.Equal(1, eventFromDB.RegistrationCount);
        Assert.Equal(1, registrationCount);
    }

    [Fact]
    public async Task ServerReturnsCurrentTime()
    {
        using var factory = new CustomWebApplicationFactory();

        var client1 = factory.CreateClient();
        client1.DefaultRequestHeaders.Add("X-Client-Name", "TestClient1");

        var beforeReq = DateTime.UtcNow;
        var resp = await client1.GetAsync("api/time");
        var afterResp = DateTime.UtcNow;

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var timeResp = await resp.Content.ReadFromJsonAsync<TimeResponse>();
        Assert.NotNull(timeResp);

        Assert.True(timeResp.ServerTime >= beforeReq && timeResp.ServerTime <= afterResp);
    }

    [Fact]
    public async Task TimeSynchronizationCorrectsClientClockOffset()
    {
        using var factory = new CustomWebApplicationFactory();

        var client1 = factory.CreateClient();
        client1.DefaultRequestHeaders.Add("X-Client-Name", "TestClient1");

        var clockOffset = TimeSpan.FromSeconds(7);
        var localTime = DateTime.UtcNow + clockOffset;
        var beforeReq = DateTime.UtcNow;
        var resp = await client1.GetAsync("api/time");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        var afterResp = DateTime.UtcNow;
        var RTT = afterResp - beforeReq;
        var networkDelay = RTT / 2;
        var clientTimeAtServer = localTime + networkDelay;
        var timeResp = await resp.Content.ReadFromJsonAsync<TimeResponse>();
        Assert.NotNull(timeResp);
        var offset = timeResp.ServerTime - clientTimeAtServer;

        Assert.True(offset >= TimeSpan.FromSeconds(-7.5) && offset <= TimeSpan.FromSeconds(-6.5));
    }

    [Fact]
    public async Task RegisterParticipantWithTransaction_CommitsSuccessfulOperation()
    {
        // arrange
        using var factory = new CustomWebApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();

        var newVenue = new Venue
        {
            Name = "Test Venue",
            Address = "Test address Venue"
        };
        db.Venues.Add(newVenue);

        var newEvent = new Event
        {
            Name = "Test Event",
            Description = "Event for tests",
            Date = new DateTime(2026, 9, 20),
            ParticipantCount = 1,
            RegistrationCount = 0,
            Venue = newVenue
        };
        db.Events.Add(newEvent);

        var newParticipant1 = new Participant
        {
            Name = "Test participant1",
            Email = "testParticipant1@gmail.com"
        };
        db.Participants.Add(newParticipant1);

        await db.SaveChangesAsync();

        // act
        var client1 = factory.CreateClient();
        client1.DefaultRequestHeaders.Add("X-Client-Name", "TestClient1");

        var req1 = new
        {
            EventId = newEvent.Id,
            ParticipantId = newParticipant1.Id,
            SimulateError = false
        };

        var task1 = client1.PostAsJsonAsync(
            "/api/registrations/withT",
            req1
        );

        var response = await task1;

        // assert
        using var assertScope = factory.Services.CreateScope();
        var assertDb = assertScope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var existingEvent = await assertDb.Events.FirstOrDefaultAsync(e => e.Id == newEvent.Id);
        Assert.NotNull(existingEvent);
        Assert.Equal(1, existingEvent.RegistrationCount);
        var existingRegistration = await assertDb.Registrations.FirstOrDefaultAsync(
            e => e.EventId == existingEvent.Id && e.ParticipantId == newParticipant1.Id
        );
        Assert.NotNull(existingRegistration);
    }

    [Fact]
    public async Task RegisterParticipantWithTransaction_RollbackInvalidOperation()
    {
        // arrange
        using var factory = new CustomWebApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();

        var newVenue = new Venue
        {
            Name = "Test Venue",
            Address = "Test address Venue"
        };
        db.Venues.Add(newVenue);

        var newEvent = new Event
        {
            Name = "Test Event",
            Description = "Event for tests",
            Date = new DateTime(2026, 9, 20),
            ParticipantCount = 1,
            RegistrationCount = 0,
            Venue = newVenue
        };
        db.Events.Add(newEvent);

        var newParticipant1 = new Participant
        {
            Name = "Test participant1",
            Email = "testParticipant1@gmail.com"
        };
        db.Participants.Add(newParticipant1);

        await db.SaveChangesAsync();

        // act
        var client1 = factory.CreateClient();
        client1.DefaultRequestHeaders.Add("X-Client-Name", "TestClient1");

        var req1 = new
        {
            EventId = newEvent.Id,
            ParticipantId = newParticipant1.Id,
            SimulateError = true
        };

        var task1 = client1.PostAsJsonAsync(
            "/api/registrations/withT",
            req1
        );

        var response = await task1;

        // assert
        using var assertScope = factory.Services.CreateScope();
        var assertDb = assertScope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var existingEvent = await assertDb.Events.FirstOrDefaultAsync(e => e.Id == newEvent.Id);
        Assert.NotNull(existingEvent);
        Assert.Equal(0, existingEvent.RegistrationCount);
        var existingRegistration = await assertDb.Registrations.FirstOrDefaultAsync(
            e => e.EventId == existingEvent.Id && e.ParticipantId == newParticipant1.Id
        );
        Assert.Null(existingRegistration);
    }

    [Fact]
    public async Task RegisterParticipantWithoutTransaction_NoRollbackInvalidOperation()
    {
        // arrange
        using var factory = new CustomWebApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();

        var newVenue = new Venue
        {
            Name = "Test Venue",
            Address = "Test address Venue"
        };
        db.Venues.Add(newVenue);

        var newEvent = new Event
        {
            Name = "Test Event",
            Description = "Event for tests",
            Date = new DateTime(2026, 9, 20),
            ParticipantCount = 1,
            RegistrationCount = 0,
            Venue = newVenue
        };
        db.Events.Add(newEvent);

        var newParticipant1 = new Participant
        {
            Name = "Test participant1",
            Email = "testParticipant1@gmail.com"
        };
        db.Participants.Add(newParticipant1);

        await db.SaveChangesAsync();

        // act
        var client1 = factory.CreateClient();
        client1.DefaultRequestHeaders.Add("X-Client-Name", "TestClient1");

        var req1 = new
        {
            EventId = newEvent.Id,
            ParticipantId = newParticipant1.Id,
            SimulateError = true
        };

        var task1 = client1.PostAsJsonAsync(
            "/api/registrations/withoutT",
            req1
        );

        var response = await task1;

        // assert
        using var assertScope = factory.Services.CreateScope();
        var assertDb = assertScope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var existingEvent = await assertDb.Events.FirstOrDefaultAsync(e => e.Id == newEvent.Id);
        Assert.NotNull(existingEvent);
        Assert.Equal(1, existingEvent.RegistrationCount);
        var existingRegistration = await assertDb.Registrations.FirstOrDefaultAsync(
            e => e.EventId == existingEvent.Id && e.ParticipantId == newParticipant1.Id
        );
        Assert.Null(existingRegistration);
    }

    [Fact]
    public void CICD_ShouldFailForDemonstration()
    {
        Assert.True(false, "Intentional CI/CD failure test");
    }
}