using System.DirectoryServices.Protocols;
using System.Net;

namespace RemoteSupport.Admin;

public sealed record AdComputer(
    string Name,
    string DnsHostName,
    string OperatingSystem,
    string OperatingSystemVersion,
    string DistinguishedName,
    string ParentDistinguishedName,
    bool Enabled,
    DateTime? LastLogonUtc);

public sealed record AdDirectorySnapshot(
    string DomainDnsName,
    string BaseDistinguishedName,
    IReadOnlyList<string> OrganizationalUnits,
    IReadOnlyList<AdComputer> Computers);

/// <summary>
/// Read-only Active Directory inventory using the current Windows logon.
/// No credentials are requested or persisted. This class only reads LDAP data.
/// </summary>
public sealed class ActiveDirectoryReader
{
    private readonly string _domainDnsName;

    public ActiveDirectoryReader(string domainDnsName)
    {
        _domainDnsName = string.IsNullOrWhiteSpace(domainDnsName)
            ? throw new ArgumentException("Не задано DNS-имя домена.", nameof(domainDnsName))
            : domainDnsName.Trim();
    }

    public AdDirectorySnapshot ReadSnapshot(CancellationToken cancellationToken = default)
    {
        using var connection = new LdapConnection(
            new LdapDirectoryIdentifier(_domainDnsName, 389))
        {
            AuthType = AuthType.Negotiate,
            Credential = CredentialCache.DefaultNetworkCredentials,
            Timeout = TimeSpan.FromSeconds(20)
        };

        connection.SessionOptions.ProtocolVersion = 3;
        connection.SessionOptions.Signing = true;
        connection.SessionOptions.Sealing = true;
        connection.Bind();

        cancellationToken.ThrowIfCancellationRequested();

        var rootResponse = (SearchResponse)connection.SendRequest(
            new SearchRequest("", "(objectClass=*)", SearchScope.Base,
                "defaultNamingContext", "dnsHostName"));

        if (rootResponse.Entries.Count == 0)
            throw new InvalidOperationException("Контроллер домена не вернул RootDSE.");

        var baseDn = GetString(rootResponse.Entries[0], "defaultNamingContext");
        if (string.IsNullOrWhiteSpace(baseDn))
            throw new InvalidOperationException("Active Directory не вернул defaultNamingContext.");

        var ous = SearchPaged(connection, baseDn,
            "(&(objectCategory=organizationalUnit)(objectClass=organizationalUnit))",
            cancellationToken, "distinguishedName");

        var computerEntries = SearchPaged(connection, baseDn,
            "(&(objectCategory=computer)(objectClass=computer))",
            cancellationToken,
            "name", "dNSHostName", "operatingSystem", "operatingSystemVersion",
            "distinguishedName", "userAccountControl", "lastLogonTimestamp");

        var computers = computerEntries.Select(entry =>
        {
            var dn = GetString(entry, "distinguishedName");
            var uacText = GetString(entry, "userAccountControl");
            var disabled = int.TryParse(uacText, out var uac) && (uac & 0x2) != 0;
            return new AdComputer(
                GetString(entry, "name"),
                GetString(entry, "dNSHostName"),
                GetString(entry, "operatingSystem"),
                GetString(entry, "operatingSystemVersion"),
                dn,
                GetParentDn(dn),
                !disabled,
                GetFileTimeUtc(entry, "lastLogonTimestamp"));
        }).OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToArray();

        var ouDns = ous.Select(x => GetString(x, "distinguishedName"))
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new AdDirectorySnapshot(_domainDnsName, baseDn, ouDns, computers);
    }

    private static List<SearchResultEntry> SearchPaged(
        LdapConnection connection,
        string baseDn,
        string filter,
        CancellationToken cancellationToken,
        params string[] attributes)
    {
        const int pageSize = 500;
        var results = new List<SearchResultEntry>();
        byte[] cookie = Array.Empty<byte>();

        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            var request = new SearchRequest(baseDn, filter, SearchScope.Subtree, attributes);
            request.Controls.Add(new PageResultRequestControl(pageSize) { Cookie = cookie });
            var response = (SearchResponse)connection.SendRequest(request);
            results.AddRange(response.Entries.Cast<SearchResultEntry>());

            var page = response.Controls.OfType<PageResultResponseControl>().FirstOrDefault();
            cookie = page?.Cookie ?? Array.Empty<byte>();
        }
        while (cookie.Length > 0);

        return results;
    }

    private static string GetString(SearchResultEntry entry, string attribute)
    {
        if (!entry.Attributes.Contains(attribute) || entry.Attributes[attribute].Count == 0)
            return string.Empty;
        return Convert.ToString(entry.Attributes[attribute][0]) ?? string.Empty;
    }

    private static DateTime? GetFileTimeUtc(SearchResultEntry entry, string attribute)
    {
        if (!entry.Attributes.Contains(attribute) || entry.Attributes[attribute].Count == 0)
            return null;

        try
        {
            var raw = entry.Attributes[attribute][0];
            long value = raw is byte[] bytes
                ? BitConverter.ToInt64(bytes, 0)
                : long.Parse(Convert.ToString(raw)!);
            return value > 0 ? DateTime.FromFileTimeUtc(value) : null;
        }
        catch
        {
            return null;
        }
    }

    internal static string GetParentDn(string distinguishedName)
    {
        var separator = FindUnescapedComma(distinguishedName);
        return separator < 0 ? string.Empty : distinguishedName[(separator + 1)..];
    }

    internal static IReadOnlyList<string> SplitDistinguishedName(string distinguishedName)
    {
        var parts = new List<string>();
        var start = 0;
        var escaped = false;

        for (var i = 0; i < distinguishedName.Length; i++)
        {
            var c = distinguishedName[i];
            if (escaped) { escaped = false; continue; }
            if (c == '\\') { escaped = true; continue; }
            if (c == ',')
            {
                parts.Add(distinguishedName[start..i].Trim());
                start = i + 1;
            }
        }

        if (start < distinguishedName.Length)
            parts.Add(distinguishedName[start..].Trim());
        return parts;
    }

    private static int FindUnescapedComma(string value)
    {
        var escaped = false;
        for (var i = 0; i < value.Length; i++)
        {
            if (escaped) { escaped = false; continue; }
            if (value[i] == '\\') { escaped = true; continue; }
            if (value[i] == ',') return i;
        }
        return -1;
    }
}
