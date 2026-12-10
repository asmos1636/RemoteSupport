namespace RemoteSupport.Client;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var singleInstanceMutex = new Mutex(initiallyOwned: true, "Global\\RemoteSupportClient_SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            // Клиент уже запущен — второй экземпляр просто завершается.
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayAppContext());
    }
}
