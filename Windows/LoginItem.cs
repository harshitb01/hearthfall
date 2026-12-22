using System;
using Microsoft.Win32;

namespace Hearthfall.Windows;

/// <summary>Starts the app when the user signs in, through the list that Windows Settings and Task Manager show too.</summary>
internal static class LoginItem
{
    private const string Name = "Hearthfall", Start = @"Software\Microsoft\Windows\CurrentVersion\Run",
        Switches = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    private static string Command => $"\"{Environment.ProcessPath}\"";

    public static bool IsOn
    {
        get
        {
            using var start = Registry.CurrentUser.OpenSubKey(Start);
            if (!string.Equals(start?.GetValue(Name) as string, Command, StringComparison.OrdinalIgnoreCase)) return false;
            // Windows notes here when the user switched an app off in its own list: the first byte is odd then.
            using var switches = Registry.CurrentUser.OpenSubKey(Switches);
            return switches?.GetValue(Name) is not byte[] { Length: > 0 } state || (state[0] & 1) == 0;
        }
        set
        {
            using var start = Registry.CurrentUser.CreateSubKey(Start);
            using var switches = Registry.CurrentUser.OpenSubKey(Switches, true);
            switches?.DeleteValue(Name, false);
            if (value) start.SetValue(Name, Command); else start.DeleteValue(Name, false);
        }
    }
}
