using System.DirectoryServices.AccountManagement;
using System.Runtime.InteropServices;

namespace RemoteSupport.Client;

/// <summary>
/// Resolves the account and allowed group in the domain configured on the client.
/// The login sent over the current protocol is still a claimed identity, not
/// cryptographically authenticated; use Negotiate/Kerberos before production.
/// </summary>
internal static class DomainAuthorizer
{
    public static bool IsMemberOfAllowedGroup(string adminLogin, string allowedGroup)
        => GetAuthorizationFailureReason(adminLogin, allowedGroup) is null;

    public static string? GetAuthorizationFailureReason(string adminLogin, string allowedGroup)
    {
        if (string.IsNullOrWhiteSpace(adminLogin))
            return "Не указан логин администратора.";
        if (string.IsNullOrWhiteSpace(allowedGroup))
            return "На клиенте не настроена разрешённая AD-группа.";

        try
        {
            var userName = ExtractUserName(adminLogin);
            var (domain, groupName) = ParseConfiguredGroup(allowedGroup);
            if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(domain) ||
                string.IsNullOrWhiteSpace(groupName))
                return "Некорректно настроены домен, группа или логин администратора.";

            using var context = new PrincipalContext(ContextType.Domain, domain);

            using var group = GroupPrincipal.FindByIdentity(context, IdentityType.SamAccountName, groupName)
                ?? GroupPrincipal.FindByIdentity(context, IdentityType.Name, groupName);
            if (group is null)
                return $"Группа '{groupName}' не найдена в домене '{domain}'.";

            using var user = UserPrincipal.FindByIdentity(context, IdentityType.SamAccountName, userName);
            if (user is null)
                return $"Пользователь '{userName}' не найден в домене '{domain}'.";
            if (!user.Enabled.GetValueOrDefault(false))
                return $"Учётная запись '{userName}' отключена.";

            var userSid = user.Sid;
            if (userSid is null)
                return $"Не удалось получить SID пользователя '{userName}'.";

            // Recursive enumeration includes users in nested security groups.
            var isMember = group.GetMembers(recursive: true).Any(member =>
                member.Sid is not null && member.Sid.Equals(userSid));

            return isMember
                ? null
                : $"Пользователь '{userName}' не найден среди участников группы '{groupName}' (включая вложенные группы).";
        }
        catch (PrincipalServerDownException ex)
        {
            return "Контроллер домена '" + ExtractDomain(allowedGroup) + "' недоступен: " + ex.Message;
        }
        catch (PrincipalOperationException ex)
        {
            return "Ошибка запроса к Active Directory: " + ex.Message;
        }
        catch (UnauthorizedAccessException ex)
        {
            return "Недостаточно прав для чтения Active Directory: " + ex.Message;
        }
        catch (COMException ex)
        {
            return "Ошибка службы каталогов Windows: " + ex.Message;
        }
        catch (Exception ex)
        {
            return "Ошибка проверки членства в AD: " + ex.Message;
        }
    }

    private static string ExtractUserName(string login)
    {
        var value = login.Trim();
        if (value.Contains('\\'))
            return value.Split('\\', 2)[1].Trim();
        if (value.Contains('@'))
            return value.Split('@', 2)[0].Trim();
        return value;
    }

    private static (string Domain, string GroupName) ParseConfiguredGroup(string group)
    {
        var value = group.Trim();
        var slash = value.LastIndexOf('\\');
        if (slash >= 0)
            return (value[..slash].Trim(), value[(slash + 1)..].Trim());
        return (string.Empty, value);
    }

    private static string ExtractDomain(string group)
    {
        var (domain, _) = ParseConfiguredGroup(group);
        return domain;
    }
}
