using System.Data;
using System.DirectoryServices.Protocols;
using System.Drawing;
using System.Windows.Forms;

namespace RemoteSupport.Admin;

/// <summary>
/// Read-only domain tree and computer inventory view.
/// </summary>
public sealed class DirectoryBrowserControl : UserControl
{
    private static readonly Color Bg = Color.FromArgb(15, 18, 24);
    private static readonly Color Surface = Color.FromArgb(25, 30, 40);
    private static readonly Color SurfaceAlt = Color.FromArgb(31, 37, 49);
    private static readonly Color Border = Color.FromArgb(48, 57, 72);
    private static readonly Color MainText = Color.FromArgb(235, 239, 246);
    private static readonly Color Muted = Color.FromArgb(145, 157, 176);
    private static readonly Color Accent = Color.FromArgb(79, 140, 255);

    private readonly string _domain;
    private readonly TreeView _tree = new();
    private readonly DataGridView _grid = new();
    private readonly TextBox _search = new();
    private readonly Label _status = new();
    private readonly Button _refresh = new();
    private readonly DataTable _table = new();
    private readonly BindingSource _binding = new();
    private AdDirectorySnapshot? _snapshot;
    private bool _loading;
    private readonly Action<string>? _connectToComputer;

    public DirectoryBrowserControl(string domain, Action<string>? connectToComputer = null)
    {
        _domain = domain;
        _connectToComputer = connectToComputer;
        BackColor = Bg;
        Dock = DockStyle.Fill;
        BuildUi();
        _ = LoadDirectoryAsync();
    }

    private void BuildUi()
    {
        var toolbar = new Panel { Dock = DockStyle.Top, Height = 58, BackColor = Surface, Padding = new Padding(12, 10, 12, 8) };
        var title = new Label { Text = "Домен " + _domain, ForeColor = MainText, Font = new Font("Segoe UI Semibold", 11F, FontStyle.Bold), AutoSize = true, Location = new Point(14, 17) };
        _refresh.Text = "Обновить каталог";
        _refresh.Width = 142;
        _refresh.Height = 32;
        _refresh.FlatStyle = FlatStyle.Flat;
        _refresh.FlatAppearance.BorderColor = Border;
        _refresh.BackColor = SurfaceAlt;
        _refresh.ForeColor = MainText;
        _refresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _refresh.Location = new Point(Width - 160, 12);
        _refresh.Click += async (_, _) => await LoadDirectoryAsync();
        toolbar.Resize += (_, _) => _refresh.Left = toolbar.ClientSize.Width - _refresh.Width - 12;
        toolbar.Controls.Add(title);
        toolbar.Controls.Add(_refresh);

        // Не задаём SplitterDistance и минимальные размеры в инициализаторе:
        // на момент создания SplitContainer ещё имеет маленький размер по умолчанию,
        // поэтому WinForms может выбросить InvalidOperationException.
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            BackColor = Bg,
            SplitterWidth = 6
        };
        split.SizeChanged += (_, _) => ConfigureSplitter(split);
        split.HandleCreated += (_, _) => ConfigureSplitter(split);

        var left = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Padding = new Padding(10) };
        left.Controls.Add(new Label { Text = "СТРУКТУРА ДОМЕНА", Dock = DockStyle.Top, Height = 30, ForeColor = Muted, Font = new Font("Segoe UI", 8F, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft });
        _tree.Dock = DockStyle.Fill;
        _tree.BackColor = Surface;
        _tree.ForeColor = MainText;
        _tree.BorderStyle = BorderStyle.None;
        _tree.Font = new Font("Segoe UI", 9F);
        _tree.HideSelection = false;
        _tree.AfterSelect += (_, e) => ShowNodeComputers(e.Node);
        _tree.NodeMouseDoubleClick += (_, e) =>
        {
            if (e.Node.Tag is not AdComputer computer || _connectToComputer == null) return;
            var host = string.IsNullOrWhiteSpace(computer.DnsHostName) ? computer.Name : computer.DnsHostName;
            _connectToComputer(host);
        };
        left.Controls.Add(_tree);
        split.Panel1.Controls.Add(left);

        var right = new Panel { Dock = DockStyle.Fill, BackColor = Bg, Padding = new Padding(12, 0, 0, 0) };
        var searchPanel = new Panel { Dock = DockStyle.Top, Height = 54, BackColor = Surface, Padding = new Padding(12, 10, 12, 8) };
        _search.PlaceholderText = "Поиск по имени ПК, DNS или ОС…";
        _search.Dock = DockStyle.Fill;
        _search.BackColor = SurfaceAlt;
        _search.ForeColor = MainText;
        _search.BorderStyle = BorderStyle.FixedSingle;
        _search.TextChanged += (_, _) => ApplyFilter();
        searchPanel.Controls.Add(_search);

        _grid.Dock = DockStyle.Fill;
        _grid.BackgroundColor = Surface;
        _grid.BorderStyle = BorderStyle.None;
        _grid.GridColor = Border;
        _grid.EnableHeadersVisualStyles = false;
        _grid.ColumnHeadersDefaultCellStyle.BackColor = SurfaceAlt;
        _grid.ColumnHeadersDefaultCellStyle.ForeColor = MainText;
        _grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        _grid.DefaultCellStyle.BackColor = Surface;
        _grid.DefaultCellStyle.ForeColor = MainText;
        _grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(42, 67, 105);
        _grid.DefaultCellStyle.SelectionForeColor = Color.White;
        _grid.RowHeadersVisible = false;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _grid.ReadOnly = true;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.MultiSelect = false;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.DataSource = _binding;
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0 || _connectToComputer == null) return;
            var row = _grid.Rows[e.RowIndex];
            var host = Convert.ToString(row.Cells[nameof(AdComputer.DnsHostName)].Value);
            if (string.IsNullOrWhiteSpace(host))
                host = Convert.ToString(row.Cells[nameof(AdComputer.Name)].Value);
            if (!string.IsNullOrWhiteSpace(host))
                _connectToComputer(host.Trim());
        };

        _table.Columns.Add("Name", typeof(string));
        _table.Columns.Add("DnsHostName", typeof(string));
        _table.Columns.Add("OperatingSystem", typeof(string));
        _table.Columns.Add("OperatingSystemVersion", typeof(string));
        _table.Columns.Add("Enabled", typeof(string));
        _table.Columns.Add("LastLogon", typeof(string));
        _binding.DataSource = _table;

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 34, BackColor = Surface, Padding = new Padding(10, 7, 10, 4) };
        _status.Dock = DockStyle.Fill;
        _status.ForeColor = Muted;
        _status.Font = new Font("Segoe UI", 8.5F);
        bottom.Controls.Add(_status);

        right.Controls.Add(_grid);
        right.Controls.Add(searchPanel);
        right.Controls.Add(bottom);
        split.Panel2.Controls.Add(right);

        Controls.Add(split);
        Controls.Add(toolbar);
    }

    private static void ConfigureSplitter(SplitContainer split)
    {
        // Keep the control valid even while the parent form is being created
        // or temporarily resized below the preferred minimum width.
        if (split.ClientSize.Width < 646)
        {
            split.Panel1MinSize = 25;
            split.Panel2MinSize = 25;
            split.SplitterDistance = Math.Max(25, (split.ClientSize.Width - split.SplitterWidth) / 2);
            return;
        }

        split.Panel1MinSize = 220;
        split.Panel2MinSize = 420;
        var maximumDistance = split.ClientSize.Width - split.SplitterWidth - split.Panel2MinSize;
        var desiredDistance = Math.Clamp(split.ClientSize.Width / 3, split.Panel1MinSize, maximumDistance);
        split.SplitterDistance = desiredDistance;
    }

    private async Task LoadDirectoryAsync()
    {
        if (_loading) return;
        _loading = true;
        _refresh.Enabled = false;
        _status.Text = "Подключение к Active Directory…";
        try
        {
            var reader = new ActiveDirectoryReader(_domain);
            var snapshot = await Task.Run(() => reader.ReadSnapshot());
            _snapshot = snapshot;
            BuildTree(snapshot);
            _status.Text = $"Загружено компьютеров: {snapshot.Computers.Count:N0} · OU: {snapshot.OrganizationalUnits.Count:N0} · LDAP read-only";
        }
        catch (LdapException ex)
        {
            _status.Text = "Ошибка LDAP-подключения";
            MessageBox.Show(this,
                $"Не удалось прочитать Active Directory домена {_domain}.\n\n{ex.Message}\n\nПроверьте, что компьютер подключён к доменной сети и текущая учётная запись имеет право чтения каталога.",
                "Active Directory", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (Exception ex)
        {
            _status.Text = "Не удалось загрузить каталог";
            MessageBox.Show(this, ex.Message, "Active Directory", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _loading = false;
            _refresh.Enabled = true;
        }
    }

    private void BuildTree(AdDirectorySnapshot snapshot)
    {
        _tree.BeginUpdate();
        _tree.Nodes.Clear();
        var root = new TreeNode(snapshot.DomainDnsName) { Tag = snapshot.BaseDistinguishedName };
        _tree.Nodes.Add(root);

        foreach (var ouDn in snapshot.OrganizationalUnits)
            EnsurePath(root, snapshot.BaseDistinguishedName, ouDn);

        foreach (var computer in snapshot.Computers)
        {
            var parent = EnsurePath(root, snapshot.BaseDistinguishedName, computer.ParentDistinguishedName);
            var node = new TreeNode(computer.Name) { Tag = computer };
            parent.Nodes.Add(node);
        }

        root.Expand();
        _tree.SelectedNode = root;
        _tree.EndUpdate();
        ShowNodeComputers(root);
    }

    private static TreeNode EnsurePath(TreeNode root, string baseDn, string targetDn)
    {
        if (string.IsNullOrWhiteSpace(targetDn) || targetDn.Equals(baseDn, StringComparison.OrdinalIgnoreCase))
            return root;

        var rdns = ActiveDirectoryReader.SplitDistinguishedName(targetDn);
        var baseRdns = ActiveDirectoryReader.SplitDistinguishedName(baseDn);
        if (rdns.Count < baseRdns.Count)
            return root;

        var relativeCount = rdns.Count - baseRdns.Count;
        var current = root;
        var accumulated = new List<string>();

        for (var i = relativeCount - 1; i >= 0; i--)
        {
            accumulated.Insert(0, rdns[i]);
            var dn = string.Join(",", accumulated.Concat(baseRdns));
            var existing = current.Nodes.Cast<TreeNode>()
                .FirstOrDefault(n => n.Tag is string s && s.Equals(dn, StringComparison.OrdinalIgnoreCase));
            if (existing == null)
            {
                var node = new TreeNode(FormatRdn(rdns[i])) { Tag = dn };
                current.Nodes.Add(node);
                current = node;
            }
            else current = existing;
        }
        return current;
    }

    private static string FormatRdn(string rdn)
    {
        var index = rdn.IndexOf('=');
        if (index < 0 || index == rdn.Length - 1) return rdn;
        return rdn[(index + 1)..].Replace("\\,", ",").Replace("\\=", "=");
    }

    private void ShowNodeComputers(TreeNode node)
    {
        if (_snapshot == null) return;
        IEnumerable<AdComputer> computers;

        if (node.Tag is AdComputer computer)
            computers = new[] { computer };
        else if (node.Tag is string dn)
            computers = _snapshot.Computers.Where(x =>
                x.ParentDistinguishedName.Equals(dn, StringComparison.OrdinalIgnoreCase));
        else
            computers = Array.Empty<AdComputer>();

        _table.Rows.Clear();
        foreach (var item in computers.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
        {
            _table.Rows.Add(item.Name, item.DnsHostName, item.OperatingSystem,
                item.OperatingSystemVersion, item.Enabled ? "Включена" : "Отключена",
                item.LastLogonUtc?.ToLocalTime().ToString("dd.MM.yyyy HH:mm") ?? "Нет данных");
        }
        ApplyFilter();
        _status.Text = $"Выбрано: {node.Text} · компьютеров: {_table.Rows.Count:N0} · двойной щелчок по ПК — подключиться";
    }

    private void ApplyFilter()
    {
        var value = _search.Text.Trim().Replace("'", "''");
        _binding.Filter = string.IsNullOrEmpty(value)
            ? null
            : $"Name LIKE '%{value}%' OR DnsHostName LIKE '%{value}%' OR OperatingSystem LIKE '%{value}%'";
    }
}
