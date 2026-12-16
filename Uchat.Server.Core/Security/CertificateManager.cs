
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Uchat.Server.Core.Security;

public static class CertificateManager
{
    private const string PfxFileName = "uchat-server.pfx";
    private const string CerFileName = "uchat-server.cer";

    public static X509Certificate2 GetOrCreate()
    {
        string directory = AppContext.BaseDirectory;
        string pfxPath = Path.Combine(directory, PfxFileName);
        string cerPath = Path.Combine(directory, CerFileName);

        X509Certificate2 certificate;

        if (File.Exists(pfxPath))
        {
            certificate = new X509Certificate2(
                pfxPath,
                (string?)null);
        }
        else
        {
            // Reload the new certificate from its PFX bytes: on macOS, SslStream can't
            // use a certificate straight from CreateSelfSigned as a server certificate.
            using (X509Certificate2 created = CreateCertificate())
            {
                byte[] pfx = created.Export(X509ContentType.Pfx);
                File.WriteAllBytes(pfxPath, pfx);
                certificate = new X509Certificate2(pfx, (string?)null);
            }

            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(
                    pfxPath,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
        }

        File.WriteAllBytes(
            cerPath,
            certificate.Export(X509ContentType.Cert));

        return certificate;
    }
    private static X509Certificate2 CreateCertificate()
    {
        using RSA rsa = RSA.Create(2048);

        var request = new CertificateRequest(
            "CN=UChat Server",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);

        request.CertificateExtensions.Add(
            new X509BasicConstraintsExtension(false, false, 0, false));

        request.CertificateExtensions.Add(
            new X509KeyUsageExtension(
                X509KeyUsageFlags.DigitalSignature |
                X509KeyUsageFlags.KeyEncipherment,
                false));

        var enhancedKeyUsage = new OidCollection
        {
            new Oid("1.3.6.1.5.5.7.3.1")
        };

        request.CertificateExtensions.Add(
            new X509EnhancedKeyUsageExtension(
                enhancedKeyUsage,
                false));

        var subjectAlternativeNames = new SubjectAlternativeNameBuilder();
        subjectAlternativeNames.AddDnsName("localhost");

        request.CertificateExtensions.Add(
            subjectAlternativeNames.Build());

        return request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddMinutes(-5),
            DateTimeOffset.UtcNow.AddYears(5));
    }
}
