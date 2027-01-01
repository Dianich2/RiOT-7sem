using Microsoft.EntityFrameworkCore;
using Server.Data;
using Server.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<DatabaseManager>();
builder.Services.AddSingleton<ReplicationService>();

builder.Services.AddDbContext<AppDbContext>(options =>
{
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("PrimaryConnection")
    );
});

builder.Services.AddControllers();

var app = builder.Build();

app.MapGet("/", () => "Server is running");
app.MapControllers();

app.Run();

public partial class Program { }