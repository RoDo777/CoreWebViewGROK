namespace CoreWebView2
{
    internal static class Program
    {
        /// <summary>
        ///  The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main(string[] args)
        {
            // To customize application configuration such as set high DPI settings or default font,
            // see https://aka.ms/applicationconfiguration.
            ApplicationConfiguration.Initialize();
            bool replay = false;
            string? replayPath = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (!string.Equals(args[i], "--replay", StringComparison.OrdinalIgnoreCase)) continue;
                replay = true;
                if (i + 1 < args.Length && !args[i + 1].StartsWith('-'))
                    replayPath = args[i + 1];
            }
            Application.Run(new Form1(replay, replayPath));
        }
    }
}