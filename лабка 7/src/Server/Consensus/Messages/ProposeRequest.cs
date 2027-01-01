namespace Server.Consensus.Messages;

public sealed class ProposeRequest
{
    public string ProposedValue { get; set; } = string.Empty;
}