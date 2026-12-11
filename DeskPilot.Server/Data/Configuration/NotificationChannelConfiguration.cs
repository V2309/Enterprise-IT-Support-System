using DeskPilot.Server.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DeskPilot.Server.Data.Configuration
{
    public class NotificationChannelConfiguration : IEntityTypeConfiguration<NotificationChannel>
    {
        public void Configure(EntityTypeBuilder<NotificationChannel> builder)
        {
            builder.ToTable("notification_channels");

            builder.HasKey(c => c.Id);

            builder.Property(c => c.ChannelType).IsRequired().HasMaxLength(32);
            builder.Property(c => c.Name).IsRequired().HasMaxLength(120);
            builder.Property(c => c.IsEnabled).HasDefaultValue(false);
            builder.Property(c => c.ConfigJson).IsRequired().HasDefaultValue("{}");
            builder.Property(c => c.SubscribedEventsJson).IsRequired().HasDefaultValue("[]");
            builder.Property(c => c.CreatedAt).HasDefaultValueSql("NOW()");
            builder.Property(c => c.UpdatedAt).HasDefaultValueSql("NOW()");

            builder.HasIndex(c => c.ChannelType);
        }
    }
}
