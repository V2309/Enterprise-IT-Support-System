using DeskPilot.Server.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DeskPilot.Server.Data.Configuration
{
    public class SlaPolicyConfiguration : IEntityTypeConfiguration<SlaPolicy>
    {
        public void Configure(EntityTypeBuilder<SlaPolicy> builder)
        {
            builder.ToTable("sla_policies");

            builder.HasKey(p => p.Id);

            builder.Property(p => p.Priority)
                .IsRequired()
                .HasConversion<string>()
                .HasMaxLength(20);

            builder.HasIndex(p => p.Priority).IsUnique();

            builder.Property(p => p.TargetMinutes).IsRequired();
            builder.Property(p => p.WarningBeforeMinutes).IsRequired();
            builder.Property(p => p.AutoEscalate).HasDefaultValue(true);
            builder.Property(p => p.UpdatedAt).HasDefaultValueSql("NOW()");
        }
    }
}
