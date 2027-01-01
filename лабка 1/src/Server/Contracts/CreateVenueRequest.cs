namespace Server.Contracts;
using System.ComponentModel.DataAnnotations;

public class CreateVenueRequest{
    [Required]
    public string Name {get; set;} = string.Empty;
    [Required]
    public string Address {get; set;} = string.Empty;
}

