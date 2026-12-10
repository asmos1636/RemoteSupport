using System.Diagnostics;
using RemoteSupport.Shared;

namespace RemoteSupport.Client;

internal static class SystemCommandHandler
{
    public static void Execute(SystemCommandType command)
    {
        switch (command)
        {
            case SystemCommandType.Reboot:
                Process.Start("shutdown", "/r /t 10 /c \"Перезагрузка инициирована ИТ-поддержкой\"");
                break;
            case SystemCommandType.Shutdown:
                Process.Start("shutdown", "/s /t 10 /c \"Выключение инициировано ИТ-поддержкой\"");
                break;
            case SystemCommandType.LockWorkstation:
                NativeMethods.LockWorkStation();
                break;
            case SystemCommandType.LogOff:
                Process.Start("shutdown", "/l");
                break;
        }
    }

    private static class NativeMethods
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern bool LockWorkStation();
    }
}
