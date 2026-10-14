using Avalonia;
using Avalonia.ReactiveUI;
using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Cogas;

sealed class Program
{
    /// <summary>What this launch was asked to do; read by <see cref="App"/> once the window exists.</summary>
    internal static StartupOptions Options { get; private set; } = StartupOptions.Default;

    // Initialization code. Don't use any Avalonia, FreeDesktop... or any other
    // standard .NET libraries until ApplicationMain is called: entropy causes fast
    // things to go wrong.
    [STAThread]
    public static void Main(string[] args)
    {
        Options = CommandLine.Parse(args);

        if (Options.Version || Options.Help)
        {
            var version = typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "dev";
            WriteToConsole(Options.Help ? CommandLine.HelpText(version) : $"Cogas {version}");
            return;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    /// <summary>
    /// Cogas is a WinExe, so it has no console of its own. Borrow the one it was
    /// started from, if any; output redirected to a file or pipe works either way.
    /// </summary>
    static void WriteToConsole(string text)
    {
        if (!Console.IsOutputRedirected && AttachConsole(AttachParentProcess))
        {
            var stdout = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
            Console.SetOut(stdout);
            // The shell has already printed its prompt; start on a fresh line.
            Console.WriteLine();
        }
        Console.WriteLine(text);
    }

    const int AttachParentProcess = -1;

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool AttachConsole(int dwProcessId);

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .WithInterFont()
        .LogToTrace()
        .UseReactiveUI();
}
