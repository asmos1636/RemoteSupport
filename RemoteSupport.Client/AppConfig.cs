using System.Text.Json;

namespace RemoteSupport.Client;

/// <summary>
/// Настройки клиента. На практике разворачиваются через GPO (например, как
/// JSON-файл, раскладываемый групповой политикой в ProgramData, плюс
/// сертификат, см. X509CertificateProvider).
/// </summary>
public sealed class AppConfig
{
    public int ListenPort { get; set; } = 5900;

    /// <summary>
    /// AD-группа безопасности, членам которой разрешено подключаться без
    /// отдельного одобрения ИТ (например "DOMAIN\\IT-Support"). Проверяется
    /// через System.DirectoryServices.AccountManagement на стороне клиента.
    /// </summary>
    public string AllowedAdminGroup { get; set; } = "uuppo.ru\\RemoteSupport-Admins";

    /// <summary>
    /// Если true — пользователь должен нажать "Разрешить" в диалоге перед
    /// началом сессии. Если false — сессия начинается сразу после аутентификации
    /// админа, но пользователь ВСЕГДА видит уведомление и индикатор в трее
    /// (это не отключается конфигурацией).
    /// </summary>
    public bool RequireUserConsent { get; set; } = true;

    public static string ConfigPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "RemoteSupport", "client-config.json");

    public static AppConfig LoadOrDefault()
    {
        try
        {
            if (File.Exists(ConfigPath))
                return JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(ConfigPath)) ?? new AppConfig();
        }
        catch { /* используем значения по умолчанию при повреждённом конфиге */ }
        return new AppConfig();
    }
}
