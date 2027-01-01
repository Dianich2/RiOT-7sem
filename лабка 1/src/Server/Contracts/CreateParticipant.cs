namespace Server.Contracts;
using System.ComponentModel.DataAnnotations;

public class CreateParticipantRequest{
    [Required]
    public string Name {get; set;} = string.Empty;
    [Required]
    [EmailAddress(ErrorMessage = "Invalid Email format")]
    public string Email {get; set;} = string.Empty;
}
