using RemoteSupport.Shared;

namespace RemoteSupport.Client;

/// <summary>
/// Приложение живёт как NotifyIcon в трее. Никакого скрытого поведения:
/// - иконка всегда видна (серая = ожидание, зелёная/мигающая = активная сессия);
/// - при входящем подключении показывается balloon tip с именем администратора;
/// - из контекстного меню пользователь в любой момент может посмотреть журнал
///   подключений или принудительно оборвать текущую сессию.
/// </summary>
public sealed class TrayAppContext : ApplicationContext
{
    private readonly NotifyIcon _trayIcon;
    private readonly AppConfig _config;
    private readonly ClientListener _listener;
    private readonly ToolStripMenuItem _statusMenuItem;
    private readonly Control _uiDispatcher;

    public TrayAppContext()
    {
        _config = AppConfig.LoadOrDefault();

        _statusMenuItem = new ToolStripMenuItem("Статус: ожидание подключений") { Enabled = false };

        var menu = new ContextMenuStrip();
        menu.Items.Add(_statusMenuItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Журнал подключений", null, (_, _) => OpenConnectionLog());
        menu.Items.Add("Разорвать текущую сессию", null, (_, _) => _listener.ForceDisconnectActiveSession());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("О программе", null, (_, _) => ShowAbout());
        menu.Items.Add("Выход", null, (_, _) => ExitApplication());

        _trayIcon = new NotifyIcon
        {
            Icon = TrayIcons.Idle,
            Visible = true,
            Text = "Удалённая поддержка — ожидание",
            ContextMenuStrip = menu,
        };

        // Keep a WinForms handle on the application (STA) thread even though the
        // client normally has no visible forms. Network callbacks must marshal UI here.
        _uiDispatcher = new Control();
        _ = _uiDispatcher.Handle;

        _listener = new ClientListener(_config, _uiDispatcher);
        _listener.SessionStarted += OnSessionStarted;
        _listener.SessionEnded += OnSessionEnded;
        _listener.ConsentRequested += OnConsentRequested;

        _listener.Start();
    }

    private void OnConsentRequested(object? sender, ConsentRequestEventArgs e)
    {
        // Выполняется в UI-потоке через Control.Invoke внутри ConsentForm.
        using var form = new ConsentForm(e.AdminLogin, e.AdminMachine, e.RemoteAddress);
        e.Accepted = form.ShowDialog() == DialogResult.OK;
    }

    private void OnSessionStarted(object? sender, SessionInfoEventArgs e)
    {
        _trayIcon.Icon = TrayIcons.ActiveSession;
        _trayIcon.Text = $"Удалённая поддержка — активна ({e.AdminLogin})";
        _statusMenuItem.Text = $"Статус: подключён {e.AdminLogin} ({e.RemoteAddress})";

        _trayIcon.BalloonTipTitle = "Подключение администратора";
        _trayIcon.BalloonTipText =
            $"К вашему компьютеру подключился: {e.AdminLogin}\nС машины: {e.AdminMachine} ({e.RemoteAddress})\nВремя: {DateTime.Now:HH:mm:ss}";
        _trayIcon.BalloonTipIcon = ToolTipIcon.Info;
        _trayIcon.ShowBalloonTip(8000);
    }

    private void OnSessionEnded(object? sender, SessionInfoEventArgs e)
    {
        _trayIcon.Icon = TrayIcons.Idle;
        _trayIcon.Text = "Удалённая поддержка — ожидание";
        _statusMenuItem.Text = "Статус: ожидание подключений";

        _trayIcon.BalloonTipTitle = "Сессия завершена";
        _trayIcon.BalloonTipText = $"Подключение администратора {e.AdminLogin} завершено.";
        _trayIcon.BalloonTipIcon = ToolTipIcon.Info;
        _trayIcon.ShowBalloonTip(5000);
    }

    private static void OpenConnectionLog()
    {
        var path = SessionLogger.LogFilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!File.Exists(path)) File.WriteAllText(path, "");
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
    }

    private static void ShowAbout()
    {
        MessageBox.Show(
            "Remote Support Client\nКорпоративный инструмент удалённой ИТ-поддержки.\nВсе подключения регистрируются в журнале и сопровождаются уведомлением.",
            "О программе", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void ExitApplication()
    {
        _listener.Stop();
        _trayIcon.Visible = false;
        _uiDispatcher.Dispose();
        Application.Exit();
    }
}
