namespace Server.Models;

public class Ticket{
    public int Id { get; set; }
    public int RegistrationId { get; set; }
    public string Number { get; set; } = string.Empty;
    public DateTime IssuedAt {get; set;} = DateTime.UtcNow;

    public Registration Registration { get; set; } = null!;
}
