using System;
using Microsoft.Extensions.Configuration;

namespace DeskPilot.Client.Services
{
    public sealed class ClientSettings
    {
        public string HubUrl { get; init; } = "http://localhost:5000/supportHub";
        public string ApiKey { get; init; } = string.Empty;
        public string PortalUrl { get; init; } = "http://localhost:3000/borrow";
        public int HeartbeatIntervalSeconds { get; init; } = 3;

        public string ServerBaseUrl
        {
            get
            {
                const string hubSuffix = "/supportHub";
                var trimmed = HubUrl.TrimEnd('/');
                if (trimmed.EndsWith(hubSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    return trimmed.Substring(0, trimmed.Length - hubSuffix.Length);
                }
                return trimmed;
            }
        }

        public static ClientSettings Load()
        {
            var config = new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
                .AddJsonFile("appsettings.local.json", optional: true, reloadOnChange: false)
                .AddEnvironmentVariables("DESKPILOT_")
                .Build();

            var section = config.GetSection("ServerSettings");
            var interval = int.TryParse(section["HeartbeatIntervalSeconds"], out var parsed) && parsed >= 1
                ? parsed
                : 3;

            return new ClientSettings
            {
                HubUrl = section["HubUrl"] ?? "http://localhost:5000/supportHub",
                ApiKey = section["ApiKey"] ?? string.Empty,
                PortalUrl = section["PortalUrl"] ?? "http://localhost:3000/borrow",
                HeartbeatIntervalSeconds = interval
            };
        }
    }
}
