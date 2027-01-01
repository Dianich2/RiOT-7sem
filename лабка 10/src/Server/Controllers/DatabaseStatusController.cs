
using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace Server.Controllers;

[ApiController]
[Route("api/database")]
public class DatabaseStatusController : ControllerBase
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<DatabaseStatusController> _logger;

    public DatabaseStatusController(
        IConfiguration configuration,
        ILogger<DatabaseStatusController> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    private async Task<object> CheckConnectionAsync(
        string connectionName,
        bool expectedStandby,
        CancellationToken cancellationToken)
    {
        var connectionString =
            _configuration.GetConnectionString(connectionName);

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return new
            {
                Status = "NOT_CONFIGURED"
            };
        }

        try
        {
            var builder = new NpgsqlConnectionStringBuilder(
                connectionString)
            {
                Timeout = 3,
                CommandTimeout = 3
            };

            await using var connection =
                new NpgsqlConnection(builder.ConnectionString);

            await connection.OpenAsync(cancellationToken);

            await using var command = new NpgsqlCommand(
                "SELECT pg_is_in_recovery()",
                connection);

            var isStandby = (bool)(await command.ExecuteScalarAsync(
                cancellationToken) ?? false);

            return new
            {
                Status = isStandby == expectedStandby
                    ? "AVAILABLE"
                    : "UNEXPECTED_ROLE",
                Role = isStandby ? "STANDBY" : "PRIMARY"
            };
        }
        catch (Exception ex) when (
            ex is NpgsqlException ||
            ex is TimeoutException ||
            ex is InvalidOperationException)
        {
            _logger.LogWarning(
                ex,
                "Database endpoint {ConnectionName} unavailable",
                connectionName);

            return new
            {
                Status = "UNAVAILABLE"
            };
        }
    }

    [HttpGet("status")]
    public async Task<IActionResult> GetStatus(
        CancellationToken cancellationToken)
    {
        var write = await CheckConnectionAsync(
            "PrimaryConnection",
            expectedStandby: false,
            cancellationToken);

        var read = await CheckConnectionAsync(
            "ReplicaConnection",
            expectedStandby: true,
            cancellationToken);

        return Ok(new
        {
            WriteEndpoint = write,
            ReadEndpoint = read,
            CheckedAt = DateTimeOffset.UtcNow
        });
    }
}
