namespace NetworkShow;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(initiallyOwned: true, @"Local\NetworkShowWidget", out bool createdNew);
        if (!createdNew)
        {
            return; // Already running in this user session.
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayContext());
        GC.KeepAlive(mutex);
    }
}
