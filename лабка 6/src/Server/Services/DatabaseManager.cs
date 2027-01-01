namespace Server.Services;

using Microsoft.EntityFrameworkCore;
using Server.Data;
using Npgsql;

public class DatabaseManager
{
    private readonly string _primaryConnection;
    private readonly string _replicaConnection;
    private bool _useReplica = false;
    private bool _replicaSynchronized = false;

    private readonly Func<AppDbContext>? _testPrimaryFactory;
    private readonly Func<AppDbContext>? _testReplicaFactory;

    private bool _primaryTestAvailable = true;
    private bool _replicaTestAvailable = true;

    public string ActiveDatabase => Volatile.Read(ref _useReplica) ? "Replica" : "Primary";
    public bool IsUsingReplica => Volatile.Read(ref _useReplica);

    public DatabaseManager(IConfiguration configuration)
    {
        _primaryConnection =
            configuration.GetConnectionString("PrimaryConnection")
            ?? throw new InvalidOperationException("Primary connection is not configured.");

        _replicaConnection =
            configuration.GetConnectionString("ReplicaConnection")
            ?? throw new InvalidOperationException("Replica connection is not configured.");
    }

    public DatabaseManager(
    Func<AppDbContext> primaryFactory,
    Func<AppDbContext> replicaFactory)
    {
        _primaryConnection = "";
        _replicaConnection = "";

        _testPrimaryFactory = primaryFactory;
        _testReplicaFactory = replicaFactory;
    }

    public AppDbContext CreatePrimaryContext()
    {
        if (_testPrimaryFactory != null)
        {
            return _testPrimaryFactory();
        }

        var option = new DbContextOptionsBuilder<AppDbContext>()
        .UseNpgsql(_primaryConnection)
        .Options;

        var context = new AppDbContext(option);

        return context;
    }
    public AppDbContext CreateReplicaContext()
    {
        if (_testReplicaFactory != null)
        {
            return _testReplicaFactory();
        }

        var option = new DbContextOptionsBuilder<AppDbContext>()
        .UseNpgsql(_replicaConnection)
        .Options;

        var context = new AppDbContext(option);

        return context;
    }

    public AppDbContext CreateActiveContext()
    {
        return Volatile.Read(ref _useReplica) ? CreateReplicaContext() : CreatePrimaryContext();
    }

    public async Task<bool> IsPrimaryAvailableAsync()
    {
        if (_testPrimaryFactory != null && !Volatile.Read(ref _primaryTestAvailable))
        {
            return false;
        }
        await using var context = CreatePrimaryContext();
        return await context.Database.CanConnectAsync();
    }

    public async Task<bool> IsReplicaAvailableAsync()
    {
        if (_testReplicaFactory != null && !Volatile.Read(ref _replicaTestAvailable))
        {
            return false;
        }
        await using var context = CreateReplicaContext();
        return await context.Database.CanConnectAsync();
    }

    public async Task<bool> CheckAndFailoverAsync()
    {
        if (Volatile.Read(ref _useReplica))
        {
            return await IsReplicaAvailableAsync();
        }

        var isPrimaryAvailable = await IsPrimaryAvailableAsync();
        if (isPrimaryAvailable)
        {
            return true;
        }

        if (!IsReplicaSynchronized || !await IsReplicaAvailableAsync())
        {
            return false;
        }

        Volatile.Write(ref _useReplica, true);
        return true;
    }

    public void SwitchToPrimary()
    {
        Volatile.Write(ref _useReplica, false);
    }

    public void SetReplicaSynchronized(bool value)
    {
        Volatile.Write(ref _replicaSynchronized, value);
    }

    public void ClearConnectionPools()
    {
        NpgsqlConnection.ClearAllPools();
    }

    public bool IsReplicaSynchronized => Volatile.Read(ref _replicaSynchronized);


    public void SetTestAvailability(
    bool primaryAvailable,
    bool replicaAvailable)
    {
        if (_testPrimaryFactory == null || _testReplicaFactory == null)
        {
            throw new InvalidOperationException(
                "Test availability can only be changed in test mode."
            );
        }

        Volatile.Write(ref _primaryTestAvailable, primaryAvailable);
        Volatile.Write(ref _replicaTestAvailable, replicaAvailable);
    }
}