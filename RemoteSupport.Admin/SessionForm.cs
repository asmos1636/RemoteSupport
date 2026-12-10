using RemoteSupport.Shared;

namespace RemoteSupport.Admin;

public sealed class SessionForm : Form
{
    private readonly PacketStream _stream;
    private readonly PictureBox _screenBox;
    private readonly TextBox _chatLog;
    private readonly TextBox _chatInput;
    private readonly CancellationTokenSource _cts = new();
    private Size _remoteScreenSize = new(1920, 1080); // уточняется первым полученным кадром
    private readonly SplitContainer _split;
    private bool _receiveStarted;
    private bool _remoteInputActive;

    public SessionForm(PacketStream stream, string hostLabel)
    {
        _stream = stream;

        Text = $"Сессия — {hostLabel}";
        MinimumSize = new Size(900, 600);
        WindowState = FormWindowState.Maximized;
        FormClosing += (_, _) => { _cts.Cancel(); _stream.Dispose(); };

        _screenBox = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Black };
        _screenBox.MouseMove += ScreenBox_MouseMove;
        _screenBox.MouseDown += ScreenBox_MouseDown;
        _screenBox.MouseUp += ScreenBox_MouseUp;
        _screenBox.MouseWheel += ScreenBox_MouseWheel;
        KeyPreview = true;
        KeyDown += (sender, e) => { if (_remoteInputActive) { SendKey((ushort)e.KeyCode, true); e.Handled = true; } };
        KeyUp += (sender, e) => { if (_remoteInputActive) { SendKey((ushort)e.KeyCode, false); e.Handled = true; } };

        var sidePanel = BuildSidePanel();

        // Set the splitter only after WinForms has assigned the real window size.
        _split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterWidth = 6 };
        _split.SizeChanged += (_, _) => ConfigureSplitter();
        _split.HandleCreated += (_, _) => ConfigureSplitter();
        _split.Panel1.Controls.Add(_screenBox);
        _split.Panel2.Controls.Add(sidePanel);
        Controls.Add(_split);
        Shown += (_, _) =>
        {
            if (_receiveStarted) return;
            _receiveStarted = true;
            _ = ReceiveLoopAsync(_cts.Token);
        };

        _chatLog = (TextBox)sidePanel.Controls.Find("chatLog", true)[0];
        _chatInput = (TextBox)sidePanel.Controls.Find("chatInput", true)[0];

    }

    private void ConfigureSplitter()
    {
        if (_split.ClientSize.Width < 600)
        {
            _split.Panel1MinSize = 25;
            _split.Panel2MinSize = 25;
            _split.SplitterDistance = Math.Max(25, (_split.ClientSize.Width - _split.SplitterWidth) / 2);
            return;
        }
        _split.Panel1MinSize = 320;
        _split.Panel2MinSize = 260;
        var maximum = _split.ClientSize.Width - _split.SplitterWidth - _split.Panel2MinSize;
        _split.SplitterDistance = Math.Clamp((int)(_split.ClientSize.Width * 0.76), _split.Panel1MinSize, maximum);
    }

    private Control BuildSidePanel()
    {
        var panel = new Panel { Dock = DockStyle.Fill };

        var commandsGroup = new GroupBox { Text = "Системные команды", Dock = DockStyle.Top, Height = 160 };
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        flow.Controls.Add(MakeSystemButton("Заблокировать рабочий стол", SystemCommandType.LockWorkstation));
        flow.Controls.Add(MakeSystemButton("Перезагрузить", SystemCommandType.Reboot, confirm: true));
        flow.Controls.Add(MakeSystemButton("Выключить", SystemCommandType.Shutdown, confirm: true));
        flow.Controls.Add(MakeSystemButton("Завершить сеанс пользователя", SystemCommandType.LogOff, confirm: true));
        commandsGroup.Controls.Add(flow);

        var chatGroup = new GroupBox { Text = "Чат с пользователем", Dock = DockStyle.Fill };
        var chatLog = new TextBox { Name = "chatLog", Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical };
        var chatInput = new TextBox { Name = "chatInput", Dock = DockStyle.Bottom };
        chatInput.MouseDown += (sender, e) => _remoteInputActive = false;
        chatInput.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && chatInput.Text.Length > 0)
            {
                e.SuppressKeyPress = true;
                var text = chatInput.Text;
                chatInput.Clear();
                chatLog.AppendText($"Вы: {text}{Environment.NewLine}");
                await _stream.WriteAsync(new Packet(MessageType.ChatMessage, System.Text.Encoding.UTF8.GetBytes(text)));
            }
        };
        chatGroup.Controls.Add(chatLog);
        chatGroup.Controls.Add(chatInput);

        panel.Controls.Add(chatGroup);
        panel.Controls.Add(commandsGroup);
        return panel;
    }

    private Button MakeSystemButton(string label, SystemCommandType command, bool confirm = false)
    {
        var btn = new Button { Text = label, Width = 260, Height = 32 };
        btn.Click += async (sender, e) =>
        {
            _remoteInputActive = false;
            if (confirm && MessageBox.Show($"Подтвердите: {label}?", "Подтверждение",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            await _stream.WriteAsync(new Packet(MessageType.SystemCommand, new[] { (byte)command }));
        };
        return btn;
    }

    private async void ScreenBox_MouseMove(object? sender, MouseEventArgs e)
    {
        var (nx, ny) = ToNormalized(e.Location);
        await SafeWriteAsync(new Packet(MessageType.MouseMove, Concat(BitConverter.GetBytes(nx), BitConverter.GetBytes(ny))));
    }

    private async void ScreenBox_MouseDown(object? sender, MouseEventArgs e)
    {
        _remoteInputActive = true;
        Focus();
        var action = e.Button switch
        {
            MouseButtons.Left => MouseButtonAction.LeftDown,
            MouseButtons.Right => MouseButtonAction.RightDown,
            MouseButtons.Middle => MouseButtonAction.MiddleDown,
            _ => (MouseButtonAction?)null
        };
        if (action is null) return;
        await SafeWriteAsync(new Packet(MessageType.MouseButton, new[] { (byte)action }));
    }

    private async void ScreenBox_MouseUp(object? sender, MouseEventArgs e)
    {
        var action = e.Button switch
        {
            MouseButtons.Left => MouseButtonAction.LeftUp,
            MouseButtons.Right => MouseButtonAction.RightUp,
            MouseButtons.Middle => MouseButtonAction.MiddleUp,
            _ => (MouseButtonAction?)null
        };
        if (action is null) return;
        await SafeWriteAsync(new Packet(MessageType.MouseButton, new[] { (byte)action }));
    }

    private async void ScreenBox_MouseWheel(object? sender, MouseEventArgs e)
    {
        await SafeWriteAsync(new Packet(MessageType.MouseWheel, BitConverter.GetBytes(e.Delta)));
    }

    private async void SendKey(ushort vk, bool down)
    {
        var payload = new byte[3];
        BitConverter.GetBytes(vk).CopyTo(payload, 0);
        payload[2] = (byte)(down ? 1 : 0);
        await SafeWriteAsync(new Packet(MessageType.KeyEvent, payload));
    }

    private (int nx, int ny) ToNormalized(Point location)
    {
        if (_screenBox.ClientSize.Width <= 0 || _screenBox.ClientSize.Height <= 0 ||
            _remoteScreenSize.Width <= 0 || _remoteScreenSize.Height <= 0)
            return (0, 0);

        // Account for the black bars created by PictureBox.Zoom.
        double scale = Math.Min(
            (double)_screenBox.ClientSize.Width / _remoteScreenSize.Width,
            (double)_screenBox.ClientSize.Height / _remoteScreenSize.Height);
        double displayedWidth = _remoteScreenSize.Width * scale;
        double displayedHeight = _remoteScreenSize.Height * scale;
        double offsetX = (_screenBox.ClientSize.Width - displayedWidth) / 2.0;
        double offsetY = (_screenBox.ClientSize.Height - displayedHeight) / 2.0;
        double rx = Math.Clamp((location.X - offsetX) / displayedWidth, 0, 1);
        double ry = Math.Clamp((location.Y - offsetY) / displayedHeight, 0, 1);
        return ((int)Math.Round(rx * 65535), (int)Math.Round(ry * 65535));
    }

    private static byte[] Concat(byte[] a, byte[] b)
    {
        var result = new byte[a.Length + b.Length];
        a.CopyTo(result, 0);
        b.CopyTo(result, a.Length);
        return result;
    }

    private async Task SafeWriteAsync(Packet packet)
    {
        try { await _stream.WriteAsync(packet, _cts.Token); }
        catch { /* сессия уже закрывается */ }
    }

    private async Task ReceiveLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var packet = await _stream.ReadAsync(ct);
                if (packet is null) break;

                switch (packet.Type)
                {
                    case MessageType.ScreenFrame:
                        UpdateScreen(packet.Payload);
                        break;
                    case MessageType.ChatMessage:
                        var text = System.Text.Encoding.UTF8.GetString(packet.Payload);
                        AppendChat($"Пользователь: {text}");
                        break;
                }
            }
        }
        catch { /* соединение закрыто */ }
        finally
        {
            if (!IsDisposed)
                Invoke(() => { Text += " [отключено]"; });
        }
    }

    private void UpdateScreen(byte[] jpegBytes)
    {
        if (IsDisposed) return;
        // Decode and detach the frame from its source stream before handing it to
        // the UI thread. Keeping Image.FromStream's stream alive caused unstable
        // frame replacement and unnecessary resource retention during long sessions.
        Bitmap frame;
        using (var ms = new MemoryStream(jpegBytes, writable: false))
        using (var decoded = Image.FromStream(ms, useEmbeddedColorManagement: false, validateImageData: true))
        {
            frame = new Bitmap(decoded);
        }
        _remoteScreenSize = frame.Size;

        if (!IsHandleCreated || IsDisposed)
        {
            frame.Dispose();
            return;
        }

        try
        {
            BeginInvoke(() =>
            {
                if (IsDisposed || _screenBox.IsDisposed)
                {
                    frame.Dispose();
                    return;
                }
                var old = _screenBox.Image;
                _screenBox.Image = frame;
                old?.Dispose();
            });
        }
        catch (InvalidOperationException)
        {
            frame.Dispose();
        }
    }

    private void AppendChat(string line)
    {
        if (IsDisposed) return;
        Invoke(() => _chatLog.AppendText(line + Environment.NewLine));
    }
}
