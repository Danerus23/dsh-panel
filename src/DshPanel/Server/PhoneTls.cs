// ЛОКАЛЬНЫЙ CA И ЛИСТ ДЛЯ HTTPS-КАЛИТКИ (t21).
//
// Зачем свой CA: телефону нужен secure context, а публичного имени у панели в домашней сети нет.
// Владелец один раз ставит наш корневой сертификат на телефон, после чего Chrome доверяет
// https://<адрес>:<порт> без предупреждений.
//
// Границы, которые держатся здесь:
//   * CA создаётся ОДИН раз; его закрытый ключ лежит только в каталоге состояния панели и получает
//     ACL «только владелец». В репозиторий и в ~/.dsh он не попадает;
//   * лист перевыпускается тем же CA, когда меняется адрес (DHCP) или кончается срок, — CA на
//     телефоне при этом остаётся прежним;
//   * наружу (страница /setup) отдаётся ТОЛЬКО публичный сертификат CA, без ключа.
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using DshPanel.Backup;
using DshPanel.Isolation;

namespace DshPanel.Server;

public sealed class PhoneTls : IDisposable
{
    /// <summary>Сколько живёт лист. Меньше двух лет — и перевыпуск не станет вечной работой.</summary>
    public static readonly TimeSpan LeafLifetime = TimeSpan.FromDays(397);

    /// <summary>За сколько до конца срока лист перевыпускается сам (телефон не должен ловить обрыв).</summary>
    public static readonly TimeSpan LeafRenewBefore = TimeSpan.FromDays(30);

    private readonly X509Certificate2 _ca;
    private readonly X509Certificate2 _leaf;

    private PhoneTls(X509Certificate2 ca, X509Certificate2 leaf, string caPem, string directory)
    {
        _ca = ca;
        _leaf = leaf;
        CaCertificatePem = caPem;
        Directory = directory;
        CaFingerprint = Fingerprint(ca);
    }

    /// <summary>Каталог, в котором лежат ca.crt/ca.key/server.crt/server.key.</summary>
    public string Directory { get; }

    /// <summary>Публичный сертификат CA в PEM — ЕГО и только его отдаём телефону.</summary>
    public string CaCertificatePem { get; }

    /// <summary>Отпечаток SHA-256 публичного CA: человек сверяет его на телефоне глазами.</summary>
    public string CaFingerprint { get; }

    /// <summary>Лист для TLS-рукопожатия.</summary>
    public X509Certificate2 Leaf => _leaf;

    /// <summary>Публичный CA (без закрытого ключа) — для цепочки/сверки.</summary>
    public X509Certificate2 CaCertificate => _ca;

    /// <summary>
    /// Загрузить CA и лист или создать их. Один вызов на запуск калитки.
    ///
    /// ⚠️ Битый/неполный CA НЕ пересоздаётся молча: новый корень сломал бы доверие на телефоне,
    /// и человек увидел бы предупреждение браузера без объяснения. Ошибка — исключение, а не
    /// «на всякий случай новый CA».
    /// </summary>
    public static PhoneTls LoadOrCreate(AppPaths paths, IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(address);

        var directory = paths.PhoneTlsDir;
        System.IO.Directory.CreateDirectory(directory);

        // Права — ДО первого файла: новый каталог наследует ACL, и ключ не полежит открытым ни мига.
        Protect(directory);

        var caCertPath = paths.PhoneCaCertFile;
        var caKeyPath = paths.PhoneCaKeyFile;

        X509Certificate2 ca;
        string caPem;

        if (File.Exists(caCertPath) || File.Exists(caKeyPath))
        {
            if (!File.Exists(caCertPath) || !File.Exists(caKeyPath))
                throw new InvalidOperationException("CA панели неполон: есть только один из файлов ca.crt/ca.key.");

            caPem = File.ReadAllText(caCertPath, Encoding.UTF8);
            ca = X509Certificate2.CreateFromPem(caPem, File.ReadAllText(caKeyPath, Encoding.UTF8));
        }
        else
        {
            using var key = RSA.Create(3072);
            var request = new CertificateRequest(
                "CN=DSH Panel Local CA", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

            request.CertificateExtensions.Add(
                new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, 0, critical: true));
            request.CertificateExtensions.Add(
                new X509KeyUsageExtension(
                    X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign | X509KeyUsageFlags.DigitalSignature,
                    critical: true));
            request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, critical: false));

            var now = DateTimeOffset.UtcNow;
            using var created = request.CreateSelfSigned(now.AddDays(-1), now.AddYears(10));
            caPem = created.ExportCertificatePem();
            ca = X509Certificate2.CreateFromPem(caPem, key.ExportPkcs8PrivateKeyPem());

            File.WriteAllText(caCertPath, caPem, new UTF8Encoding(false));
            File.WriteAllText(caKeyPath, key.ExportPkcs8PrivateKeyPem(), new UTF8Encoding(false));
        }

        Protect(caKeyPath);

        var leaf = LoadOrIssueLeaf(paths, ca, address);
        Protect(paths.PhoneLeafKeyFile);

        return new PhoneTls(ca, leaf, caPem, directory);
    }

    private static X509Certificate2 LoadOrIssueLeaf(AppPaths paths, X509Certificate2 ca, IPAddress address)
    {
        var certPath = paths.PhoneLeafCertFile;
        var keyPath = paths.PhoneLeafKeyFile;

        if (File.Exists(certPath) && File.Exists(keyPath))
        {
            var leaf = X509Certificate2.CreateFromPem(
                File.ReadAllText(certPath, Encoding.UTF8),
                File.ReadAllText(keyPath, Encoding.UTF8));

            if (Covers(leaf, address) && leaf.NotAfter.ToUniversalTime() > DateTime.UtcNow.Add(LeafRenewBefore))
                return Persist(leaf);

            leaf.Dispose();
        }

        using var leafKey = RSA.Create(2048);
        var request = new CertificateRequest(
            $"CN={address}", leafKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

        var san = new SubjectAlternativeNameBuilder();
        san.AddIpAddress(address);
        request.CertificateExtensions.Add(san.Build(critical: false));
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, critical: true));
        request.CertificateExtensions.Add(
            new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, critical: true));
        request.CertificateExtensions.Add(
            new X509EnhancedKeyUsageExtension(
                new OidCollection { new("1.3.6.1.5.5.7.3.1") }, critical: false));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, critical: false));

        var now = DateTimeOffset.UtcNow;
        var serial = RandomNumberGenerator.GetBytes(16);
        using var issued = request.Create(ca, now.AddDays(-1), now.Add(LeafLifetime), serial);
        using var withKey = issued.CopyWithPrivateKey(leafKey);

        File.WriteAllText(certPath, withKey.ExportCertificatePem(), new UTF8Encoding(false));
        File.WriteAllText(keyPath, leafKey.ExportPkcs8PrivateKeyPem(), new UTF8Encoding(false));

        return Persist(X509Certificate2.CreateFromPem(
            withKey.ExportCertificatePem(),
            leafKey.ExportPkcs8PrivateKeyPem()));
    }

    /// <summary>
    /// ПЕРЕСЕЛИТЬ КЛЮЧ В ХРАНИЛИЩЕ ПЛАТФОРМЫ. SslStream на Windows отказывается рукопожаться
    /// с «эфемерным» ключом из PEM («platform does not support ephemeral keys»); PFX-импорт с
    /// PersistKeySet создаёт обычный ключ пользователя. Файл PFX никуда не пишется — он живёт в
    /// памяти одну операцию.
    /// </summary>
    private static X509Certificate2 Persist(X509Certificate2 certificate)
    {
        if (!certificate.HasPrivateKey)
            throw new InvalidOperationException("у листа HTTPS нет закрытого ключа");

        var pfx = certificate.Export(X509ContentType.Pfx, "dsh-panel-tls");
        return X509CertificateLoader.LoadPkcs12(
            pfx,
            "dsh-panel-tls",
            X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.PersistKeySet | X509KeyStorageFlags.Exportable);
    }

    /// <summary>Есть ли в SAN листа этот адрес (имя листа — уже второй носитель, SAN главный).</summary>
    public static bool Covers(X509Certificate2 certificate, IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        ArgumentNullException.ThrowIfNull(address);

        foreach (var extension in certificate.Extensions)
        {
            if (extension is not X509SubjectAlternativeNameExtension san) continue;

            foreach (var name in san.EnumerateIPAddresses())
                if (name.Equals(address)) return true;
        }

        return false;
    }

    /// <summary>Отпечаток в виде, который человек может сверить: AA:BB:…</summary>
    public static string Fingerprint(X509Certificate2 certificate) =>
        string.Join(":", certificate.GetCertHash(HashAlgorithmName.SHA256).Select(value => value.ToString("X2")));

    private static void Protect(string path)
    {
        var result = BackupEngine.RestrictToOwner(path);
        if (result is null || !result.Ok)
            throw new InvalidOperationException("не удалось закрыть ключи HTTPS на владельца");
    }

    public void Dispose()
    {
        _leaf.Dispose();
        _ca.Dispose();
    }
}
