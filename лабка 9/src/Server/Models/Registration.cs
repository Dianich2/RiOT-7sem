namespace Server.Models;

public class Registration{
    public int Id {get; set;}
    public int EventId {get; set;}
    public int ParticipantId {get; set;}
    public DateTime RegisteredAt {get; set;} = DateTime.UtcNow;

    public Event Event {get; set;} = null!;
    public Participant Participant {get; set;} = null!;
    public Ticket? Ticket { get; set; }
}