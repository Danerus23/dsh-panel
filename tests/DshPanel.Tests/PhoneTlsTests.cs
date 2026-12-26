using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.AccessControl;
using System.Security.Principal;
using DshPanel.Isolation;
using DshPanel.Server;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// HTTPS-ФУНДАМЕНТ t21: локальный CA создаётся один раз, лист перевыпускается тем же CA при смене
/// адреса, наружу отдаётся только публичный сертификат. Проверки не трогают данные владельца:
/// весь CA живёт под временным корнем.
/// </summary>
public sealed class PhoneTlsTests
{
    [Fact]
    public void CA_создаётся_один_раз_а_лист_перевыпускается_тем_же_CA()
    {
        var temp = PanelTestStand.TempDir();
        var paths = AppPaths.Under(Path.Combine(temp, "iso"));

        using (var first = PhoneTls.LoadOrCreate(paths, IPAddress.Loopback))
        {
            Assert.True(File.Exists(paths.PhoneCaCertFile));
            Assert.True(File.Exists(paths.PhoneCaKeyFile));
            Assert.True(File.Exists(paths.PhoneLeafCertFile));
            Assert.True(File.Exists(paths.PhoneLeafKeyFile));
            Assert.True(PhoneTls.Covers(first.Leaf, IPAddress.Loopback));

#pragma warning disable CA1416 // ACL — только Windows; вне Windows ветка не исполняется
            if (OperatingSystem.IsWindows())
            {
                var me = WindowsIdentity.GetCurrent().User;
                var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
                foreach (var key in new[] { paths.PhoneCaKeyFile, paths.PhoneLeafKeyFile })
                {
                    var rules = new FileInfo(key).GetAccessControl()
                        .GetAccessRules(true, true, typeof(SecurityIdentifier))
                        .OfType<FileSystemAccessRule>();
                    Assert.All(rules, rule => Assert.True(
                        rule.IdentityReference is SecurityIdentifier sid && (sid == me || sid == system),
                        $"ключ HTTPS открыт посторонней учётной записи «{rule.IdentityReference}»"));
                }
            }
#pragma warning restore CA1416

            var publicCa = File.ReadAllText(paths.PhoneCaCertFile);
            Assert.Contains("BEGIN CERTIFICATE", publicCa, StringComparison.Ordinal);
            Assert.DoesNotContain("PRIVATE KEY", publicCa, StringComparison.Ordinal);

            using (var again = PhoneTls.LoadOrCreate(paths, IPAddress.Loopback))
            {
                Assert.Equal(first.CaFingerprint, again.CaFingerprint);
            }

            using (var moved = PhoneTls.LoadOrCreate(paths, IPAddress.Parse("10.1.2.3")))
            {
                Assert.Equal(first.CaFingerprint, moved.CaFingerprint);
                Assert.True(PhoneTls.Covers(moved.Leaf, IPAddress.Parse("10.1.2.3")));
                Assert.False(PhoneTls.Covers(moved.Leaf, IPAddress.Loopback));
            }
        }

        PanelTestStand.RemoveTemp(temp);
    }

    [Fact]
    public void Схема_https_понимает_порт_443_по_умолчанию_и_не_пускает_http_origin()
    {
        Assert.True(PhoneGate.OwnHostName("192.168.1.5", IPAddress.Parse("192.168.1.5"), 443, secure: true));
        Assert.False(PhoneGate.OwnHostName("192.168.1.5", IPAddress.Parse("192.168.1.5"), 80, secure: true));
        Assert.True(PhoneGate.OwnOrigin("https://192.168.1.5", IPAddress.Parse("192.168.1.5"), 443, secure: true));
        Assert.False(PhoneGate.OwnOrigin("http://192.168.1.5", IPAddress.Parse("192.168.1.5"), 443, secure: true));
        Assert.True(PhoneGate.OwnHostName("192.168.1.5:8443", IPAddress.Parse("192.168.1.5"), 8443, secure: true));
    }

    [Fact]
    public void Secure_cookie_ставится_только_на_https()
    {
        var plain = PhoneGate.SetCookie("value", secure: false);
        var tls = PhoneGate.SetCookie("value", secure: true);

        Assert.DoesNotContain("Secure", plain, StringComparison.Ordinal);
        Assert.Contains("; Secure", tls, StringComparison.Ordinal);
        Assert.Contains("HttpOnly", tls, StringComparison.Ordinal);
    }
}
