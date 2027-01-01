namespace Server.Consensus.Messages;

public sealed record ConsensusResult(
    Guid ProposalId,
    int LeaderId,
    string ProposedValue,
    int TotalNodes,
    int AvailableNodes,
    int Majority,
    int YesCount,
    int NoCount,
    int NoResponseCount,
    bool Achieved,
    IReadOnlyList<NodeVote> Votes,
    DateTime Timestamp
);