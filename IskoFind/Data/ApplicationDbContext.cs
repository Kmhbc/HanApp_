using IskoFind.Models.Entities;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace IskoFind.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<Item> Items => Set<Item>();

    public DbSet<ItemImage> ItemImages => Set<ItemImage>();

    public DbSet<Favorite> Favorites => Set<Favorite>();

    public DbSet<Claim> Claims => Set<Claim>();

    public DbSet<Conversation> Conversations => Set<Conversation>();

    public DbSet<ConversationParticipant> ConversationParticipants => Set<ConversationParticipant>();

    public DbSet<Message> Messages => Set<Message>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<Report> Reports => Set<Report>();

    public DbSet<CampusLocation> CampusLocations => Set<CampusLocation>();

    public DbSet<UserWarning> UserWarnings => Set<UserWarning>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // ApplicationUser unique external & student identifiers (filtered for nullable columns in SQL Server).
        modelBuilder.Entity<ApplicationUser>()
            .HasIndex(u => u.EntraObjectId)
            .IsUnique()
            .HasFilter("[EntraObjectId] IS NOT NULL");

        modelBuilder.Entity<ApplicationUser>()
            .HasIndex(u => u.StudentNumber)
            .IsUnique()
            .HasFilter("[StudentNumber] IS NOT NULL");

        // An item belongs to one registered user.
        modelBuilder.Entity<Item>()
            .HasOne(i => i.User)
            .WithMany()
            .HasForeignKey(i => i.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Item>()
            .HasIndex(i => new { i.IsHidden, i.ItemType, i.CreatedAt });

        modelBuilder.Entity<Item>()
            .HasIndex(i => i.ModerationStatus);

        // One item can have multiple images.
        modelBuilder.Entity<ItemImage>()
            .Property(img => img.ImagePath)
            .HasMaxLength(500);

        modelBuilder.Entity<ItemImage>()
            .HasOne(img => img.Item)
            .WithMany(i => i.Images)
            .HasForeignKey(img => img.ItemId)
            .OnDelete(DeleteBehavior.Cascade);

        // Prevent duplicate favorites.
        modelBuilder.Entity<Favorite>()
            .HasIndex(f => new { f.UserId, f.ItemId })
            .IsUnique();

        modelBuilder.Entity<Favorite>()
            .HasOne(f => f.User)
            .WithMany()
            .HasForeignKey(f => f.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Favorite>()
            .HasOne(f => f.Item)
            .WithMany(i => i.Favorites)
            .HasForeignKey(f => f.ItemId)
            .OnDelete(DeleteBehavior.Cascade);

        // Claims have two separate user relationships, an item relationship, and an optional conversation link.
        modelBuilder.Entity<Claim>()
            .HasOne(c => c.Claimant)
            .WithMany()
            .HasForeignKey(c => c.ClaimantId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Claim>()
            .HasOne(c => c.Finder)
            .WithMany()
            .HasForeignKey(c => c.FinderId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Claim>()
            .HasOne(c => c.Item)
            .WithMany(i => i.Claims)
            .HasForeignKey(c => c.ItemId)
            .OnDelete(DeleteBehavior.Cascade);

        // Use NoAction here to avoid SQL Server multiple-cascade-paths alongside Item -> Conversation and Item -> Claim.
        modelBuilder.Entity<Claim>()
            .HasOne(c => c.Conversation)
            .WithMany(conv => conv.Claims)
            .HasForeignKey(c => c.ConversationId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.NoAction);

        // Conversations belong to an item and an initiating user (one thread per initiator per item).
        modelBuilder.Entity<Conversation>()
            .HasIndex(c => new { c.ItemId, c.InitiatorId })
            .IsUnique();

        modelBuilder.Entity<Conversation>()
            .HasOne(c => c.Item)
            .WithMany(i => i.Conversations)
            .HasForeignKey(c => c.ItemId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Conversation>()
            .HasOne(c => c.Initiator)
            .WithMany()
            .HasForeignKey(c => c.InitiatorId)
            .OnDelete(DeleteBehavior.Restrict);

        // Conversation participants with per-user unread tracking.
        modelBuilder.Entity<ConversationParticipant>()
            .HasIndex(p => new { p.ConversationId, p.UserId })
            .IsUnique();

        modelBuilder.Entity<ConversationParticipant>()
            .HasIndex(p => new { p.UserId, p.HasUnread });

        modelBuilder.Entity<ConversationParticipant>()
            .HasOne(p => p.Conversation)
            .WithMany(c => c.Participants)
            .HasForeignKey(p => p.ConversationId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<ConversationParticipant>()
            .HasOne(p => p.User)
            .WithMany()
            .HasForeignKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        // Conversation messages (SenderId is nullable to allow system-generated handover messages).
        modelBuilder.Entity<Message>()
            .HasOne(m => m.Conversation)
            .WithMany(c => c.Messages)
            .HasForeignKey(m => m.ConversationId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Message>()
            .HasOne(m => m.Sender)
            .WithMany()
            .HasForeignKey(m => m.SenderId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Item abuse/moderation reports.
        modelBuilder.Entity<Report>()
            .HasOne(r => r.Item)
            .WithMany(i => i.Reports)
            .HasForeignKey(r => r.ItemId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Report>()
            .HasOne(r => r.Reporter)
            .WithMany()
            .HasForeignKey(r => r.ReporterId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Report>()
            .HasOne(r => r.ReviewedByUser)
            .WithMany()
            .HasForeignKey(r => r.ReviewedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.NoAction);

        // Administrator-issued user warnings.
        modelBuilder.Entity<UserWarning>()
            .HasOne(w => w.User)
            .WithMany(u => u.Warnings)
            .HasForeignKey(w => w.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<UserWarning>()
            .HasOne(w => w.IssuedByUser)
            .WithMany()
            .HasForeignKey(w => w.IssuedByUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.NoAction);

        // User notifications.
        modelBuilder.Entity<Notification>(entity =>
        {
            entity.Property(n => n.Type).HasMaxLength(50);
            entity.Property(n => n.Title).HasMaxLength(150);
            entity.Property(n => n.Message).HasMaxLength(500);
            entity.Property(n => n.ReferenceType).HasMaxLength(50);

            entity.HasIndex(n => new { n.UserId, n.IsRead });

            entity.HasOne(n => n.User)
                .WithMany()
                .HasForeignKey(n => n.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Campus location lookup entries.
        modelBuilder.Entity<CampusLocation>(entity =>
        {
            entity.Property(l => l.Campus).HasMaxLength(150);
            entity.Property(l => l.LocationName).HasMaxLength(150);

            entity.HasIndex(l => new { l.Campus, l.LocationName })
                .IsUnique();
        });
    }
}