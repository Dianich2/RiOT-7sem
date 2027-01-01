namespace Client.Models;

public class Registration
{
    public int Id { get; set; }
    public int EventId {get; set;}
    public int ParticipantId {get; set;}
    public DateTime RegisteredAt {get; set;}
}