using System;

namespace DeskPilot.Server.Services.Common
{
    /// <summary>
    /// Shared case-insensitive enum parsing helper with fallback default.
    /// </summary>
    public static class EnumParser
    {
        public static TEnum ParseOrDefault<TEnum>(string? value, TEnum defaultValue) where TEnum : struct
        {
            if (string.IsNullOrWhiteSpace(value)) return defaultValue;
            return Enum.TryParse<TEnum>(value, true, out var result) ? result : defaultValue;
        }
    }
}
