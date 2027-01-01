namespace Server.Tests;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Server.Data;
using Microsoft.Extensions.Configuration;

public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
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
                options => options.UseInMemoryDatabase("TestDatabase")
            );
        });

        builder.ConfigureAppConfiguration((context, config) =>
        {
            Dictionary<string, string?> dict = new Dictionary<string, string?>();
            dict["Lab3:RaceConditionDelayMs"] = "100";
            dict["Lab3:TimeSynchronizationDelayMs"] = "10";
            config.AddInMemoryCollection(dict);
        });
    }
}