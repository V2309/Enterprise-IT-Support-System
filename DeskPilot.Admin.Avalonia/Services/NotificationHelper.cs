using System;

namespace DeskPilot.Admin.Avalonia.Services
{
    public static class NotificationHelper
    {
        public static void Show(string title, string content)
        {
            Console.WriteLine($"[NOTIFICATION] {title}: {content}");
        }
    }
}
