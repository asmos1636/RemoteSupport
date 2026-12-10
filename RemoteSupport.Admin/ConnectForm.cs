using System.Net.Sockets;
using RemoteSupport.Shared;

namespace RemoteSupport.Admin;

public sealed class ConnectForm : Form
{
    private readonly TextBox _hostBox = new() { Width = 220 };
    private readonly NumericUpDown _portBox = new() { Minimum = 1, Maximum = 65535, Value = 5900, Width = 80 };
    private readonly TextBox _loginBox = new() { Width = 220, Text = Environment.UserDomainName + "\\" + Environment.UserName };
    private readonly Button _connectButton = new() { Text = "Подключиться", Width = 120, Height = 32 };
    private readonly Label _statusLabel = new() { AutoSize = true, ForeColor = Color.DarkRed };

    public ConnectForm(string? initialHost = null)
    {
        _hostBox.Text = initialHost ?? string.Empty;
        Text = "Remote Support — Admin Console";
        ClientSize = new Size(360, 230);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        var layout = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, RowCount = 4, Padding = new Padding(16), AutoSize = true };
        layout.Controls.Add(new Label { Text = "Компьютер / IP:", AutoSize = true }, 0, 0);
        layout.Controls.Add(_hostBox, 1, 0);
        layout.Controls.Add(new Label { Text = "Порт:", AutoSize = true }, 0, 1);
        layout.Controls.Add(_portBox, 1, 1);
        layout.Controls.Add(new Label { Text = "Ваш логин (DOMAIN\\user):", AutoSize = true }, 0, 2);
        layout.Controls.Add(_loginBox, 1, 2);

        Controls.Add(layout);
        Controls.Add(new Panel { Dock = DockStyle.Top, Height = 8 });

        var buttonPanel = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(16, 0, 0, 0) };
        buttonPanel.Controls.Add(_connectButton);
        Controls.Add(buttonPanel);

        _statusLabel.Location = new Point(16, 190);
        Controls.Add(_statusLabel);

        _connectButton.Click += async (_, _) => await ConnectAsync();
    }

    private async Task ConnectAsync()
    {
        PacketStream? pendingStream = null;
        _connectButton.Enabled = false;
        _statusLabel.Text = "Подключение...";
        try
        {
            var tcp = new TcpClient();
            await tcp.ConnectAsync(_hostBox.Text.Trim(), (int)_portBox.Value);

            pendingStream = await PacketStream.WrapAsClientAsync(tcp, _hostBox.Text.Trim(), CancellationToken.None);

            var authRequest = new AuthRequestDto
            {
                AdminLogin = _loginBox.Text.Trim(),
                MachineDisplayName = Environment.MachineName,
            };
            await pendingStream.WriteAsync(new Packet(MessageType.AuthRequest, authRequest.ToBytes()));

            var resultPacket = await pendingStream.ReadAsync();
            if (resultPacket is null || resultPacket.Type != MessageType.AuthResult)
            {
                _statusLabel.Text = "Нет ответа от клиента.";
                pendingStream.Dispose();
                pendingStream = null;
                return;
            }

            var result = AuthResultDto.FromBytes(resultPacket.Payload);
            if (!result.Accepted)
            {
                _statusLabel.Text = $"Отклонено: {result.Reason}";
                pendingStream.Dispose();
                pendingStream = null;
                return;
            }

            var sessionForm = new SessionForm(pendingStream, _hostBox.Text.Trim());
            pendingStream = null;
            sessionForm.FormClosed += (_, _) => Show();
            Hide();
            sessionForm.Show();
        }
        catch (Exception ex)
        {
            pendingStream?.Dispose();
            _statusLabel.Text = $"Ошибка: {ex.Message}";
        }
        finally
        {
            _connectButton.Enabled = true;
        }
    }
}
