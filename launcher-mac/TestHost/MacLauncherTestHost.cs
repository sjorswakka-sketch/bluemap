// A console program around MacLauncherCore.cs, so tools/build_mac_launcher.py can prove the Mac launcher's rules on Windows.
// It is not part of the Unity project (it lives outside Assets/). Nothing Mac is run here: shell scripts are printed, not run.
using System;
using System.IO;
using System.Text;
using BlueMapMacLauncher;

public static class MacLauncherTestHost
{
    public static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        // "quote <word>...": print the words quoted for /bin/sh, separated by spaces (the test runs them through a real sh).
        if (args.Length > 0 && args[0] == "quote")
        {
            var words = new string[args.Length - 1];
            for (int i = 1; i < args.Length; i++) words[i - 1] = Core.ShellQuote(args[i]);
            Console.Write(string.Join(" ", words));
            return 0;
        }
        Options options = Core.Configure(args, Console.Error);
        if (options == null) return 2;
        if (!options.Headless) { Console.Error.WriteLine("the test host only runs with --headless"); return 2; }
        if (options.Screenshot != null) { Console.Error.WriteLine("--screenshot needs the window (the Unity build)"); return 2; }
        TextWriter report = null;
        try
        {
            if (options.Report != null) report = new StreamWriter(options.Report, false, new UTF8Encoding(false));
            Core.Output = report == null ? Console.Out : (TextWriter)new Both(Console.Out, report);
            return Core.Headless(options);
        }
        finally
        {
            if (report != null) report.Dispose();
        }
    }

    sealed class Both : TextWriter
    {
        readonly TextWriter a, b;
        public Both(TextWriter a, TextWriter b) { this.a = a; this.b = b; }
        public override Encoding Encoding { get { return Encoding.UTF8; } }
        public override void Write(char value) { a.Write(value); b.Write(value); }
        public override void WriteLine(string value) { a.WriteLine(value); b.WriteLine(value); }
        public override void Flush() { a.Flush(); b.Flush(); }
    }
}
