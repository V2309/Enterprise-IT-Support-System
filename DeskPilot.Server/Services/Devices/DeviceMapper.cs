using DeskPilot.Server.Models;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Server.Services.Devices
{
    /// <summary>
    /// Shared Device entity-to-DTO mapper.
    /// </summary>
    public static class DeviceMapper
    {
        public static DeviceDto ToDto(Device d) => new()
        {
            Id = d.Id,
            DeviceCode = d.DeviceCode,
            Name = d.Name,
            DeviceType = d.DeviceType.ToString(),
            SerialNumber = d.SerialNumber,
            Model = d.Model,
            Manufacturer = d.Manufacturer,
            IpAddress = d.IpAddress,
            MacAddress = d.MacAddress,
            Department = d.Department,
            AssignedTo = d.AssignedTo,
            Status = d.Status.ToString(),
            Specifications = d.Specifications,
            Notes = d.Notes,
            PurchaseDate = d.PurchaseDate,
            WarrantyExpiry = d.WarrantyExpiry,
            CreatedAt = d.CreatedAt,
            UpdatedAt = d.UpdatedAt
        };
    }
}
