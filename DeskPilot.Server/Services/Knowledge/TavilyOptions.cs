namespace DeskPilot.Server.Services.Knowledge
{
    public class TavilyOptions
    {
        public const string SectionName = "Tavily";
        public string ApiKey { get; set; } = string.Empty;
        public int MaxResults { get; set; } = 4;
        public string SearchDepth { get; set; } = "basic";
        public int TimeoutSeconds { get; set; } = 12;
    }
}
