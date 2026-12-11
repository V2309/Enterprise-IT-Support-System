using DeskPilot.Server.Models;
using DeskPilot.Server.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DeskPilot.Server.Data.Configuration
{
    public class AlertRuleConfiguration : IEntityTypeConfiguration<AlertRule>
    {
        public void Configure(EntityTypeBuilder<AlertRule> builder)
        {
            builder.ToTable("alert_rules");

            builder.HasKey(r => r.Id);

            builder.Property(r => r.Name)
                .IsRequired()
                .HasMaxLength(160);

            builder.Property(r => r.Description)
                .IsRequired()
                .HasMaxLength(500)
                .HasDefaultValue("");

            builder.Property(r => r.MetricType)
                .IsRequired()
                .HasConversion<string>()
                .HasMaxLength(32);

            builder.Property(r => r.ThresholdValue).HasDefaultValue(90.0);
            builder.Property(r => r.DurationSeconds).HasDefaultValue(180);
            builder.Property(r => r.CooldownMinutes).HasDefaultValue(30);

            builder.Property(r => r.Priority)
                .IsRequired()
                .HasConversion<string>()
                .HasMaxLength(20)
                .HasDefaultValue(TicketPriority.High)
                .HasSentinel((TicketPriority)(-1));

            builder.Property(r => r.Category)
                .IsRequired()
                .HasConversion<string>()
                .HasMaxLength(30)
                .HasDefaultValue(TicketCategory.Hardware)
                .HasSentinel((TicketCategory)(-1));

            builder.Property(r => r.AutoRemediateCommand)
                .HasMaxLength(64);

            builder.Property(r => r.CreateTicketOnTrigger).HasDefaultValue(true);
            builder.Property(r => r.SendEmailOnTrigger).HasDefaultValue(true);
            builder.Property(r => r.CriticalMachinesOnly).HasDefaultValue(false);
            builder.Property(r => r.IsEnabled).HasDefaultValue(true);
            builder.Property(r => r.CreatedAt).HasDefaultValueSql("NOW()");
            builder.Property(r => r.UpdatedAt).HasDefaultValueSql("NOW()");

            builder.HasIndex(r => new { r.IsEnabled, r.MetricType });
        }
    }
}
