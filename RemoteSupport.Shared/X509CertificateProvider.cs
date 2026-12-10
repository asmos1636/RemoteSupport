using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace RemoteSupport.Shared;

/// <summary>
/// Создаёт/загружает сертификат, которым клиент шифрует входящий канал.
/// В домене рекомендуется заменить на сертификат, выданный внутренним CA
/// (через автозаполнение групповой политикой), а не самоподписанный.
/// </summary>
public sealed class X509CertificateProvider
{
    private readonly string _certPath;
    private X509Certificate2? _cached;

    public X509CertificateProvider(string certPath)
    {
        _certPath = certPath;
    }

    public X509Certificate2 GetOrCreateSelfSignedCertificate()
    {
        if (_cached != null) return _cached;

        if (File.Exists(_certPath))
        {
            _cached = new X509Certificate2(_certPath, (string?)null, X509KeyStorageFlags.Exportable | X509KeyStorageFlags.MachineKeySet);
            return _cached;
        }

        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest($"CN={Environment.MachineName}-RemoteSupport", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(5));

        var exported = cert.Export(X509ContentType.Pfx);
        Directory.CreateDirectory(Path.GetDirectoryName(_certPath)!);
        File.WriteAllBytes(_certPath, exported);

        _cached = new X509Certificate2(exported, (string?)null, X509KeyStorageFlags.Exportable | X509KeyStorageFlags.MachineKeySet);
        return _cached;
    }
}
