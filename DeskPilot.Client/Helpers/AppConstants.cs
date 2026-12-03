namespace DeskPilot.Client.Helpers
{
    public static class AppConstants
    {
        public const string ConnectedStatusText = "Đã kết nối Server";

        public static class HealthThresholds
        {
            public const double GaugeWarningPercent = 75.0;
            public const double GaugeDangerPercent = 90.0;
            public const double OverallRamWarningPercent = 90.0;
            public const double OverallCpuWarningPercent = 95.0;
            public const double MinFreeDiskGb = 10.0;
        }
    }
}
