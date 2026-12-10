using System.Net.Security;
using System.Net.Sockets;

namespace RemoteSupport.Shared;

/// <summary>
/// Обёртка над сетевым потоком (обычно SslStream поверх TcpClient),
/// которая умеет читать и писать пакеты протокола потокобезопасно для записи.
/// Весь трафик между админом и клиентом идёт через TLS — это не "скрытый" канал,
/// а обычное шифрование соединения, как у любого RDP/VNC-инструмента.
/// </summary>
public sealed class PacketStream : IDisposable
{
    private readonly Stream _stream;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public PacketStream(Stream stream)
    {
        _stream = stream;
    }

    /// <summary>
    /// Оборачивает TCP-соединение в TLS. Для клиента — серверный SslStream с сертификатом машины
    /// (самоподписанным или выданным внутренним CA домена). Для админа — клиентский SslStream.
    /// </summary>
    public static async Task<PacketStream> WrapAsServerAsync(TcpClient tcp, X509CertificateProvider certProvider, CancellationToken ct)
    {
        var ssl = new SslStream(tcp.GetStream(), leaveInnerStreamOpen: false);
        await ssl.AuthenticateAsServerAsync(certProvider.GetOrCreateSelfSignedCertificate(), clientCertificateRequired: false,
            System.Security.Authentication.SslProtocols.Tls12 | System.Security.Authentication.SslProtocols.Tls13, checkCertificateRevocation: false);
        return new PacketStream(ssl);
    }

    public static async Task<PacketStream> WrapAsClientAsync(TcpClient tcp, string targetHost, CancellationToken ct)
    {
        var ssl = new SslStream(tcp.GetStream(), leaveInnerStreamOpen: false,
            // В реальном развёртывании внутри домена сертификат клиента должен проверяться
            // против внутреннего корпоративного CA, а не приниматься безусловно.
            (sender, cert, chain, errors) => true);
        await ssl.AuthenticateAsClientAsync(targetHost);
        return new PacketStream(ssl);
    }

    public async Task WriteAsync(Packet packet, CancellationToken ct = default)
    {
        await _writeLock.WaitAsync(ct);
        try
        {
            var header = new byte[5];
            header[0] = (byte)packet.Type;
            BitConverter.GetBytes(packet.Payload.Length).CopyTo(header, 1);
            await _stream.WriteAsync(header, ct);
            if (packet.Payload.Length > 0)
                await _stream.WriteAsync(packet.Payload, ct);
            await _stream.FlushAsync(ct);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task<Packet?> ReadAsync(CancellationToken ct = default)
    {
        var header = new byte[5];
        if (!await ReadExactAsync(header, ct))
            return null;

        var type = (MessageType)header[0];
        var length = BitConverter.ToInt32(header, 1);
        if (length < 0 || length > 64 * 1024 * 1024)
            throw new InvalidDataException($"Некорректная длина пакета: {length}");

        var payload = new byte[length];
        if (length > 0 && !await ReadExactAsync(payload, ct))
            return null;

        return new Packet(type, payload);
    }

    private async Task<bool> ReadExactAsync(byte[] buffer, CancellationToken ct)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int read = await _stream.ReadAsync(buffer.AsMemory(offset, buffer.Length - offset), ct);
            if (read == 0)
                return false; // соединение закрыто
            offset += read;
        }
        return true;
    }

    public void Dispose() => _stream.Dispose();
}
