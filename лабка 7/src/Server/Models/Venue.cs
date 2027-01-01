namespace Server.Models;

public class Venue{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Address {get; set;} = string.Empty;

    public List<Event> Events { get; set; } = new();
}
