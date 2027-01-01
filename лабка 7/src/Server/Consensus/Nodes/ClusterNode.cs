namespace Server.Consensus.Nodes;

using Server.Consensus.Messages;

public sealed class ClusterNode
{
    public int Id { get; }

    public NodeStatus Status { get; private set; }

    public NodeRole Role { get; private set; }

    public bool RespondsToHeartbeat { get; private set; }

    public bool ApprovesProposals { get; private set; } = true;
    private readonly List<CommittedDecision> _decisions = new();
    private int[] _peerIds = Array.Empty<int>();
    public IReadOnlyList<int> PeerIds =>
        Array.AsReadOnly(_peerIds);
    public void SetPeers(IEnumerable<int> peerIds)
    {
        ArgumentNullException.ThrowIfNull(peerIds);

        var ids = peerIds.ToArray();

        if (ids.Any(id => id <= 0 || id == Id) ||
            ids.Distinct().Count() != ids.Length)
        {
            throw new ArgumentException(
                "Peer IDs must be positive, unique and different from the node ID.",
                nameof(peerIds));
        }

        _peerIds = ids.OrderBy(id => id).ToArray();
    }

    public ClusterNode(int id)
    {
        if (id <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(id),
                "Node ID must be positive.");
        }

        Id = id;
        Status = NodeStatus.Available;
        Role = NodeRole.Follower;
        RespondsToHeartbeat = true;
    }

    public void MarkFailed()
    {
        Status = NodeStatus.Failed;
        Role = NodeRole.Follower;
        RespondsToHeartbeat = false;
    }

    public void MarkAvailable()
    {
        Status = NodeStatus.Available;
        Role = NodeRole.Follower;
        RespondsToHeartbeat = true;
    }

    public void SetHeartbeatResponse(bool responds)
    {
        RespondsToHeartbeat = responds;
    }

    public bool HandleHeartbeat()
    {
        return Status == NodeStatus.Available &&
               RespondsToHeartbeat;
    }

    public void BecomeLeader()
    {
        if (Status != NodeStatus.Available)
        {
            throw new InvalidOperationException(
                $"Node {Id} cannot become leader because it is unavailable.");
        }

        Role = NodeRole.Leader;
    }

    public void BecomeFollower()
    {
        Role = NodeRole.Follower;
    }

    public void SetVoteApproval(bool approves)
    {
        ApprovesProposals = approves;
    }

    public bool Vote(string proposedValue)
    {
        if (Status != NodeStatus.Available)
        {
            throw new InvalidOperationException(
                $"Node {Id} cannot vote because it is unavailable.");
        }

        if (string.IsNullOrWhiteSpace(proposedValue))
        {
            throw new ArgumentException(
                "Proposed value cannot be empty.",
                nameof(proposedValue));
        }

        return ApprovesProposals;
    }

    public void ReceiveCommit(CommittedDecision decision)
    {
        ArgumentNullException.ThrowIfNull(decision);

        if (Status != NodeStatus.Available)
        {
            throw new InvalidOperationException(
                $"Node {Id} cannot receive COMMIT because it is unavailable.");
        }

        if (_decisions.Any(d => d.ProposalId == decision.ProposalId))
        {
            return;
        }

        _decisions.Add(decision);
    }

    public IReadOnlyList<CommittedDecision> GetCommittedDecisions()
    {
        return _decisions.ToArray();
    }
}