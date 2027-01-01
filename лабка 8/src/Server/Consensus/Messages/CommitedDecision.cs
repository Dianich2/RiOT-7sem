namespace Server.Consensus.Messages;

public sealed record CommittedDecision(
    Guid ProposalId,
    int LeaderId,
    string Value,
    int YesCount,
    int Majority,
    DateTime CommittedAt
);