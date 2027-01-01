using Microsoft.AspNetCore.Mvc;
using Server.Consensus.Services;
using Server.Consensus.Messages;

namespace Server.Controllers;

[ApiController]
[Route("api/consensus")]
public sealed class ConsensusController : ControllerBase
{
    private readonly ClusterService _cluster;

    public ConsensusController(ClusterService cluster)
    {
        _cluster = cluster;
    }

    [HttpGet("nodes")]
    public IActionResult GetNodes()
    {
        return Ok(new
        {
            TotalNodes = _cluster.TotalNodeCount,
            AvailableNodes = _cluster.GetAvailableNodes().Count,
            Majority = _cluster.Majority,
            Nodes = _cluster.GetNodes()
        });
    }

    [HttpGet("leader")]
    public IActionResult GetLeader()
    {
        return Ok(new
        {
            Leader = _cluster.GetLeader()
        });
    }

    [HttpPost("election")]
    public IActionResult StartElection()
    {
        var leader = _cluster.ElectLeader();

        return Ok(new
        {
            Leader = leader,
            Majority = _cluster.Majority
        });
    }

    [HttpPost("nodes/{nodeId:int}/availability")]
    public IActionResult SetAvailability(
        int nodeId,
        [FromQuery] bool available)
    {
        try
        {
            var node = _cluster.SetNodeAvailability(nodeId, available);

            return Ok(new
            {
                Node = node,
                Leader = _cluster.GetLeader()
            });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new
            {
                Message = ex.Message
            });
        }
    }

    [HttpPost("nodes/{nodeId:int}/heartbeat-response")]
    public IActionResult SetHeartbeatResponse(
    int nodeId,
    [FromQuery] bool responds)
    {
        try
        {
            var node = _cluster.SetHeartbeatResponse(nodeId, responds);

            return Ok(new
            {
                Node = node,
                RespondsToHeartbeat = responds
            });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { Message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { Message = ex.Message });
        }
    }

    [HttpPost("nodes/{nodeId:int}/heartbeat")]
    public IActionResult SendHeartbeat(
    int nodeId,
    [FromQuery] int senderNodeId)
    {
        try
        {
            var result = _cluster.SendHeartbeat(senderNodeId, nodeId);
            return Ok(result);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { Message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { Message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { Message = ex.Message });
        }
    }

    [HttpPost("nodes/{nodeId:int}/vote-approval")]
    public IActionResult SetVoteApproval(
    int nodeId,
    [FromQuery] bool approves)
    {
        try
        {
            var node = _cluster.SetVoteApproval(nodeId, approves);

            return Ok(new
            {
                Node = node,
                ApprovesProposals = approves
            });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { Message = ex.Message });
        }
    }

    [HttpPost("propose")]
    public IActionResult Propose([FromBody] ProposeRequest request)
    {
        if (request is null ||
            string.IsNullOrWhiteSpace(request.ProposedValue))
        {
            return BadRequest(new
            {
                Message = "Proposed value cannot be empty."
            });
        }

        try
        {
            var result = _cluster.Propose(request.ProposedValue);

            return Ok(result);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { Message = ex.Message });
        }
    }

    [HttpGet("committed/latest")]
    public IActionResult GetLatestCommittedDecision()
    {
        var decision = _cluster.GetLatestCommittedDecision();

        return Ok(new
        {
            HasCommittedDecision = decision is not null,
            Decision = decision
        });
    }

    [HttpGet("committed/history")]
    public IActionResult GetCommittedHistory()
    {
        var decisions = _cluster.GetCommittedDecisions();

        return Ok(new
        {
            Count = decisions.Count,
            Decisions = decisions
        });
    }

    [HttpGet("nodes/committed-state")]
    public IActionResult GetNodeCommittedStates()
    {
        var states = _cluster.GetNodeDecisionStates();

        return Ok(new
        {
            TotalNodes = states.Count,
            Nodes = states
        });
    }
}