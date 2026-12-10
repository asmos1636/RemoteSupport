namespace RemoteSupport.Shared;

/// <summary>
/// Все типы сообщений протокола между админ-консолью и клиентом.
/// </summary>
public enum MessageType : byte
{
    // --- Handshake / сессия ---
    AuthRequest = 1,      // Admin -> Client: логин/домен админа + запрос подключения
    AuthResult = 2,       // Client -> Admin: принято/отклонено
    SessionConsent = 3,   // Client -> Admin: пользователь подтвердил/отклонил сессию (если включено ручное подтверждение)
    Disconnect = 4,

    // --- Экран ---
    ScreenFrame = 10,     // Client -> Admin: JPEG-кадр экрана
    RequestKeyFrame = 11, // Admin -> Client: запросить полный (не дельта) кадр

    // --- Управление вводом ---
    MouseMove = 20,
    MouseButton = 21,
    MouseWheel = 22,
    KeyEvent = 23,

    // --- Буфер обмена ---
    ClipboardSync = 30,

    // --- Чат ---
    ChatMessage = 40,

    // --- Файлы ---
    FileListRequest = 50,
    FileListResult = 51,
    FileChunk = 52,
    FileTransferComplete = 53,

    // --- Системные команды ---
    SystemCommand = 60,   // reboot / shutdown / lock / logoff
    ProcessListRequest = 61,
    ProcessListResult = 62,
    ProcessKillRequest = 63,

    // --- Служебное ---
    Heartbeat = 90,
}

public enum SystemCommandType : byte
{
    Reboot = 1,
    Shutdown = 2,
    LockWorkstation = 3,
    LogOff = 4,
}

public enum MouseButtonAction : byte
{
    LeftDown = 1,
    LeftUp = 2,
    RightDown = 3,
    RightUp = 4,
    MiddleDown = 5,
    MiddleUp = 6,
}

/// <summary>
/// Один пакет протокола: 1 байт тип + 4 байта длина payload + payload.
/// Сериализация содержимого payload — простая (BinaryWriter), без внешних зависимостей.
/// </summary>
public sealed class Packet
{
    public MessageType Type { get; init; }
    public byte[] Payload { get; init; } = Array.Empty<byte>();

    public Packet(MessageType type, byte[] payload)
    {
        Type = type;
        Payload = payload;
    }
}
