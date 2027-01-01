namespace Server.Tests;
using Microsoft.AspNetCore.Mvc.Testing;
using System.Net;
using System.Net.Http.Json;
using Server.Data;
using Microsoft.Extensions.DependencyInjection;
using Server.Models;

public class ServerApiTests
{
    [Fact]
    public async Task UnknownOperationReturns404()
    {
        // arrange
        using var factory = new WebApplicationFactory<Program>();
        var client = factory.CreateClient();

        // act
        var response = await client.GetAsync("/api/unknown");

        // assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode); 
    }

    [Fact]
    public async Task InvalidRegistrationDataReturns400()
    {
        // arrange
        using var factory = new WebApplicationFactory<Program>();
        var client = factory.CreateClient();

        var req = new{
            EventId = 0,
            ParticipantId = 1
        };

        // act
        var response = await client.PostAsJsonAsync(
            "/api/registrations",
            req
        );

        // assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode); 
    }

    [Fact]
    public async Task RegisterParticipantReturns201()
    {
        // arrange
        using var factory = new CustomWebApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        
        var venue = new Venue
        {
            Name = "Test Venue",
            Address = "Test Address"
        };
        db.Venues.Add(venue);

        var event_ = new Event
        {
            Name = "Test Event",
            Description = "Test Description",
            Date = new DateTime(2027, 2, 2),
            Venue = venue
        };
        db.Events.Add(event_);

        var participant = new Participant
        {
            Name = "Test Participant",
            Email = "test@exp.com"
        };
        db.Participants.Add(participant);

        await db.SaveChangesAsync();

        var client = factory.CreateClient();

        var req = new
        {
            EventId = event_.Id,
            ParticipantId = participant.Id
        };

        // act 
        var response = await client.PostAsJsonAsync(
            "/api/registrations",
            req
        );

        // assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode); 
    }
}