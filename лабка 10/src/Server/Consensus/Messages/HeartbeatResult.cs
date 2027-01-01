using Server.Consensus.Nodes;

namespace Server.Consensus.Messages;

public sealed record HeartbeatResult(
    int SenderNodeId,
    int TargetNodeId,
    bool Responded,
    string Response,
    NodeSnapshot TargetNode,
    NodeSnapshot? CurrentLeader,
    DateTime Timestamp
);