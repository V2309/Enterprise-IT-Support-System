using DeskPilot.Server.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DeskPilot.Server.Data.Configuration
{
    public class AlertEventConfiguration : IEntityTypeConfiguration<AlertEvent>
    {
        public void Configure(EntityTypeBuilder<AlertEvent> builder)
        {
            builder.ToTable("alert_events");

            builder.HasKey(e => e.Id);

            builder.Property(e => e.RuleName).IsRequired().HasMaxLength(160);
            builder.Property(e => e.EventType).IsRequired().HasMaxLength(40);
            builder.Property(e => e.Severity).IsRequired().HasMaxLength(20);
            builder.Property(e => e.MachineName).IsRequired().HasMaxLength(100);
            builder.Property(e => e.Title).IsRequired().HasMaxLength(250);
            builder.Property(e => e.Message).IsRequired().HasMaxLength(2000);
            builder.Property(e => e.ActionTaken).HasMaxLength(250);
            builder.Property(e => e.EmailError).HasMaxLength(500);
            builder.Property(e => e.CreatedAt).HasDefaultValueSql("NOW()");

            builder.HasIndex(e => e.CreatedAt);
            builder.HasIndex(e => new { e.EventType, e.CreatedAt });
            builder.HasIndex(e => e.MachineName);
        }
    }
}
