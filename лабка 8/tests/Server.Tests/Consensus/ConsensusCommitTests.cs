using Microsoft.Extensions.Logging.Abstractions;
using Server.Consensus.Services;
using Xunit;

namespace Server.Tests.Consensus;

public sealed class ConsensusCommitTests
{
    private static ClusterService CreateCluster()
    {
        return new ClusterService(
            Enumerable.Range(1, 5),
            NullLogger<ClusterService>.Instance);
    }

    [Fact]
    public void Propose_WithoutLeader_ThrowsException()
    {
        var cluster = CreateCluster();

        Assert.Throws<InvalidOperationException>(() =>
            cluster.Propose("RegistrationStatus=Confirmed"));

        Assert.Null(cluster.GetLatestCommittedDecision());
    }

    [Fact]
    public void Propose_WithMajority_CommitsDecision()
    {
        var cluster = CreateCluster();

        cluster.ElectLeader();

        var result = cluster.Propose(
            "RegistrationStatus=Confirmed");

        var decision = cluster.GetLatestCommittedDecision();

        Assert.True(result.Achieved);
        Assert.NotNull(decision);

        Assert.Equal(result.ProposalId, decision.ProposalId);
        Assert.Equal(result.LeaderId, decision.LeaderId);
        Assert.Equal(result.ProposedValue, decision.Value);
        Assert.Equal(5, decision.YesCount);
        Assert.Equal(3, decision.Majority);
    }

    [Fact]
    public void Propose_WithoutMajority_DoesNotCommitDecision()
    {
        var cluster = CreateCluster();

        cluster.ElectLeader();

        cluster.SetVoteApproval(1, false);
        cluster.SetVoteApproval(2, false);
        cluster.SetVoteApproval(3, false);

        var result = cluster.Propose(
            "RegistrationStatus=Confirmed");

        Assert.False(result.Achieved);
        Assert.Equal(2, result.YesCount);
        Assert.Null(cluster.GetLatestCommittedDecision());
        Assert.Empty(cluster.GetCommittedDecisions());
    }

    [Fact]
    public void Propose_FailedVote_DoesNotReplacePreviousDecision()
    {
        var cluster = CreateCluster();

        cluster.ElectLeader();

        var firstResult = cluster.Propose(
            "RegistrationStatus=Confirmed");

        Assert.True(firstResult.Achieved);

        cluster.SetVoteApproval(1, false);
        cluster.SetVoteApproval(2, false);
        cluster.SetVoteApproval(3, false);

        var secondResult = cluster.Propose(
            "RegistrationStatus=Cancelled");

        Assert.False(secondResult.Achieved);

        var latest = cluster.GetLatestCommittedDecision();

        Assert.NotNull(latest);
        Assert.Equal(
            "RegistrationStatus=Confirmed",
            latest.Value);

        Assert.Single(cluster.GetCommittedDecisions());
    }

    [Fact]
    public void Propose_AfterLeaderFailure_CommitsWithNewLeader()
    {
        var cluster = CreateCluster();

        cluster.ElectLeader();

        cluster.SetNodeAvailability(5, false);

        var result = cluster.Propose(
            "RegistrationStatus=Confirmed");

        var decision = cluster.GetLatestCommittedDecision();

        Assert.True(result.Achieved);
        Assert.Equal(4, result.LeaderId);
        Assert.Equal(4, result.YesCount);

        Assert.NotNull(decision);
        Assert.Equal(4, decision.LeaderId);
    }

    [Fact]
    public void Propose_WithTwoAvailableNodes_DoesNotCommit()
    {
        var cluster = CreateCluster();

        cluster.ElectLeader();

        cluster.SetNodeAvailability(5, false);
        cluster.SetNodeAvailability(4, false);
        cluster.SetNodeAvailability(3, false);

        var result = cluster.Propose(
            "RegistrationStatus=Confirmed");

        Assert.False(result.Achieved);
        Assert.Equal(2, result.AvailableNodes);
        Assert.Equal(3, result.Majority);
        Assert.Equal(2, result.YesCount);
        Assert.Equal(3, result.NoResponseCount);

        Assert.Empty(cluster.GetCommittedDecisions());
    }
}