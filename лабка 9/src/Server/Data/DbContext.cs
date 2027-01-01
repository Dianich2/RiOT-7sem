namespace Server.Data;

using Server.Models;
using Microsoft.EntityFrameworkCore;


public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options) { }

    public DbSet<Event> Events { get; set; }
    public DbSet<Venue> Venues { get; set; }
    public DbSet<Participant> Participants { get; set; }
    public DbSet<Registration> Registrations { get; set; }
    public DbSet<Ticket> Tickets { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Ticket>()
            .HasOne(ticket => ticket.Registration)
            .WithOne(registration => registration.Ticket)
            .HasForeignKey<Ticket>(ticket => ticket.RegistrationId);

        modelBuilder.Entity<Registration>()
            .HasIndex(r => new { r.EventId, r.ParticipantId })
            .IsUnique();
    }
}
