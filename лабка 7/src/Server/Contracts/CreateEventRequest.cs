namespace Server.Contracts;
using System.ComponentModel.DataAnnotations;

public class CreateEventRequest{
    [Required]
    public string Name {get; set;} = string.Empty;
    public string Description {get; set;} = string.Empty;
    public DateTime Date {get; set;}
    [Range(1, int.MaxValue, ErrorMessage = "ParticipantCount must be a positive integer.")]
    public int ParticipantCount {get; set;}
    [Range(1, int.MaxValue, ErrorMessage = "VenueId must be a positive integer.")]
    public int VenueId {get; set;}
}

