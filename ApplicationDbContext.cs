using Microsoft.EntityFrameworkCore;
using MessengerServer.Models;

public class ApplicationDbContext : DbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<User> Users { get; set; }
    public DbSet<ChatRoom> ChatRooms { get; set; }
    public DbSet<ChatRoomParticipant> ChatRoomParticipants { get; set; }
    public DbSet<Message> Messages { get; set; }
    public DbSet<Image> Images { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ChatRoomParticipant>()
            .HasIndex(p => new { p.ChatRoomId, p.UserId })
            .IsUnique();

        modelBuilder.Entity<User>()
            .Property(u => u.CreatedAt)
            .HasDefaultValueSql("GETDATE()");

        modelBuilder.Entity<User>()
            .Property(u => u.Status)
            .HasDefaultValue("Offline");

        modelBuilder.Entity<ChatRoom>()
            .Property(c => c.CreatedAt)
            .HasDefaultValueSql("GETDATE()");

        modelBuilder.Entity<ChatRoom>()
            .Property(c => c.IsGroup)
            .HasDefaultValue(true);

        modelBuilder.Entity<ChatRoomParticipant>()
            .Property(p => p.JoinedAt)
            .HasDefaultValueSql("GETDATE()");

        modelBuilder.Entity<Message>()
            .Property(m => m.SentAt)
            .HasDefaultValueSql("GETDATE()");

        modelBuilder.Entity<Message>()
            .Property(m => m.MessageType)
            .HasDefaultValue("Text");

        modelBuilder.Entity<Message>()
            .Property(m => m.IsRead)
            .HasDefaultValue(false);

        modelBuilder.Entity<Image>()
            .Property(i => i.UploadedAt)
            .HasDefaultValueSql("GETDATE()");
    }
}