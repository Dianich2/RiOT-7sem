namespace Server.Consensus.Messages;

public sealed record NodeVote(
    int NodeId,
    string Decision
);