using System.DirectoryServices.AccountManagement;
using System.Security.Principal;

namespace RemoteSupport.Client;

/// <summary>
/// Checks whether the claimed domain account belongs to the configured AD group.
/// IMPORTANT: this is an authorization lookup only. The current wire protocol
/// carries a claimed login string; it does not cryptographically bind that string
/// to the TLS peer. Do not treat this check alone as production authentication.
/// </summary>
internal static class DomainAuthorizer
{
    public static bool IsMemberOfAllowedGroup(string adminLogin, string allowedGroup)
    {
        if (string.IsNullOrWhiteSpace(adminLogin) || string.IsNullOrWhiteSpace(allowedGroup))
            return false;

        try
        {
            var (domain, userName) = ParseAccount(adminLogin);
            if (string.IsNullOrWhiteSpace(userName))
                return false;

            using var context = string.IsNullOrWhiteSpace(domain)
                ? new PrincipalContext(ContextType.Domain)
                : new PrincipalContext(ContextType.Domain, domain);

            using var group = GroupPrincipal.FindByIdentity(context, IdentityType.SamAccountName, ExtractGroupName(allowedGroup))
                ?? GroupPrincipal.FindByIdentity(context, IdentityType.Name, ExtractGroupName(allowedGroup));
            // Active Directory groups do not expose an Enabled property.
            if (group is null)
                return false;

            using var user = UserPrincipal.FindByIdentity(context, IdentityType.SamAccountName, userName);
            if (user is null || !user.Enabled.GetValueOrDefault(false))
                return false;

            // GetMembers(true) resolves nested group membership.
            return group.GetMembers(recursive: true).Any(member =>
                member.Sid is not null && user.Sid is not null && member.Sid.Equals(user.Sid));
        }
        catch (PrincipalServerDownException)
        {
            return false; // fail closed if a domain controller cannot be reached
        }
        catch (PrincipalOperationException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return false;
        }
    }

    private static (string? Domain, string UserName) ParseAccount(string login)
    {
        var value = login.Trim();
        if (value.Contains('\\'))
        {
            var parts = value.Split('\\', 2);
            return (parts[0], parts[1]);
        }

        if (value.Contains('@'))
        {
            var parts = value.Split('@', 2);
            return (parts[1], parts[0]);
        }

        return (null, value);
    }

    private static string ExtractGroupName(string group)
    {
        var value = group.Trim();
        var slash = value.LastIndexOf('\\');
        return slash >= 0 ? value[(slash + 1)..] : value;
    }
}
