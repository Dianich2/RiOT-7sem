using Server.Consensus.Messages;

namespace Server.Consensus.Nodes;

public sealed record NodeDecisionState(
    int NodeId,
    NodeStatus Status,
    NodeRole Role,
    int CommittedCount,
    CommittedDecision? LatestDecision
);