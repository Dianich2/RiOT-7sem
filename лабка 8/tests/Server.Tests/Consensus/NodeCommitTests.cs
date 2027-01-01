using Microsoft.Extensions.Logging.Abstractions;
using Server.Consensus.Services;
using Xunit;

namespace Server.Tests.Consensus;

public sealed class NodeCommitTests
{
    private static ClusterService CreateCluster()
    {
        return new ClusterService(
            Enumerable.Range(1, 5),
            NullLogger<ClusterService>.Instance);
    }

    [Fact]
    public void SuccessfulConsensus_DeliversCommitToAllAvailableNodes()
    {
        var cluster = CreateCluster();

        cluster.ElectLeader();

        var result = cluster.Propose("RegistrationStatus=Confirmed");

        Assert.True(result.Achieved);

        var states = cluster.GetNodeDecisionStates();

        Assert.All(states, state =>
        {
            Assert.Equal(1, state.CommittedCount);
            Assert.NotNull(state.LatestDecision);
            Assert.Equal(result.ProposalId,
                state.LatestDecision.ProposalId);
        });
    }

    [Fact]
    public void FailedNode_ReceivesMissedCommitAfterRecovery()
    {
        var cluster = CreateCluster();

        cluster.ElectLeader();
        cluster.SetNodeAvailability(5, false);

        var result = cluster.Propose("RegistrationStatus=Confirmed");

        Assert.True(result.Achieved);

        var failedNode = cluster.GetNodeDecisionStates()
            .Single(state => state.NodeId == 5);

        Assert.Equal(0, failedNode.CommittedCount);

        cluster.SetNodeAvailability(5, true);

        var restoredNode = cluster.GetNodeDecisionStates()
            .Single(state => state.NodeId == 5);

        Assert.Equal(1, restoredNode.CommittedCount);
        Assert.NotNull(restoredNode.LatestDecision);
        Assert.Equal(result.ProposalId,
            restoredNode.LatestDecision.ProposalId);
    }

    [Fact]
    public void FailedConsensus_DoesNotChangeNodeStates()
    {
        var cluster = CreateCluster();

        cluster.ElectLeader();

        cluster.SetVoteApproval(1, false);
        cluster.SetVoteApproval(2, false);
        cluster.SetVoteApproval(3, false);

        var result = cluster.Propose("RegistrationStatus=Cancelled");

        Assert.False(result.Achieved);

        var states = cluster.GetNodeDecisionStates();

        Assert.All(states, state =>
        {
            Assert.Equal(0, state.CommittedCount);
            Assert.Null(state.LatestDecision);
        });
    }
}