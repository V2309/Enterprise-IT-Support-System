using System;

namespace DeskPilot.Server.Services.Common
{
    /// <summary>
    /// Shared DateTime UTC normalization helpers for PostgreSQL timestamp with time zone.
    /// </summary>
    public static class DateTimeExtensions
    {
        public static DateTime EnsureUtc(this DateTime value)
            => value.Kind switch
            {
                DateTimeKind.Utc => value,
                DateTimeKind.Local => value.ToUniversalTime(),
                _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
            };

        public static DateTime? EnsureUtc(this DateTime? value)
            => value?.EnsureUtc();
    }
}
