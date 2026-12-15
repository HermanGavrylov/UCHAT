
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Uchat.Server.Core;

public static class TlsCertificateProvider
{
    private static readonly Lazy<X509Certificate2> CertificateInstance =
        new(LoadOrCreate);

    public static X509Certificate2 GetCertificate()
    {
        return CertificateInstance.Value;
    }

    public static string CertificatePath =>
        Path.Combine(AppContext.BaseDirectory, "uchat-server.pfx");

    private static X509Certificate2 LoadOrCreate()
    {
        if (File.Exists(CertificatePath))
        {
            return new X509Certificate2(
                CertificatePath,
                (string?)null,
                X509KeyStorageFlags.EphemeralKeySet);
        }

        using RSA rsa = RSA.Create(2048);

        var request = new CertificateRequest(
            "CN=UChat Server",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);

        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("localhost");
        san.AddIpAddress(IPAddress.Loopback);
        san.AddIpAddress(IPAddress.IPv6Loopback);

        request.CertificateExtensions.Add(
            san.Build());

        request.CertificateExtensions.Add(
            new X509KeyUsageExtension(
                X509KeyUsageFlags.DigitalSignature |
                X509KeyUsageFlags.KeyEncipherment,
                critical: true));

        request.CertificateExtensions.Add(
            new X509BasicConstraintsExtension(
                certificateAuthority: false,
                hasPathLengthConstraint: false,
                pathLengthConstraint: 0,
                critical: true));

        using var generatedCertificate = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddMinutes(-5),
            DateTimeOffset.UtcNow.AddYears(5));

        byte[] certificateBytes =
            generatedCertificate.Export(X509ContentType.Pfx);

        File.WriteAllBytes(CertificatePath, certificateBytes);

        return new X509Certificate2(
            certificateBytes,
            (string?)null,
            X509KeyStorageFlags.EphemeralKeySet);
    }
}
