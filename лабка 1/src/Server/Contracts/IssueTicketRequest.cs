namespace Server.Contracts;
using System.ComponentModel.DataAnnotations;

public class IssueTicketRequest{
    [Range(1, int.MaxValue, ErrorMessage = "RegistrationId must be a positive integer.")]
    public int RegistrationId {get; set;}
}

