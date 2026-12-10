using System.Text;
using System.Text.Json;

namespace RemoteSupport.Shared;

public sealed class AuthRequestDto
{
    public string AdminLogin { get; set; } = "";       // DOMAIN\user, проверяется клиентом через LDAP/группу безопасности
    public string MachineDisplayName { get; set; } = ""; // имя админ-машины, показывается в уведомлении пользователю
    public bool RequestInteractiveControl { get; set; } = true;

    public byte[] ToBytes() => JsonSerializer.SerializeToUtf8Bytes(this);
    public static AuthRequestDto FromBytes(byte[] b) => JsonSerializer.Deserialize<AuthRequestDto>(b)!;
}

public sealed class AuthResultDto
{
    public bool Accepted { get; set; }
    public string Reason { get; set; } = "";

    public byte[] ToBytes() => JsonSerializer.SerializeToUtf8Bytes(this);
    public static AuthResultDto FromBytes(byte[] b) => JsonSerializer.Deserialize<AuthResultDto>(b)!;
}

/// <summary>
/// Запись в локальном журнале клиента: кто и когда подключался.
/// Журнал хранится в открытом виде на диске пользователя — это умышленно,
/// чтобы сотрудник в любой момент мог посмотреть историю подключений к своей машине.
/// </summary>
public sealed class SessionLogEntry
{
    public DateTime StartedUtc { get; set; }
    public DateTime? EndedUtc { get; set; }
    public string AdminLogin { get; set; } = "";
    public string AdminMachine { get; set; } = "";
    public string RemoteAddress { get; set; } = "";

    public string ToLine() =>
        $"{StartedUtc:yyyy-MM-dd HH:mm:ss} UTC | конец: {(EndedUtc.HasValue ? EndedUtc.Value.ToString("yyyy-MM-dd HH:mm:ss") : "—")} | admin={AdminLogin} | admin_pc={AdminMachine} | from={RemoteAddress}";
}

public static class SessionLogger
{
    public static string LogFilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "RemoteSupport", "connections.log");

    public static void Append(SessionLogEntry entry)
    {
        var path = LogFilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.AppendAllText(path, entry.ToLine() + Environment.NewLine, Encoding.UTF8);
    }
}
