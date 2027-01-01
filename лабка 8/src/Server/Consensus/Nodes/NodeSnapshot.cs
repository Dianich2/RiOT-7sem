namespace Server.Consensus.Nodes;

public sealed record NodeSnapshot(
    int Id,
    NodeStatus Status,
    NodeRole Role
);