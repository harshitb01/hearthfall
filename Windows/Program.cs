using System;
using System.Threading;
using Forms = System.Windows.Forms;

namespace Hearthfall.Windows;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var running = new Mutex(true, @"Local\Hearthfall", out var isFirst);
        using var openAgain = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Hearthfall.Open");
        if (!isFirst)
        {
            // Starting the app a second time opens the controls of the one that is running.
            Native.AllowSetForegroundWindow(-1);
            openAgain.Set();
            return;
        }

        // A failure ends the app and is recorded by Windows, instead of asking what to do on every frame.
        Forms.Application.SetUnhandledExceptionMode(Forms.UnhandledExceptionMode.ThrowException);
        Forms.Application.EnableVisualStyles();
        Forms.Application.SetCompatibleTextRenderingDefault(false);
        Forms.Application.SetColorMode(Forms.SystemColorMode.System);
        using var app = new App();
        var waiting = ThreadPool.RegisterWaitForSingleObject(openAgain, (_, _) => app.OpenAgain(), null, Timeout.Infinite, false);
        Forms.Application.Run(app);
        waiting.Unregister(null);
    }
}
