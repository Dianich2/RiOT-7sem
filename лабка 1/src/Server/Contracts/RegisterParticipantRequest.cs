namespace Server.Contracts;
using System.ComponentModel.DataAnnotations;

public class RegisterParticipantRequest{
    [Range(1, int.MaxValue, ErrorMessage = "EventId must be a positive integer.")]
    public int EventId {get; set;}
    [Range(1, int.MaxValue, ErrorMessage = "ParticipantId must be a positive integer.")]
    public int ParticipantId {get; set;}
}

