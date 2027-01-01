namespace Server.Tests;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Server.Data;
using Microsoft.Extensions.Configuration;
using Microsoft.Data.Sqlite;

public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection;
    private const string ConnectionString = "Data Source=TestDatabase;Mode=Memory;Cache=Shared";
    public CustomWebApplicationFactory()
    {
        _connection = new SqliteConnection(ConnectionString);
        _connection.Open();
    }
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            var descriptor = services.FirstOrDefault(s => s.ServiceType == typeof(DbContextOptions<AppDbContext>));
            if (descriptor != null)
            {
                services.Remove(descriptor);
            }

            services.AddDbContext<AppDbContext>(
                options => options.UseSqlite(ConnectionString)
            );
        });

        builder.ConfigureAppConfiguration((context, config) =>
        {
            Dictionary<string, string?> dict = new Dictionary<string, string?>();
            dict["Lab4:RaceConditionDelayMs"] = "100";
            dict["Lab4:TimeSynchronizationDelayMs"] = "10";
            config.AddInMemoryCollection(dict);
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _connection.Dispose();
        }

        base.Dispose(disposing);
    }
}