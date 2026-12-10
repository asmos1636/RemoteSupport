using System.Net;
using System.Net.Sockets;
using RemoteSupport.Shared;

namespace RemoteSupport.Client;

public sealed class SessionInfoEventArgs : EventArgs
{
    public string AdminLogin { get; init; } = "";
    public string AdminMachine { get; init; } = "";
    public string RemoteAddress { get; init; } = "";
}

public sealed class ConsentRequestEventArgs : EventArgs
{
    public string AdminLogin { get; init; } = "";
    public string AdminMachine { get; init; } = "";
    public string RemoteAddress { get; init; } = "";
    public bool Accepted { get; set; }
}

/// <summary>
/// Слушает входящие подключения от админ-консоли, проводит аутентификацию,
/// (опционально) запрашивает согласие пользователя, затем ведёт сессию:
/// стримит экран, применяет входящие события ввода, обслуживает чат/файлы/команды.
/// </summary>
public sealed class ClientListener
{
    private readonly AppConfig _config;
    private readonly Control _uiDispatcher;
    private readonly X509CertificateProvider _certProvider;
    private TcpListener? _tcpListener;
    private CancellationTokenSource? _cts;
    private PacketStream? _activeSessionStream;

    public event EventHandler<SessionInfoEventArgs>? SessionStarted;
    public event EventHandler<SessionInfoEventArgs>? SessionEnded;
    public event EventHandler<ConsentRequestEventArgs>? ConsentRequested;

    public ClientListener(AppConfig config, Control uiDispatcher)
    {
        _config = config;
        _uiDispatcher = uiDispatcher;
        _certProvider = new X509CertificateProvider(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "RemoteSupport", "client.pfx"));
    }

    public void Start()
    {
        _cts = new CancellationTokenSource();
        _tcpListener = new TcpListener(IPAddress.Any, _config.ListenPort);
        _tcpListener.Start();
        _ = AcceptLoopAsync(_cts.Token);
    }

    public void Stop()
    {
        _cts?.Cancel();
        _tcpListener?.Stop();
        _activeSessionStream?.Dispose();
    }

    public void ForceDisconnectActiveSession()
    {
        _activeSessionStream?.Dispose();
        _activeSessionStream = null;
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient tcp;
            try
            {
                tcp = await _tcpListener!.AcceptTcpClientAsync(ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            // Разрешаем только одну активную сессию одновременно — второй админ
            // получает отказ (как и в RMS), чтобы не было конфликта управления вводом.
            if (_activeSessionStream != null)
            {
                tcp.Close();
                continue;
            }

            _ = HandleConnectionAsync(tcp, ct);
        }
    }

    private async Task HandleConnectionAsync(TcpClient tcp, CancellationToken ct)
    {
        var remoteAddress = tcp.Client.RemoteEndPoint?.ToString() ?? "unknown";
        PacketStream? stream = null;
        string adminLogin = "";

        try
        {
            stream = await PacketStream.WrapAsServerAsync(tcp, _certProvider, ct);

            var authPacket = await stream.ReadAsync(ct);
            if (authPacket is null || authPacket.Type != MessageType.AuthRequest)
            {
                tcp.Close();
                return;
            }

            var auth = AuthRequestDto.FromBytes(authPacket.Payload);
            adminLogin = auth.AdminLogin;

            var authorizationFailure = DomainAuthorizer.GetAuthorizationFailureReason(auth.AdminLogin, _config.AllowedAdminGroup);
            if (authorizationFailure is not null)
            {
                WriteDiagnostic("Authorization rejected for '" + auth.AdminLogin + "' from " + remoteAddress + ": " + authorizationFailure);
                await stream.WriteAsync(new Packet(MessageType.AuthResult,
                    new AuthResultDto { Accepted = false, Reason = authorizationFailure }.ToBytes()), ct);
                tcp.Close();
                return;
            }

            if (_config.RequireUserConsent)
            {
                var consentArgs = new ConsentRequestEventArgs
                {
                    AdminLogin = auth.AdminLogin,
                    AdminMachine = auth.MachineDisplayName,
                    RemoteAddress = remoteAddress,
                };

                // Показ диалога должен происходить в UI-потоке приложения.
                bool accepted = ShowConsentOnUiThread(consentArgs);
                if (!accepted)
                {
                    await stream.WriteAsync(new Packet(MessageType.AuthResult,
                        new AuthResultDto { Accepted = false, Reason = "Пользователь отклонил подключение" }.ToBytes()), ct);
                    tcp.Close();
                    return;
                }
            }

            await stream.WriteAsync(new Packet(MessageType.AuthResult,
                new AuthResultDto { Accepted = true }.ToBytes()), ct);

            _activeSessionStream = stream;

            var logEntry = new SessionLogEntry
            {
                StartedUtc = DateTime.UtcNow,
                AdminLogin = auth.AdminLogin,
                AdminMachine = auth.MachineDisplayName,
                RemoteAddress = remoteAddress,
            };
            SessionLogger.Append(logEntry);

            SessionStarted?.Invoke(this, new SessionInfoEventArgs { AdminLogin = auth.AdminLogin, AdminMachine = auth.MachineDisplayName, RemoteAddress = remoteAddress });

            await RunSessionLoopAsync(stream, ct);

            logEntry.EndedUtc = DateTime.UtcNow;
            SessionLogger.Append(logEntry); // пишем и финальную запись с временем окончания
        }
        catch (Exception ex)
        {
            // Keep the tray UI responsive, but retain the reason for failed handshakes/sessions.
            WriteDiagnostic("Connection from " + remoteAddress + " failed at " + DateTime.Now.ToString("O") + ": " + ex);
        }
        finally
        {
            _activeSessionStream = null;
            stream?.Dispose();
            tcp.Close();
            SessionEnded?.Invoke(this, new SessionInfoEventArgs { AdminLogin = adminLogin, RemoteAddress = remoteAddress });
        }
    }

    private bool ShowConsentOnUiThread(ConsentRequestEventArgs args)
    {
        if (_uiDispatcher.IsDisposed || !_uiDispatcher.IsHandleCreated)
            return false;

        bool ShowDialogOnUiThread()
        {
            using var form = new ConsentForm(args.AdminLogin, args.AdminMachine, args.RemoteAddress);
            return form.ShowDialog() == DialogResult.OK;
        }

        // Socket continuations run on a thread-pool thread; WinForms dialogs must
        // be created and shown on the application's STA thread.
        return _uiDispatcher.InvokeRequired
            ? (bool)_uiDispatcher.Invoke(new Func<bool>(ShowDialogOnUiThread))
            : ShowDialogOnUiThread();
    }

    private static void WriteDiagnostic(string message)
    {
        try
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "RemoteSupport");
            Directory.CreateDirectory(directory);
            File.AppendAllText(Path.Combine(directory, "client-errors.log"), message + Environment.NewLine);
        }
        catch
        {
            // Diagnostics must never interrupt connection cleanup.
        }
    }

    private async Task RunSessionLoopAsync(PacketStream stream, CancellationToken ct)
    {
        var capture = new ScreenCaptureService();
        var bounds = ScreenCaptureService.GetVirtualScreenBounds();

        using var sessionCts = CancellationTokenSource.CreateLinkedTokenSource(ct);

        // Поток/задача, непрерывно отправляющая кадры экрана (~10 fps — компромисс
        // CPU/сеть для MVP; в реальном продукте — адаптивный битрейт).
        var screenTask = Task.Run(async () =>
        {
            while (!sessionCts.IsCancellationRequested)
            {
                try
                {
                    var jpeg = capture.CaptureJpeg();
                    await stream.WriteAsync(new Packet(MessageType.ScreenFrame, jpeg), sessionCts.Token);
                }
                catch
                {
                    sessionCts.Cancel();
                    return;
                }
                await Task.Delay(100, sessionCts.Token).ContinueWith(_ => { });
            }
        }, sessionCts.Token);

        // Основной цикл чтения входящих команд от админа (ввод, чат, системные команды...).
        try
        {
            while (!sessionCts.IsCancellationRequested)
            {
                var packet = await stream.ReadAsync(sessionCts.Token);
                if (packet is null) break;

                HandleIncomingPacket(packet, bounds);
            }
        }
        finally
        {
            sessionCts.Cancel();
            try { await screenTask; } catch { /* ожидаемо при отмене */ }
        }
    }

    private void HandleIncomingPacket(Packet packet, Rectangle bounds)
    {
        switch (packet.Type)
        {
            case MessageType.MouseMove:
            {
                // payload: 2 x int32 — нормализованные координаты 0..65535
                int nx = BitConverter.ToInt32(packet.Payload, 0);
                int ny = BitConverter.ToInt32(packet.Payload, 4);
                InputInjector.MoveMouseAbsolute(nx, ny);
                break;
            }
            case MessageType.MouseButton:
            {
                var action = (MouseButtonAction)packet.Payload[0];
                InputInjector.MouseButton(action);
                break;
            }
            case MessageType.MouseWheel:
            {
                int delta = BitConverter.ToInt32(packet.Payload, 0);
                InputInjector.MouseWheel(delta);
                break;
            }
            case MessageType.KeyEvent:
            {
                ushort vk = BitConverter.ToUInt16(packet.Payload, 0);
                bool down = packet.Payload[2] == 1;
                InputInjector.KeyPress(vk, down);
                break;
            }
            case MessageType.SystemCommand:
            {
                SystemCommandHandler.Execute((SystemCommandType)packet.Payload[0]);
                break;
            }
            case MessageType.Heartbeat:
                break;
            // ChatMessage / FileChunk / ProcessListRequest обрабатываются аналогично
            // в выделенных обработчиках (см. ChatHandler / FileTransferHandler / ProcessManager).
        }
    }
}
