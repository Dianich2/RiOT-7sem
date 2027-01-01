using System.Net.Http.Json;
using Client.Models;
using System.Text.Json;

public class ClientAPI
{
    private readonly HttpClient _httpClient;

    public ClientAPI(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task CreateVenue(
        string name,
        string address
    )
    {
        var req = new
        {
            Name = name,
            Address = address
        };

        try
        {
            var response = await _httpClient.PostAsJsonAsync(
                "api/venues",
                req
            );

            if (response.IsSuccessStatusCode)
            {
                var createdVenue = await response.Content.ReadFromJsonAsync<Venue>();

                if (createdVenue == null)
                {
                    Console.WriteLine("Error reading created venue from response");
                    return;
                }

                Console.WriteLine($"Venue created with ID: {createdVenue.Id}");
            }
            else
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                Console.WriteLine($"Error creating venue: {response.StatusCode}, {errorContent}");
            }
        }
        catch (TaskCanceledException)
        {
            Console.WriteLine("Request timed out. Server may be unavailable.");
        }
        catch (HttpRequestException ex)
        {
            Console.WriteLine($"Server is unavailable: {ex.Message}");
        }
    }


    public async Task CreateParticipant(
        string name,
        string email
    )
    {
        var req = new
        {
            Name = name,
            Email = email
        };

        try
        {
            var response = await _httpClient.PostAsJsonAsync(
                "api/participants",
                req
            );

            if (response.IsSuccessStatusCode)
            {
                var createdParticipant = await response.Content.ReadFromJsonAsync<Participant>();

                if (createdParticipant == null)
                {
                    Console.WriteLine("Error reading created participant from response");
                    return;
                }

                Console.WriteLine($"Participant created with ID: {createdParticipant.Id}");
            }
            else
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                Console.WriteLine($"Error creating participant: {response.StatusCode}, {errorContent}");
            }
        }
        catch (TaskCanceledException)
        {
            Console.WriteLine("Request timed out. Server may be unavailable.");
        }
        catch (HttpRequestException ex)
        {
            Console.WriteLine($"Server is unavailable: {ex.Message}");
        }
    }

    public async Task CreateEvent(
        string name,
        string description,
        DateTime date,
        int venueId,
        int participantCount
    )
    {
        var req = new
        {
            Name = name,
            Description = description,
            Date = date,
            ParticipantCount = participantCount,
            VenueId = venueId
        };

        try
        {
            var response = await _httpClient.PostAsJsonAsync(
                "api/events",
                req
            );

            if (response.IsSuccessStatusCode)
            {
                var createdEvent = await response.Content.ReadFromJsonAsync<Event>();

                if (createdEvent == null)
                {
                    Console.WriteLine("Error reading created event from response");
                    return;
                }

                Console.WriteLine($"Event created with ID: {createdEvent.Id}");
            }
            else
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                Console.WriteLine($"Error creating event: {response.StatusCode}, {errorContent}");
            }
        }
        catch (TaskCanceledException)
        {
            Console.WriteLine("Request timed out. Server may be unavailable.");
        }
        catch (HttpRequestException ex)
        {
            Console.WriteLine($"Server is unavailable: {ex.Message}");
        }
    }

    public async Task RegisterParticipant(
        int eventId,
        int participantId
    )
    {
        var req = new
        {
            EventId = eventId,
            ParticipantId = participantId,
        };

        try
        {
            var response = await _httpClient.PostAsJsonAsync(
                "api/registrations",
                req
            );

            if (response.IsSuccessStatusCode)
            {
                var createdRegistration = await response.Content.ReadFromJsonAsync<Registration>();

                if (createdRegistration == null)
                {
                    Console.WriteLine("Error reading created registration from response");
                    return;
                }

                Console.WriteLine($"Registration created with ID: {createdRegistration.Id}");
            }
            else
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                Console.WriteLine($"Error creating registration: {response.StatusCode}, {errorContent}");
            }
        }
        catch (TaskCanceledException)
        {
            Console.WriteLine("Request timed out. Server may be unavailable.");
        }
        catch (HttpRequestException ex)
        {
            Console.WriteLine($"Server is unavailable: {ex.Message}");
        }
    }

    public async Task IssueTicket(
        int registrationId
    )
    {
        var req = new
        {
            RegistrationId = registrationId,
        };

        try
        {
            var response = await _httpClient.PostAsJsonAsync(
                "api/tickets",
                req
            );

            if (response.IsSuccessStatusCode)
            {
                var createdTicket = await response.Content.ReadFromJsonAsync<Ticket>();

                if (createdTicket == null)
                {
                    Console.WriteLine("Error reading created ticket from response");
                    return;
                }

                Console.WriteLine($"Ticket created with ID: {createdTicket.Id}");
            }
            else
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                Console.WriteLine($"Error creating ticket: {response.StatusCode}, {errorContent}");
            }
        }
        catch (TaskCanceledException)
        {
            Console.WriteLine("Request timed out. Server may be unavailable.");
        }
        catch (HttpRequestException ex)
        {
            Console.WriteLine($"Server is unavailable: {ex.Message}");
        }
    }

    public async Task CancelRegistration(
        int registrationId
    )
    {

        try
        {
            var response = await _httpClient.DeleteAsync(
                $"api/registrations/{registrationId}"
            );

            if (response.IsSuccessStatusCode)
            {
                Console.WriteLine($"Registration cancelled successfully");
            }
            else
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                Console.WriteLine($"Error cancelling registration: {response.StatusCode}, {errorContent}");
            }
        }
        catch (TaskCanceledException)
        {
            Console.WriteLine("Request timed out. Server may be unavailable.");
        }
        catch (HttpRequestException ex)
        {
            Console.WriteLine($"Server is unavailable: {ex.Message}");
        }
    }

    public async Task<TimeResponse?> GetServerTime()
    {
        try
        {
            var response = await _httpClient.GetAsync(
                "api/time"
            );

            if (response.IsSuccessStatusCode)
            {
                TimeResponse? time = await response.Content.ReadFromJsonAsync<TimeResponse>();
                if (time == null)
                {
                    Console.WriteLine($"ServerTime is null");
                    return null;
                }

                if (time.ServerTime == DateTime.MinValue)
                {
                    Console.WriteLine("Invalid server time");
                    return null;
                }

                return time;
            }
            else
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                Console.WriteLine($"Error get server time: {response.StatusCode}, {errorContent}");
                return null;
            }
        }
        catch (JsonException ex)
        {
            Console.WriteLine(
                $"Error reading server time: {ex.Message}"
            );
            return null;
        }
        catch (TaskCanceledException)
        {
            Console.WriteLine("Request timed out. Server may be unavailable.");
            return null;
        }
        catch (HttpRequestException ex)
        {
            Console.WriteLine($"Server is unavailable: {ex.Message}");
            return null;
        }
    }

}


