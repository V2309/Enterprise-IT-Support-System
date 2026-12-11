using DeskPilot.Server.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DeskPilot.Server.Data.Configuration
{
    public class RoleConfiguration : IEntityTypeConfiguration<Role>
    {
        public void Configure(EntityTypeBuilder<Role> builder)
        {
            builder.ToTable("roles");

            builder.HasKey(r => r.Id);

            builder.Property(r => r.Name)
                .IsRequired()
                .HasMaxLength(64);

            builder.Property(r => r.Description)
                .IsRequired()
                .HasMaxLength(250)
                .HasDefaultValue("");

            builder.Property(r => r.PermissionsJson)
                .IsRequired()
                .HasDefaultValue("[]");

            builder.Property(r => r.IsSystem)
                .HasDefaultValue(false);

            builder.Property(r => r.CreatedAt)
                .HasDefaultValueSql("NOW()");

            builder.HasIndex(r => r.Name).IsUnique();
        }
    }
}
