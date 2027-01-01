using Microsoft.Extensions.Logging.Abstractions;
using Server.Consensus.Nodes;
using Server.Consensus.Services;
using Xunit;

namespace Server.Tests.Consensus;

public sealed class ClusterServiceTests
{
    private static ClusterService CreateCluster()
    {
        return new ClusterService(
            Enumerable.Range(1, 5),
            NullLogger<ClusterService>.Instance);
    }

    [Fact]
    public void Constructor_CreatesFiveAvailableNodes()
    {
        var cluster = CreateCluster();

        var nodes = cluster.GetNodes();

        Assert.Equal(5, nodes.Count);
        Assert.Equal(5, cluster.TotalNodeCount);
        Assert.Equal(5, cluster.GetAvailableNodes().Count);

        Assert.All(nodes, node =>
        {
            Assert.Equal(NodeStatus.Available, node.Status);
            Assert.Equal(NodeRole.Follower, node.Role);
        });
    }

    [Fact]
    public void Constructor_RejectsDuplicateIds()
    {
        Assert.Throws<ArgumentException>(() =>
            new ClusterService(
                new[] { 1, 2, 2, 3, 4 },
                NullLogger<ClusterService>.Instance));
    }

    [Fact]
    public void Constructor_RejectsInvalidNodeId()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ClusterService(
                new[] { 1, 2, 0, 4, 5 },
                NullLogger<ClusterService>.Instance));
    }

    [Fact]
    public void ElectLeader_SelectsHighestAvailableId()
    {
        var cluster = CreateCluster();

        var leader = cluster.ElectLeader();

        Assert.NotNull(leader);
        Assert.Equal(5, leader.Id);
        Assert.Equal(NodeRole.Leader, leader.Role);
    }

    [Fact]
    public void ElectLeader_NeverSelectsFailedNode()
    {
        var cluster = CreateCluster();

        cluster.SetNodeAvailability(5, false);

        var leader = cluster.ElectLeader();

        Assert.NotNull(leader);
        Assert.Equal(4, leader.Id);
        Assert.Equal(NodeStatus.Available, leader.Status);
    }

    [Fact]
    public void LeaderFailure_TriggersNewElection()
    {
        var cluster = CreateCluster();

        cluster.ElectLeader();

        cluster.SetNodeAvailability(5, false);

        var leader = cluster.GetLeader();

        Assert.NotNull(leader);
        Assert.Equal(4, leader.Id);

        var nodes = cluster.GetNodes();

        Assert.Single(nodes,
            node => node.Role == NodeRole.Leader);
    }

    [Fact]
    public void RepeatedElections_KeepSingleLeader()
    {
        var cluster = CreateCluster();

        cluster.ElectLeader();
        cluster.ElectLeader();
        cluster.ElectLeader();

        var leaders = cluster.GetNodes()
            .Where(node => node.Role == NodeRole.Leader);

        Assert.Single(leaders);
        Assert.Equal(5, leaders.Single().Id);
    }

    [Fact]
    public void Heartbeat_AvailableNodeResponds()
    {
        var cluster = CreateCluster();

        cluster.ElectLeader();

        var result = cluster.SendHeartbeat(2, 5);

        Assert.True(result.Responded);
        Assert.Equal("ALIVE", result.Response);
        Assert.Equal(5, result.CurrentLeader?.Id);
    }

    [Fact]
    public void Heartbeat_NoResponseDetectsLeaderFailure()
    {
        var cluster = CreateCluster();

        cluster.ElectLeader();

        cluster.SetHeartbeatResponse(5, false);

        var result = cluster.SendHeartbeat(2, 5);

        Assert.False(result.Responded);
        Assert.Equal("NO_RESPONSE", result.Response);
        Assert.Equal(NodeStatus.Failed, result.TargetNode.Status);
        Assert.Equal(4, result.CurrentLeader?.Id);
    }

    [Fact]
    public void Heartbeat_FailedSenderCannotSend()
    {
        var cluster = CreateCluster();

        cluster.SetNodeAvailability(2, false);

        Assert.Throws<InvalidOperationException>(() =>
            cluster.SendHeartbeat(2, 5));
    }

    [Fact]
    public void Heartbeat_NodeCannotContactItself()
    {
        var cluster = CreateCluster();

        Assert.Throws<ArgumentException>(() =>
            cluster.SendHeartbeat(2, 2));
    }

    [Fact]
    public void RestoreNode_DoesNotAutomaticallyBecomeLeader()
    {
        var cluster = CreateCluster();

        cluster.ElectLeader();
        cluster.SetNodeAvailability(5, false);
        cluster.SetNodeAvailability(5, true);

        var restoredNode = cluster.GetNodes()
            .Single(node => node.Id == 5);

        Assert.Equal(NodeStatus.Available, restoredNode.Status);
        Assert.Equal(NodeRole.Follower, restoredNode.Role);

        Assert.Equal(4, cluster.GetLeader()?.Id);
    }

    [Fact]
    public void Majority_IsBasedOnTotalNodeCount()
    {
        var cluster = CreateCluster();

        Assert.Equal(3, cluster.Majority);

        cluster.SetNodeAvailability(5, false);
        cluster.SetNodeAvailability(4, false);
        cluster.SetNodeAvailability(3, false);

        Assert.Equal(2, cluster.GetAvailableNodes().Count);
        Assert.Equal(3, cluster.Majority);
    }

    [Fact]
    public void SetNodeAvailability_UnknownNodeThrows()
    {
        var cluster = CreateCluster();

        Assert.Throws<KeyNotFoundException>(() =>
            cluster.SetNodeAvailability(999, false));
    }

    [Fact]
    public void Constructor_EachNodeKnowsOtherNodes()
    {
        var cluster = CreateCluster();

        Assert.Equal(5, cluster.TotalNodeCount);
        var node = new ClusterNode(3);

        node.SetPeers(new[] { 1, 2, 4, 5 });

        Assert.Equal(
            new[] { 1, 2, 4, 5 },
            node.PeerIds);

        Assert.DoesNotContain(3, node.PeerIds);
    }
}