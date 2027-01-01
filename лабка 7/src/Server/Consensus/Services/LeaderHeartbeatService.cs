using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Server.Consensus.Nodes;

namespace Server.Consensus.Services;

public sealed class LeaderHeartbeatService : BackgroundService
{
    private static readonly TimeSpan CheckInterval =
        TimeSpan.FromSeconds(3);

    private readonly ClusterService _cluster;
    private readonly ILogger<LeaderHeartbeatService> _logger;

    public LeaderHeartbeatService(
        ClusterService cluster,
        ILogger<LeaderHeartbeatService> logger)
    {
        _cluster = cluster;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "Leader heartbeat monitor started | Interval: {Interval}",
            CheckInterval);

        using var timer = new PeriodicTimer(CheckInterval);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                CheckLeader();
            }
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            _logger.LogInformation(
                "Leader heartbeat monitor stopped");
        }
    }

    private void CheckLeader()
    {
        var leader = _cluster.GetLeader();

        if (leader is null)
        {
            _logger.LogDebug(
                "Heartbeat skipped | No leader elected");

            return;
        }

        var follower = _cluster.GetAvailableNodes()
            .Where(node =>
                node.Id != leader.Id &&
                node.Role == NodeRole.Follower)
            .OrderBy(node => node.Id)
            .FirstOrDefault();

        if (follower is null)
        {
            _logger.LogDebug(
                "Heartbeat skipped | No available follower");

            return;
        }

        try
        {
            var result = _cluster.SendHeartbeat(
                follower.Id,
                leader.Id);

            if (!result.Responded)
            {
                _logger.LogWarning(
                    "Automatic heartbeat detected failure | " +
                    "Old leader: {OldLeaderId} | New leader: {NewLeaderId}",
                    leader.Id,
                    result.CurrentLeader?.Id);
            }
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(
                ex,
                "Heartbeat check skipped because cluster state changed");
        }
        catch (KeyNotFoundException ex)
        {
            _logger.LogWarning(
                ex,
                "Heartbeat check skipped because a node was not found");
        }
    }
}