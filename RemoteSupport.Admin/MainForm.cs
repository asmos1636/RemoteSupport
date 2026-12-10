using System.Drawing;
using System.Windows.Forms;

namespace RemoteSupport.Admin;

/// <summary>
/// Основная административная консоль RemoteSupport.
/// На этом этапе реализована оболочка интерфейса; живые данные AD появятся
/// после отдельной реализации и проверки LDAP-интеграции.
/// </summary>
public sealed class MainForm : Form
{
    private static readonly Color Bg = Color.FromArgb(15, 18, 24);
    private static readonly Color Sidebar = Color.FromArgb(19, 23, 31);
    private static readonly Color Surface = Color.FromArgb(25, 30, 40);
    private static readonly Color SurfaceAlt = Color.FromArgb(31, 37, 49);
    private static readonly Color Border = Color.FromArgb(48, 57, 72);
    private static readonly Color TextMain = Color.FromArgb(235, 239, 246);
    private static readonly Color TextMuted = Color.FromArgb(145, 157, 176);
    private static readonly Color Accent = Color.FromArgb(79, 140, 255);
    private static readonly Color Green = Color.FromArgb(58, 190, 130);

    private readonly Panel _pageHost = new() { Dock = DockStyle.Fill, Padding = new Padding(28, 22, 28, 24), BackColor = Bg };
    private readonly Label _pageTitle = new() { AutoSize = true, ForeColor = TextMain, Font = new Font("Segoe UI Semibold", 18F, FontStyle.Bold) };
    private readonly Label _pageSubtitle = new() { AutoSize = true, ForeColor = TextMuted, Font = new Font("Segoe UI", 9.5F) };
    private readonly Label _connectionStatus = new() { AutoSize = true, ForeColor = TextMuted, Text = "Каталог не подключён" };
    private readonly string _domainName = "uuppo.ru";
    private readonly string _adminGroup = "RemoteSupport-Admins";
    private readonly UpdateSettings _updateSettings = UpdateSettingsStore.Load();
    private CancellationTokenSource? _updateCancellation;

    public MainForm()
    {
        Text = "RemoteSupport — Консоль администратора";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1120, 720);
        Size = new Size(1480, 920);
        BackColor = Bg;
        ForeColor = TextMain;
        Font = new Font("Segoe UI", 9F);
        BuildShell();
        ShowDashboard();
        Shown += async (_, _) => await CheckUpdatesOnStartupAsync();
    }

    private void BuildShell()
    {
        var sidebar = new Panel { Dock = DockStyle.Left, Width = 238, BackColor = Sidebar, Padding = new Padding(16, 20, 14, 16) };

        var brand = new Panel { Dock = DockStyle.Top, Height = 76 };
        var logo = new Label
        {
            Text = "RS", TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI Semibold", 15F, FontStyle.Bold),
            ForeColor = Color.White, BackColor = Accent, Size = new Size(42, 42),
            Location = new Point(2, 2)
        };
        var brandName = new Label { Text = "RemoteSupport", AutoSize = true, Font = new Font("Segoe UI Semibold", 13F, FontStyle.Bold), ForeColor = TextMain, Location = new Point(54, 4) };
        var brandCaption = new Label { Text = "ADMIN CONSOLE", AutoSize = true, Font = new Font("Segoe UI", 8F, FontStyle.Bold), ForeColor = TextMuted, Location = new Point(55, 29) };
        brand.Controls.AddRange(new Control[] { logo, brandName, brandCaption });

        var nav = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, AutoScroll = true, BackColor = Sidebar,
            Padding = new Padding(0, 8, 0, 0)
        };
        nav.Controls.Add(NavButton("Обзор", "◫", ShowDashboard, true));
        nav.Controls.Add(NavButton("Компьютеры", "▣", ShowDevices));
        nav.Controls.Add(NavButton("Active Directory", "⌘", ShowDirectory));
        nav.Controls.Add(NavButton("Сеансы", "⇄", ShowSessions));
        nav.Controls.Add(NavButton("Журнал событий", "≡", ShowEvents));
        nav.Controls.Add(NavButton("Настройки", "⚙", ShowSettings));

        var sideFooter = new Panel { Dock = DockStyle.Bottom, Height = 78, Padding = new Padding(4, 10, 4, 0) };
        var footerLine = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Border };
        var footerLabel = new Label { Text = "ДОМЕН", AutoSize = true, ForeColor = TextMuted, Font = new Font("Segoe UI", 8F, FontStyle.Bold), Location = new Point(4, 14) };
        var footerDomain = new Label { Text = _domainName, AutoSize = true, ForeColor = TextMain, Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold), Location = new Point(4, 34) };
        sideFooter.Controls.AddRange(new Control[] { footerLine, footerLabel, footerDomain });
        sidebar.Controls.Add(nav);
        sidebar.Controls.Add(brand);
        sidebar.Controls.Add(sideFooter);

        var header = new Panel { Dock = DockStyle.Top, Height = 68, BackColor = Surface, Padding = new Padding(24, 0, 24, 0) };
        var headerTitle = new Label { Text = "Управление ИТ-инфраструктурой", AutoSize = true, ForeColor = TextMain, Font = new Font("Segoe UI Semibold", 11F, FontStyle.Bold), Location = new Point(24, 23) };
        var domainPill = new Label { Text = "●  " + _domainName, AutoSize = true, ForeColor = Green, BackColor = SurfaceAlt, Padding = new Padding(10, 7, 10, 7), Location = new Point(360, 15) };
        var connectButton = new Button
        {
            Text = "Подключиться к ПК", Width = 170, Height = 36,
            FlatStyle = FlatStyle.Flat, BackColor = Accent, ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold),
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        connectButton.FlatAppearance.BorderSize = 0;
        connectButton.Location = new Point(Width - 455, 15);
        connectButton.Click += (_, _) => OpenConnectForm();
        header.Resize += (_, _) => connectButton.Left = header.ClientSize.Width - connectButton.Width - 24;
        header.Controls.AddRange(new Control[] { headerTitle, domainPill, connectButton });

        var pageHeader = new Panel { Dock = DockStyle.Top, Height = 72, BackColor = Bg };
        pageHeader.Controls.Add(_pageSubtitle);
        pageHeader.Controls.Add(_pageTitle);
        _pageTitle.Location = new Point(0, 0);
        _pageSubtitle.Location = new Point(2, 39);

        _pageHost.Controls.Add(pageHeader);
        _pageHost.Controls.Add(_contentPanel);
        Controls.Add(_pageHost);
        Controls.Add(sidebar);
        Controls.Add(header);
    }

    private readonly Panel _contentPanel = new() { Dock = DockStyle.Fill, BackColor = Bg };

    private Button NavButton(string title, string glyph, Action action, bool selected = false)
    {
        var button = new Button
        {
            Text = "  " + glyph + "     " + title,
            Width = 204, Height = 43, TextAlign = ContentAlignment.MiddleLeft,
            FlatStyle = FlatStyle.Flat, BackColor = selected ? SurfaceAlt : Sidebar,
            ForeColor = selected ? Color.White : TextMuted,
            Font = new Font("Segoe UI", 9.5F, selected ? FontStyle.Bold : FontStyle.Regular),
            Margin = new Padding(0, 3, 0, 3), Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = SurfaceAlt;
        button.Click += (_, _) => action();
        return button;
    }

    private void SetPage(string title, string subtitle, Control content)
    {
        _pageTitle.Text = title;
        _pageSubtitle.Text = subtitle;
        _contentPanel.Controls.Clear();
        content.Dock = DockStyle.Fill;
        _contentPanel.Controls.Add(content);
    }

    private void ShowDashboard()
    {
        var root = new Panel { BackColor = Bg, AutoScroll = true };
        var intro = InfoBanner("Обзор инфраструктуры", $"Домен {_domainName} · группа доступа { _adminGroup }",
            "Подключение к Active Directory ещё не настроено. Показатели появятся после реализации и проверки LDAP-интеграции.");
        intro.Dock = DockStyle.Top;
        intro.Height = 104;
        root.Controls.Add(intro);

        var cards = new TableLayoutPanel { Dock = DockStyle.Top, Height = 132, ColumnCount = 3, RowCount = 1, Padding = new Padding(0, 16, 0, 8) };
        cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34F));
        cards.Controls.Add(MetricCard("Компьютеры в AD", "—", "Будет загружено из каталога"), 0, 0);
        cards.Controls.Add(MetricCard("Агенты онлайн", "—", "Ожидается регистрация агентов"), 1, 0);
        cards.Controls.Add(MetricCard("Активные сеансы", "—", "Текущие подключения"), 2, 0);
        root.Controls.Add(cards);

        var section = SectionPanel("Последние обнаруженные компьютеры",
            "Список будет заполнен после подключения к домену и получения данных от агентов.");
        section.Dock = DockStyle.Top;
        section.Height = 240;
        root.Controls.Add(section);
        SetPage("Обзор", "Состояние RemoteSupport и домена", root);
    }

    private void ShowDevices()
    {
        var panel = EmptyState("Инвентаризация компьютеров",
            "Здесь будет таблица устройств: имя ПК, OU, IP-адрес, пользователь, версия ОС, состояние агента и время последнего обнаружения.",
            "Синхронизация с Active Directory будет добавлена на следующем этапе. Данные не подменяются демонстрационными записями.");
        SetPage("Компьютеры", "Поиск и управление устройствами домена", panel);
    }

    private void ShowDirectory()
    {
        var browser = new DirectoryBrowserControl(_domainName, ConnectToHost);
        SetPage("Active Directory", "Дерево домена, подразделений и компьютеров · режим чтения", browser);
    }

    private void ShowSessions()
    {
        var panel = EmptyState("Активные сеансы",
            "Здесь будут отображаться текущие подключения, оператор, целевой компьютер, время начала и состояние согласия пользователя.",
            "Управление сессиями будет связано с существующим защищённым каналом Client ↔ Admin.");
        SetPage("Сеансы", "Контроль подключений и удалённой поддержки", panel);
    }

    private void ShowEvents()
    {
        var panel = EmptyState("Журнал событий",
            "Здесь появится аудит подключений, отказов, действий оператора и состояния агентов.",
            "Журнал должен быть доступен для проверки и не должен позволять скрывать факт удалённой сессии.");
        SetPage("Журнал событий", "Аудит и история действий", panel);
    }

    private void ShowSettings()
    {
        var panel = new Panel { BackColor = Bg, Padding = new Padding(0, 0, 0, 10), AutoScroll = true };
        var domainCard = new Panel { Dock = DockStyle.Top, Height = 240, BackColor = Surface, Padding = new Padding(22) };
        domainCard.Controls.Add(MakeLabel("Параметры домена", 13F, TextMain, true, 22, 20));
        domainCard.Controls.Add(MakeLabel("Домен Active Directory", 9F, TextMuted, false, 22, 68));
        domainCard.Controls.Add(MakeLabel(_domainName, 11F, TextMain, true, 22, 91));
        domainCard.Controls.Add(MakeLabel("Разрешённая группа администраторов", 9F, TextMuted, false, 22, 132));
        domainCard.Controls.Add(MakeLabel(_adminGroup, 11F, TextMain, true, 22, 155));
        domainCard.Controls.Add(MakeLabel("Проверка полномочий администратора должна быть включена до эксплуатации.", 9F, TextMuted, false, 22, 198));

        var updateCard = new Panel { Dock = DockStyle.Top, Height = 330, BackColor = Surface, Padding = new Padding(22) };
        updateCard.Controls.Add(MakeLabel("Обновление программы", 13F, TextMain, true, 22, 16));
        updateCard.Controls.Add(MakeLabel($"Установленная версия: {GitHubUpdater.CurrentVersion}", 9.5F, TextMuted, false, 22, 48));
        var autoCheck = new CheckBox { Text = "Автоматически проверять обновления при запуске", Checked = _updateSettings.AutomaticChecksEnabled, AutoSize = true, ForeColor = TextMain, BackColor = Surface, Location = new Point(22, 78) };
        updateCard.Controls.Add(autoCheck);
        updateCard.Controls.Add(MakeLabel("Интервал проверки", 9F, TextMuted, false, 22, 111));
        var interval = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150, Location = new Point(22, 134), BackColor = SurfaceAlt, ForeColor = TextMain };
        interval.Items.AddRange(new object[] { "Каждый день", "Раз в неделю" });
        interval.SelectedIndex = _updateSettings.CheckIntervalDays >= 7 ? 1 : 0;
        updateCard.Controls.Add(interval);

        var status = MakeLabel("Обновления проверяются через официальный GitHub Release.", 9F, TextMuted, false, 22, 174);
        status.MaximumSize = new Size(720, 0);
        updateCard.Controls.Add(status);
        var progressBar = new ProgressBar { Location = new Point(22, 202), Width = 420, Height = 14, Minimum = 0, Maximum = 100, Visible = false };
        updateCard.Controls.Add(progressBar);

        var checkButton = new Button { Text = "Проверить обновления", Width = 180, Height = 34, Location = new Point(22, 230), BackColor = Accent, ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand };
        checkButton.FlatAppearance.BorderSize = 0;
        updateCard.Controls.Add(checkButton);
        var cancelButton = new Button { Text = "Отменить загрузку", Width = 145, Height = 34, Location = new Point(212, 230), BackColor = SurfaceAlt, ForeColor = TextMain, FlatStyle = FlatStyle.Flat, Enabled = false, Cursor = Cursors.Hand };
        cancelButton.Click += (_, _) => _updateCancellation?.Cancel();
        updateCard.Controls.Add(cancelButton);
        checkButton.Click += async (_, _) =>
        {
            cancelButton.Enabled = true;
            await CheckUpdatesAsync(status, progressBar, checkButton, false);
            cancelButton.Enabled = false;
        };

        var saveButton = new Button { Text = "Сохранить настройки", Width = 170, Height = 34, Location = new Point(22, 275), BackColor = SurfaceAlt, ForeColor = TextMain, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand };
        saveButton.Click += (_, _) =>
        {
            _updateSettings.AutomaticChecksEnabled = autoCheck.Checked;
            _updateSettings.CheckIntervalDays = interval.SelectedIndex == 1 ? 7 : 1;
            _updateSettings.NextCheckUtc = DateTime.UtcNow.AddDays(_updateSettings.CheckIntervalDays);
            UpdateSettingsStore.Save(_updateSettings);
            status.Text = "Настройки обновлений сохранены.";
        };
        updateCard.Controls.Add(saveButton);

        var backupPath = GitHubUpdater.FindLatestRollbackBackup();
        var rollbackButton = new Button { Text = "Откатить последнюю версию", Width = 220, Height = 34, Location = new Point(210, 275), BackColor = SurfaceAlt, ForeColor = TextMain, FlatStyle = FlatStyle.Flat, Enabled = !string.IsNullOrWhiteSpace(backupPath), Cursor = Cursors.Hand };
        rollbackButton.Click += (_, _) =>
        {
            if (backupPath == null || !File.Exists(backupPath)) return;
            var answer = MessageBox.Show(this, "Восстановить резервную копию программы? Текущая версия будет закрыта, для замены файлов потребуется подтверждение UAC.", "Откат RemoteSupport", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (answer == DialogResult.Yes) GitHubUpdater.RestoreBackupAndExit(backupPath);
        };
        updateCard.Controls.Add(rollbackButton);

        panel.Controls.Add(updateCard);
        panel.Controls.Add(domainCard);
        SetPage("Настройки", "Параметры подключения, политики доступа и обновления", panel);
    }

    private async Task CheckUpdatesOnStartupAsync()
    {
        if (!_updateSettings.AutomaticChecksEnabled) return;
        var now = DateTime.UtcNow;
        if (_updateSettings.RemindAfterUtc is DateTime remind && remind > now) return;
        if (_updateSettings.NextCheckUtc is DateTime next && next > now) return;
        await Task.Delay(TimeSpan.FromSeconds(3));
        if (!IsDisposed && Visible)
            await CheckUpdatesAsync(null, null, null, true);
    }

    private async Task CheckUpdatesAsync(Label? status, ProgressBar? progressBar, Button? checkButton, bool automatic)
    {
        if (_updateCancellation != null) return;
        _updateCancellation = new CancellationTokenSource();
        if (checkButton != null) checkButton.Enabled = false;
        if (status != null) status.Text = "Проверяем последнюю версию на GitHub…";
        try
        {
            var updater = new GitHubUpdater();
            var result = await updater.CheckAsync(_updateCancellation.Token);
            _updateSettings.NextCheckUtc = DateTime.UtcNow.AddDays(Math.Max(1, _updateSettings.CheckIntervalDays));
            UpdateSettingsStore.Save(_updateSettings);
            if (!result.UpdateAvailable)
            {
                if (status != null) status.Text = $"Установлена последняя версия ({result.CurrentVersion}).";
                return;
            }

            var prompt = MessageBox.Show(this,
                $"Доступна версия {result.LatestVersion}. Сейчас установлена {result.CurrentVersion}.\n\nДа — установить сейчас.\nНет — напомнить завтра.\nОтмена — закрыть это уведомление.",
                "Доступно обновление RemoteSupport", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Information);
            if (prompt == DialogResult.No)
            {
                _updateSettings.RemindAfterUtc = DateTime.UtcNow.AddDays(1);
                _updateSettings.NextCheckUtc = _updateSettings.RemindAfterUtc;
                UpdateSettingsStore.Save(_updateSettings);
                if (status != null) status.Text = $"Установка версии {result.LatestVersion} отложена до завтра.";
                return;
            }
            if (prompt != DialogResult.Yes)
            {
                if (status != null) status.Text = $"Доступна версия {result.LatestVersion}.";
                return;
            }

            if (status != null) status.Text = "Загружаем установщик…";
            if (progressBar != null) { progressBar.Value = 0; progressBar.Visible = true; }
            var progress = new Progress<int>(value =>
            {
                if (progressBar != null) progressBar.Value = Math.Clamp(value, 0, 100);
                if (status != null) status.Text = $"Загрузка обновления: {value}%";
            });
            var installerPath = await updater.DownloadAndVerifyAsync(result, progress, _updateCancellation.Token);
            if (status != null) status.Text = "SHA-256 подтверждён. Создаём резервную копию…";
            var backup = GitHubUpdater.CreateRollbackBackup();
            _updateSettings.LastBackupPath = backup;
            _updateSettings.RemindAfterUtc = null;
            UpdateSettingsStore.Save(_updateSettings);
            if (status != null) status.Text = "Резервная копия создана. Запускаем установщик…";
            GitHubUpdater.StartInstallerAndExit(installerPath);
        }
        catch (NoPublishedReleaseException ex)
        {
            _updateSettings.NextCheckUtc = DateTime.UtcNow.AddDays(Math.Max(1, _updateSettings.CheckIntervalDays));
            UpdateSettingsStore.Save(_updateSettings);
            if (status != null) status.Text = ex.Message;
            if (!automatic)
                MessageBox.Show(this, ex.Message + "\n\nСоздайте первый тег версии (например, v1.0.1) и отправьте его в GitHub. После успешной сборки Release появится автоматически.", "Обновления пока не опубликованы", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (OperationCanceledException)
        {
            if (status != null) status.Text = "Загрузка обновления отменена.";
        }
        catch (Exception ex)
        {
            _updateSettings.NextCheckUtc = DateTime.UtcNow.AddDays(Math.Max(1, _updateSettings.CheckIntervalDays));
            UpdateSettingsStore.Save(_updateSettings);
            if (status != null) status.Text = "Не удалось выполнить проверку или установку обновления.";
            MessageBox.Show(this, ex.Message, "Обновление RemoteSupport", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _updateCancellation.Dispose();
            _updateCancellation = null;
            if (checkButton != null && !checkButton.IsDisposed) checkButton.Enabled = true;
            if (progressBar != null && !progressBar.IsDisposed) progressBar.Visible = false;
        }
    }

    private Control InfoBanner(string title, string subtitle, string detail)
    {
        var p = new Panel { BackColor = Surface, Padding = new Padding(20) };
        p.Controls.Add(MakeLabel(title, 13F, TextMain, true, 18, 14));
        p.Controls.Add(MakeLabel(subtitle, 9.5F, TextMuted, false, 18, 42));
        p.Controls.Add(MakeLabel(detail, 9F, TextMuted, false, 18, 66));
        return p;
    }

    private Control MetricCard(string title, string value, string detail)
    {
        var p = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Margin = new Padding(0, 0, 12, 0), Padding = new Padding(16) };
        p.Controls.Add(MakeLabel(title, 9F, TextMuted, false, 14, 12));
        p.Controls.Add(MakeLabel(value, 24F, TextMain, true, 14, 37));
        p.Controls.Add(MakeLabel(detail, 8.5F, TextMuted, false, 14, 83));
        return p;
    }

    private Control SectionPanel(string title, string message)
    {
        var p = new Panel { BackColor = Surface, Padding = new Padding(20) };
        p.Controls.Add(MakeLabel(title, 11F, TextMain, true, 18, 16));
        p.Controls.Add(MakeLabel(message, 9F, TextMuted, false, 18, 58));
        return p;
    }

    private Control EmptyState(string title, string description, string note)
    {
        var p = new Panel { BackColor = Bg, Padding = new Padding(0, 0, 0, 10) };
        var card = new Panel { Dock = DockStyle.Top, Height = 300, BackColor = Surface, Padding = new Padding(28) };
        var icon = new Label { Text = "◇", Font = new Font("Segoe UI Light", 34F), ForeColor = Accent, AutoSize = true, Location = new Point(28, 24) };
        card.Controls.Add(icon);
        card.Controls.Add(MakeLabel(title, 15F, TextMain, true, 30, 92));
        card.Controls.Add(MakeLabel(description, 10F, TextMuted, false, 30, 132));
        card.Controls.Add(MakeLabel(note, 9F, TextMuted, false, 30, 205));
        p.Controls.Add(card);
        return p;
    }

    private static Label MakeLabel(string text, float size, Color color, bool bold, int x, int y)
    {
        return new Label
        {
            Text = text, AutoSize = true, ForeColor = color,
            Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
            Location = new Point(x, y), MaximumSize = new Size(980, 0)
        };
    }

    private void OpenConnectForm() => ConnectToHost(null);

    private void ConnectToHost(string? host)
    {
        using var form = new ConnectForm(host);
        form.ShowDialog(this);
    }
}
