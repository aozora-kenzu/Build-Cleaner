using Avalonia;
using Avalonia.Media;
using BuildCleaner.Core.Runtime;
using System.Runtime.InteropServices;

namespace BuildCleaner.App;

public static class Program
{
    private const string SingleInstanceMutexName = "Local\\AozoraKenzu.BuildCleaner.SingleInstance";
    private const int SwRestore = 9;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowW(string? className, string windowName);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr windowHandle, int command);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr windowHandle);

    [STAThread]
    public static void Main(string[] args)
    {
        using (SingleInstanceLock? instanceLock = SingleInstanceLock.TryAcquire(SingleInstanceMutexName))
        {
            if (instanceLock is null)
            {
                ActivateExistingInstance();
                return;
            }

            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
    }

    private static void ActivateExistingInstance()
    {
        IntPtr windowHandle = FindWindowW(null, "Build-Cleaner");
        if (windowHandle == IntPtr.Zero)
        {
            return;
        }

        ShowWindow(windowHandle, SwRestore);
        SetForegroundWindow(windowHandle);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new FontManagerOptions
            {
                DefaultFamilyName = "avares://BuildCleaner/Assets/Fonts/#Ioskeley Mono Medium"
            })
            .LogToTrace();
}
