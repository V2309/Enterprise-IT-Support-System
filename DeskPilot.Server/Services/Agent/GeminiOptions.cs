using System;

namespace DeskPilot.Server.Services.Agent
{
    public class GeminiOptions
    {
        public const string SectionName = "Gemini";
        public string ApiKey { get; set; } = string.Empty;
        public string Model { get; set; } = "gemini-3.8-flash";
        public string[] FallbackModels { get; set; } = new[] { "gemini-2.5-flash", "gemini-2.5-flash-lite" };
        public int MaxRetriesPerModel { get; set; } = 2;
        public int AttemptTimeoutSeconds { get; set; } = 18;
        public int MaxLoopDurationSeconds { get; set; } = 45;
        public int MaxRepeatedToolFailures { get; set; } = 2;
        public int MaxTotalTokensPerRun { get; set; } = 12000;
    }
}
