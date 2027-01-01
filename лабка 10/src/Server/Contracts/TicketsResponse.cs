namespace Server.Contracts;

public class TicketResponse{
    public int Id { get; set; }
    public int RegistrationId { get; set; }
    public string Number { get; set; } = string.Empty;
    public DateTime IssuedAt {get; set;}
}

