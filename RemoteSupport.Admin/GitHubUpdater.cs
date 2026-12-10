using System.Diagnostics;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RemoteSupport.Admin;

public sealed record UpdateCheckResult(Version CurrentVersion, Version LatestVersion, string ReleaseUrl,
    string InstallerUrl, string ChecksumUrl)
{
    public bool UpdateAvailable => LatestVersion > CurrentVersion;
}

/// <summary>
/// Checks the latest published GitHub Release and downloads the Admin installer.
/// The installer SHA-256 is verified before it is launched.
/// </summary>
public sealed class GitHubUpdater
{
    private const string Owner = "asmos1636";
    private const string Repository = "RemoteSupport";
    private const string InstallerName = "RemoteSupport-Admin-Setup.exe";
    private const string ChecksumName = "RemoteSupport-Admin-Setup.exe.sha256";
    private static readonly HttpClient Http = CreateClient();

    public static Version CurrentVersion =>
        Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(1, 0, 0, 0);

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("RemoteSupport-Admin-Updater/1.0");
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public async Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default)
    {
        using var response = await Http.GetAsync(
            $"https://api.github.com/repos/{Owner}/{Repository}/releases/latest",
            HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var root = json.RootElement;
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        var versionText = tag.TrimStart('v', 'V');
        if (!Version.TryParse(versionText, out var latest))
            throw new InvalidDataException($"Некорректная версия релиза GitHub: {tag}");

        var assets = root.GetProperty("assets").EnumerateArray().ToArray();
        var installer = assets.FirstOrDefault(x => x.GetProperty("name").GetString() == InstallerName);
        var checksum = assets.FirstOrDefault(x => x.GetProperty("name").GetString() == ChecksumName);
        if (installer.ValueKind == JsonValueKind.Undefined || checksum.ValueKind == JsonValueKind.Undefined)
            throw new InvalidDataException("В релизе отсутствует установщик Admin или файл контрольной суммы.");

        return new UpdateCheckResult(
            CurrentVersion,
            latest,
            root.GetProperty("html_url").GetString() ?? $"https://github.com/{Owner}/{Repository}/releases/latest",
            installer.GetProperty("browser_download_url").GetString()!,
            checksum.GetProperty("browser_download_url").GetString()!);
    }

    public async Task<string> DownloadAndVerifyAsync(UpdateCheckResult update,
        IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        var directory = Path.Combine(Path.GetTempPath(), "RemoteSupport", "Updates");
        Directory.CreateDirectory(directory);
        var installerPath = Path.Combine(directory, InstallerName);
        var checksumPath = Path.Combine(directory, ChecksumName);

        await DownloadAsync(update.InstallerUrl, installerPath, progress, cancellationToken);
        await DownloadAsync(update.ChecksumUrl, checksumPath, null, cancellationToken);

        var checksumText = await File.ReadAllTextAsync(checksumPath, cancellationToken);
        var expectedHash = checksumText.Split(new[] { ' ', '\t', '\r', '\n' },
            StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();

        if (string.IsNullOrWhiteSpace(expectedHash) || expectedHash.Length != 64 ||
            !expectedHash.All(Uri.IsHexDigit))
            throw new InvalidDataException("Файл контрольной суммы SHA-256 имеет неверный формат.");

        await using var file = File.OpenRead(installerPath);
        var actualHash = Convert.ToHexString(await SHA256.HashDataAsync(file, cancellationToken));
        if (!CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(actualHash.ToUpperInvariant()),
            Encoding.ASCII.GetBytes(expectedHash.ToUpperInvariant())))
        {
            File.Delete(installerPath);
            throw new InvalidDataException("SHA-256 установщика не совпадает. Запуск обновления отменён.");
        }

        return installerPath;
    }

    public static void StartInstallerAndExit(string installerPath)
    {
        var start = new ProcessStartInfo
        {
            FileName = installerPath,
            Arguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS",
            UseShellExecute = true,
            Verb = "runas"
        };
        Process.Start(start);
        Application.Exit();
    }

    private static async Task DownloadAsync(string url, string path, IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;
        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None,
            81920, useAsync: true);
        var buffer = new byte[81920];
        long received = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            received += read;
            if (total is > 0)
                progress?.Report((int)Math.Clamp(received * 100 / total.Value, 0, 100));
        }
    }
}
