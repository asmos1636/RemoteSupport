namespace RemoteSupport.Client;

/// <summary>
/// Модальное окно, которое видит пользователь ПЕРЕД началом сессии, если
/// в конфигурации включено RequireUserConsent. Всегда поверх всех окон.
/// </summary>
public sealed class ConsentForm : Form
{
    public ConsentForm(string adminLogin, string adminMachine, string remoteAddress)
    {
        Text = "Запрос удалённого подключения";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(420, 180);

        var label = new Label
        {
            Text = $"Администратор \"{adminLogin}\" ({adminMachine}, {remoteAddress})\n" +
                   "запрашивает удалённое подключение к вашему компьютеру.\n\n" +
                   "Разрешить подключение?",
            AutoSize = false,
            Dock = DockStyle.Top,
            Height = 110,
            Padding = new Padding(16),
        };

        var allowButton = new Button { Text = "Разрешить", DialogResult = DialogResult.OK, Width = 120, Height = 32 };
        var denyButton = new Button { Text = "Отклонить", DialogResult = DialogResult.Cancel, Width = 120, Height = 32 };

        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 50,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(8),
        };
        panel.Controls.Add(denyButton);
        panel.Controls.Add(allowButton);

        Controls.Add(label);
        Controls.Add(panel);

        AcceptButton = allowButton;
        CancelButton = denyButton;

        // Автоотклонение, если пользователь не ответил за 30 секунд — сессия не должна
        // висеть в ожидании бесконечно и выглядеть как незаметное удержание подключения.
        var timeout = new System.Windows.Forms.Timer { Interval = 30_000 };
        timeout.Tick += (_, _) =>
        {
            timeout.Stop();
            DialogResult = DialogResult.Cancel;
            Close();
        };
        timeout.Start();
        FormClosed += (_, _) => timeout.Dispose();
    }
}
