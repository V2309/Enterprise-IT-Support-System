using DeskPilot.Server.Models;
using DeskPilot.Server.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DeskPilot.Server.Data.Configuration
{
    public class TicketConfiguration : IEntityTypeConfiguration<Ticket>
    {
        public void Configure(EntityTypeBuilder<Ticket> builder)
        {
            builder.ToTable("tickets");

            builder.HasKey(t => t.Id);

            builder.Property(t => t.MachineName)
                .IsRequired()
                .HasMaxLength(100);

            builder.Property(t => t.UserName)
                .IsRequired()
                .HasMaxLength(100);

            builder.Property(t => t.Description)
                .IsRequired();

            builder.Property(t => t.Status)
                .IsRequired()
                .HasConversion<string>()
                .HasMaxLength(30)
                .HasDefaultValue(TicketStatus.Open);

            builder.Property(t => t.Priority)
                .IsRequired()
                .HasConversion<string>()
                .HasMaxLength(20)
                .HasDefaultValue(TicketPriority.Medium)
                .HasSentinel((TicketPriority)(-1));

            builder.Property(t => t.Category)
                .IsRequired()
                .HasConversion<string>()
                .HasMaxLength(30)
                .HasDefaultValue(TicketCategory.Software)
                .HasSentinel((TicketCategory)(-1));

            builder.Property(t => t.TriageSource)
                .IsRequired()
                .HasMaxLength(20)
                .HasDefaultValue("Rule");

            builder.Property(t => t.IsRead)
                .HasDefaultValue(false);

            builder.Property(t => t.CreatedAt)
                .HasDefaultValueSql("NOW()");

            builder.Property(t => t.FirstResponseAt);
            builder.Property(t => t.SlaDueAt);
            builder.Property(t => t.SlaWarningSentAt);
            builder.Property(t => t.IsEscalated)
                .HasDefaultValue(false);
            builder.Property(t => t.EscalatedAt);
            builder.Property(t => t.EscalatedToName)
                .HasMaxLength(120);

            builder.Property(t => t.ResolvedAt);

            builder.Property(t => t.AssignedToName)
                .HasMaxLength(120);

            builder.Property(t => t.ResolvedByName)
                .HasMaxLength(120);

            builder.Property(t => t.SatisfactionRating);

            builder.Property(t => t.SatisfactionComment)
                .HasMaxLength(500);

            builder.Property(t => t.SatisfactionTarget)
                .HasMaxLength(20);

            builder.Property(t => t.RatedAt);

            builder.HasOne(t => t.AssignedToUser)
                .WithMany()
                .HasForeignKey(t => t.AssignedToUserId)
                .OnDelete(DeleteBehavior.SetNull);

            builder.HasOne(t => t.ResolvedByUser)
                .WithMany()
                .HasForeignKey(t => t.ResolvedByUserId)
                .OnDelete(DeleteBehavior.SetNull);

            builder.HasOne(t => t.EscalatedToUser)
                .WithMany()
                .HasForeignKey(t => t.EscalatedToUserId)
                .OnDelete(DeleteBehavior.SetNull);

            builder.HasIndex(t => t.MachineName);

            builder.HasIndex(t => t.Status);

            builder.HasIndex(t => t.Priority);

            builder.HasIndex(t => t.Category);

            builder.HasIndex(t => t.SlaDueAt);

            builder.HasIndex(t => t.AssignedToUserId);
        }
    }
}
