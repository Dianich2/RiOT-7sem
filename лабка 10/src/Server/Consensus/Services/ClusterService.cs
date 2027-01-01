using Microsoft.Extensions.Logging;
using Server.Consensus.Nodes;
using Server.Consensus.Messages;

namespace Server.Consensus.Services;

public sealed class ClusterService
{
    private readonly object _sync = new();

    private readonly Dictionary<int, ClusterNode> _nodes;

    private readonly ILogger<ClusterService> _logger;
    private readonly List<CommittedDecision> _committedDecisions = new();

    public ClusterService(ILogger<ClusterService> logger)
        : this(Enumerable.Range(1, 5), logger)
    {
    }

    public ClusterService(
        IEnumerable<int> nodeIds,
        ILogger<ClusterService> logger)
    {
        ArgumentNullException.ThrowIfNull(nodeIds);
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        _nodes = new Dictionary<int, ClusterNode>();

        foreach (int id in nodeIds)
        {
            if (_nodes.ContainsKey(id))
            {
                throw new ArgumentException(
                    $"Duplicate node ID: {id}",
                    nameof(nodeIds));
            }

            _nodes.Add(id, new ClusterNode(id));
        }

        if (_nodes.Count == 0)
        {
            throw new ArgumentException(
                "Cluster must contain at least one node.",
                nameof(nodeIds));
        }

        foreach (var node in _nodes.Values.OrderBy(n => n.Id))
        {
            _logger.LogInformation(
                "Node {NodeId} | Status: {Status} | Role: {Role}",
                node.Id,
                node.Status,
                node.Role);
        }

        foreach (var node in _nodes.Values)
        {
            node.SetPeers(_nodes.Keys.Where(id => id != node.Id));
        }
    }

    public int TotalNodeCount => _nodes.Count;

    public int Majority => TotalNodeCount / 2 + 1;

    public IReadOnlyList<NodeSnapshot> GetNodes()
    {
        lock (_sync)
        {
            return _nodes.Values
                .OrderBy(n => n.Id)
                .Select(ToSnapshot)
                .ToArray();
        }
    }

    public IReadOnlyList<NodeSnapshot> GetAvailableNodes()
    {
        lock (_sync)
        {
            return _nodes.Values
                .Where(n => n.Status == NodeStatus.Available)
                .OrderBy(n => n.Id)
                .Select(ToSnapshot)
                .ToArray();
        }
    }

    public NodeSnapshot? GetLeader()
    {
        lock (_sync)
        {
            var leader = _nodes.Values.FirstOrDefault(
                n => n.Status == NodeStatus.Available &&
                     n.Role == NodeRole.Leader);

            return leader is null ? null : ToSnapshot(leader);
        }
    }

    public NodeSnapshot? ElectLeader()
    {
        lock (_sync)
        {
            _logger.LogInformation("Election started");

            foreach (var node in _nodes.Values.OrderBy(n => n.Id))
            {
                _logger.LogInformation(
                    "Node {NodeId} | Status: {Status} | Role: {Role}",
                    node.Id,
                    node.Status,
                    node.Role);

                node.BecomeFollower();
            }

            var leader = _nodes.Values
                .Where(n => n.Status == NodeStatus.Available)
                .OrderByDescending(n => n.Id)
                .FirstOrDefault();

            if (leader is null)
            {
                _logger.LogWarning(
                    "Election finished | No available nodes");

                return null;
            }

            leader.BecomeLeader();

            _logger.LogInformation(
                "Node {NodeId} elected as LEADER",
                leader.Id);

            return ToSnapshot(leader);
        }
    }

    public NodeSnapshot SetNodeAvailability(int nodeId, bool available)
    {
        lock (_sync)
        {
            if (!_nodes.TryGetValue(nodeId, out var node))
            {
                throw new KeyNotFoundException(
                    $"Node {nodeId} does not exist.");
            }

            bool wasLeader = node.Role == NodeRole.Leader;

            if (available)
            {
                node.MarkAvailable();

                foreach (var decision in _committedDecisions)
                {
                    node.ReceiveCommit(decision);
                }

                _logger.LogInformation(
                    "Node {NodeId} synchronized | Committed decisions: {Count}",
                    node.Id,
                    node.GetCommittedDecisions().Count);
            }
            else
            {
                node.MarkFailed();
            }

            _logger.LogWarning(
                "Node {NodeId} | Status: {Status} | Role: {Role}",
                node.Id,
                node.Status,
                node.Role);

            if (wasLeader && !available)
            {
                _logger.LogWarning(
                    "Leader Node {NodeId} failed | Re-election required",
                    node.Id);

                ElectLeader();
            }

            return ToSnapshot(node);
        }
    }

    private static NodeSnapshot ToSnapshot(ClusterNode node)
    {
        return new NodeSnapshot(
            node.Id,
            node.Status,
            node.Role);
    }

    public NodeSnapshot SetHeartbeatResponse(int nodeId, bool responds)
    {
        lock (_sync)
        {
            if (!_nodes.TryGetValue(nodeId, out var node))
            {
                throw new KeyNotFoundException(
                    $"Node {nodeId} does not exist.");
            }

            if (node.Status == NodeStatus.Failed && responds)
            {
                throw new InvalidOperationException(
                    $"Node {nodeId} is failed. Restore its availability first.");
            }

            node.SetHeartbeatResponse(responds);

            _logger.LogInformation(
                "Node {NodeId} | Heartbeat response: {Response}",
                node.Id,
                responds ? "ENABLED" : "DISABLED");

            return ToSnapshot(node);
        }
    }

    public HeartbeatResult SendHeartbeat(int senderNodeId, int targetNodeId)
    {
        lock (_sync)
        {
            if (!_nodes.TryGetValue(senderNodeId, out var sender))
            {
                throw new KeyNotFoundException(
                    $"Sender Node {senderNodeId} does not exist.");
            }

            if (!_nodes.TryGetValue(targetNodeId, out var target))
            {
                throw new KeyNotFoundException(
                    $"Target Node {targetNodeId} does not exist.");
            }

            if (senderNodeId == targetNodeId)
            {
                throw new ArgumentException(
                    "A node cannot send heartbeat to itself.");
            }

            if (sender.Status != NodeStatus.Available)
            {
                throw new InvalidOperationException(
                    $"Sender Node {senderNodeId} is unavailable.");
            }

            _logger.LogInformation(
                "Node {SenderId} -> HEARTBEAT -> Node {TargetId}",
                senderNodeId,
                targetNodeId);

            bool responded = target.HandleHeartbeat();

            if (responded)
            {
                _logger.LogInformation(
                    "Node {TargetId} -> ALIVE -> Node {SenderId}",
                    targetNodeId,
                    senderNodeId);
            }
            else
            {
                _logger.LogWarning(
                    "Node {TargetId} -> NO RESPONSE",
                    targetNodeId);

                bool wasLeader = target.Role == NodeRole.Leader;

                target.MarkFailed();

                _logger.LogWarning(
                    "Node {TargetId} -> FAILED",
                    targetNodeId);

                if (wasLeader)
                {
                    _logger.LogWarning(
                        "Leader Node {TargetId} failed. Starting new election.",
                        targetNodeId);

                    ElectLeader();
                }
            }

            var leader = _nodes.Values.FirstOrDefault(
                node => node.Status == NodeStatus.Available &&
                        node.Role == NodeRole.Leader);

            return new HeartbeatResult(
                senderNodeId,
                targetNodeId,
                responded,
                responded ? "ALIVE" : "NO_RESPONSE",
                ToSnapshot(target),
                leader is null ? null : ToSnapshot(leader),
                DateTime.UtcNow);
        }
    }

    public NodeSnapshot SetVoteApproval(int nodeId, bool approves)
    {
        lock (_sync)
        {
            if (!_nodes.TryGetValue(nodeId, out var node))
            {
                throw new KeyNotFoundException(
                    $"Node {nodeId} does not exist.");
            }

            node.SetVoteApproval(approves);

            _logger.LogInformation(
                "Node {NodeId} | Vote configuration: {Decision}",
                nodeId,
                approves ? "YES" : "NO");

            return ToSnapshot(node);
        }
    }

    public ConsensusResult Propose(string proposedValue)
    {
        if (string.IsNullOrWhiteSpace(proposedValue))
        {
            throw new ArgumentException(
                "Proposed value cannot be empty.",
                nameof(proposedValue));
        }

        lock (_sync)
        {
            var leader = _nodes.Values.FirstOrDefault(
                node => node.Status == NodeStatus.Available &&
                        node.Role == NodeRole.Leader);

            if (leader is null)
            {
                throw new InvalidOperationException(
                    "Cannot propose a value because no leader is elected.");
            }

            Guid proposalId = Guid.NewGuid();

            _logger.LogInformation(
                "Leader Node {LeaderId} | PROPOSE | ProposalId: {ProposalId} | Value: {Value}",
                leader.Id,
                proposalId,
                proposedValue);

            var votes = new List<NodeVote>();

            int yesCount = 0;
            int noCount = 0;
            int noResponseCount = 0;

            foreach (var node in _nodes.Values.OrderBy(n => n.Id))
            {
                if (node.Status != NodeStatus.Available)
                {
                    votes.Add(new NodeVote(node.Id, "NO_RESPONSE"));

                    noResponseCount++;

                    _logger.LogWarning(
                        "Node {NodeId} | NO_RESPONSE",
                        node.Id);

                    continue;
                }

                bool approved = node.Vote(proposedValue);

                string decision = approved ? "YES" : "NO";

                votes.Add(new NodeVote(node.Id, decision));

                if (approved)
                {
                    yesCount++;
                }
                else
                {
                    noCount++;
                }

                _logger.LogInformation(
                    "Node {NodeId} | VOTE | {Decision}",
                    node.Id,
                    decision);
            }

            bool achieved = yesCount >= Majority;

            _logger.LogInformation(
                "Consensus result | YES: {YesCount} | NO: {NoCount} | NO_RESPONSE: {NoResponseCount} | Majority: {Majority}",
                yesCount,
                noCount,
                noResponseCount,
                Majority);

            if (achieved)
            {
                var decision = new CommittedDecision(
                    proposalId,
                    leader.Id,
                    proposedValue,
                    yesCount,
                    Majority,
                    DateTime.UtcNow);

                _committedDecisions.Add(decision);

                foreach (var node in _nodes.Values.OrderBy(n => n.Id))
                {
                    if (node.Status != NodeStatus.Available)
                    {
                        _logger.LogWarning(
                            "COMMIT skipped | Node {NodeId} is unavailable",
                            node.Id);

                        continue;
                    }

                    node.ReceiveCommit(decision);

                    _logger.LogInformation(
                        "COMMIT delivered | ProposalId: {ProposalId} | Node: {NodeId}",
                        decision.ProposalId,
                        node.Id);
                }

                _logger.LogInformation(
                    "CONSENSUS ACHIEVED | COMMIT | ProposalId: {ProposalId} | Value: {Value}",
                    proposalId,
                    proposedValue);
            }
            else
            {
                _logger.LogWarning(
                    "CONSENSUS NOT ACHIEVED | Value not committed | ProposalId: {ProposalId}",
                    proposalId);
            }

            return new ConsensusResult(
                proposalId,
                leader.Id,
                proposedValue,
                TotalNodeCount,
                _nodes.Values.Count(n => n.Status == NodeStatus.Available),
                Majority,
                yesCount,
                noCount,
                noResponseCount,
                achieved,
                votes,
                DateTime.UtcNow);
        }
    }

    public CommittedDecision? GetLatestCommittedDecision()
    {
        lock (_sync)
        {
            return _committedDecisions.Count == 0
                ? null
                : _committedDecisions[^1];
        }
    }

    public IReadOnlyList<CommittedDecision> GetCommittedDecisions()
    {
        lock (_sync)
        {
            return _committedDecisions.ToArray();
        }
    }

    public IReadOnlyList<NodeDecisionState> GetNodeDecisionStates()
    {
        lock (_sync)
        {
            return _nodes.Values
                .OrderBy(node => node.Id)
                .Select(node =>
                {
                    var decisions = node.GetCommittedDecisions();

                    return new NodeDecisionState(
                        node.Id,
                        node.Status,
                        node.Role,
                        decisions.Count,
                        decisions.Count == 0 ? null : decisions[^1]
                    );
                })
                .ToArray();
        }
    }
}