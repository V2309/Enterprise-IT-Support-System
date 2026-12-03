using DeskPilot.Server.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DeskPilot.Server.Data.Configuration
{
    public class DeviceBorrowRecordConfiguration : IEntityTypeConfiguration<DeviceBorrowRecord>
    {
        public void Configure(EntityTypeBuilder<DeviceBorrowRecord> builder)
        {
            builder.ToTable("device_borrow_records");

            builder.HasKey(b => b.Id);

            builder.Property(b => b.BorrowerName)
                   .IsRequired()
                   .HasMaxLength(150);

            builder.Property(b => b.BorrowerDepartment)
                   .IsRequired()
                   .HasMaxLength(100);

            builder.Property(b => b.BorrowerPhone)
                   .HasMaxLength(50);

            builder.Property(b => b.BorrowerEmail)
                   .HasMaxLength(150);

            builder.Property(b => b.MachineId)
                   .HasMaxLength(100);

            builder.Property(b => b.Status)
                   .HasConversion<string>()
                   .HasMaxLength(50);

            builder.Property(b => b.Purpose)
                   .HasMaxLength(500);

            builder.Property(b => b.InitialCondition)
                   .HasMaxLength(500);

            builder.Property(b => b.ReturnCondition)
                   .HasMaxLength(500);

            builder.Property(b => b.HandledBy)
                   .HasMaxLength(100);

            builder.Property(b => b.ReceivedBy)
                   .HasMaxLength(100);

            builder.HasOne(b => b.Device)
                   .WithMany()
                   .HasForeignKey(b => b.DeviceId)
                   .OnDelete(DeleteBehavior.Restrict);

            builder.HasIndex(b => b.DeviceId);
            builder.HasIndex(b => b.Status);
            builder.HasIndex(b => b.BorrowerName);
            builder.HasIndex(b => b.BorrowerDepartment);
            builder.HasIndex(b => b.ExpectedReturnDate);
        }
    }
}
