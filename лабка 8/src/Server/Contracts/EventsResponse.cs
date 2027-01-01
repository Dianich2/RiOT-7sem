namespace Server.Contracts;

public class EventResponse{
    public int Id {get; set;}
    public string Name {get; set;} = string.Empty;
    public string Description {get; set;} = string.Empty;
    public DateTime Date {get; set;}
    public int ParticipantCount {get; set;}
    public int VenueId {get; set;}
}

