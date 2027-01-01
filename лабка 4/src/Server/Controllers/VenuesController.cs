namespace Server.Controllers;
using Server.Data;
using Server.Models;
using Server.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

[ApiController]
[Route("api/[controller]")]
public class VenuesController: ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ILogger<VenuesController> _logger;

    public VenuesController(
        AppDbContext context, 
        ILogger<VenuesController> logger
    )
    {
        _context = context;
        _logger = logger;
    }

    [HttpPost]
    public async Task<ActionResult<VenueResponse>> CreateVenue(CreateVenueRequest request)
    {
        var newVenue = new Venue
        {
            Name = request.Name,
            Address = request.Address
        };

        _context.Venues.Add(newVenue);
        await _context.SaveChangesAsync();

        _logger.LogInformation(
            "Created new venue {Name} with address {Address} at {Time}.",
            newVenue.Name,
            newVenue.Address,
            DateTime.UtcNow
        );

        return CreatedAtAction(
            nameof(GetVenueById),
            new { id = newVenue.Id },
            new VenueResponse{
                Id = newVenue.Id,
                Name = newVenue.Name,
                Address = newVenue.Address
            }
        );
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<VenueResponse>> GetVenueById(int id)
    {
        var venueEntity = await _context.Venues.FindAsync(id);
        if (venueEntity == null)
        {
            return NotFound(
                new {
                    message = "Venue not found"
                }
            );
        }

        return Ok(
            new VenueResponse{
                Id = venueEntity.Id,
                Name = venueEntity.Name,
                Address = venueEntity.Address
            }
        );
    }
}
