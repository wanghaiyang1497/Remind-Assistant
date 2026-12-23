using System;
using Microsoft.Win32;
using System.Windows.Forms;

namespace RemindAssistant
{
    /// <summary>开机自启：写入 HKCU 的 Run 注册表项</summary>
    public static class AutoStart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "RemindAssistant";

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    if (k == null) return false;
                    return k.GetValue(ValueName) != null;
                }
            }
            catch { return false; }
        }

        public static void SetEnabled(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return;
                    if (on)
                        k.SetValue(ValueName, "\"" + Application.ExecutablePath + "\"");
                    else
                        k.DeleteValue(ValueName, false);
                }
            }
            catch { }
        }
    }
}
