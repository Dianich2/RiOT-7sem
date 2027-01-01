namespace Server.Models;

public class Event{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public DateTime Date { get; set; }
    public int ParticipantCount {get; set;}
    public int RegistrationCount {get; set;}
    public int VenueId {get; set;}
    public Venue Venue {get; set;}  = null!;
    public List<Registration> Registrations {get; set;} = new List<Registration>();
}
