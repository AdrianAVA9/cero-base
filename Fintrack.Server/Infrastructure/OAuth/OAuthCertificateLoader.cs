using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Fintrack.Server.Infrastructure.OAuth;

/// <summary>
/// Loads a token signing/encryption certificate from a base64-encoded PFX held in configuration.
/// This works on hosting plans that cannot use a certificate store (e.g. Azure App Service Free).
/// </summary>
public static class OAuthCertificateLoader
{
    public static X509Certificate2 Load(string settingName, string? base64Pfx, string? password)
    {
        if (string.IsNullOrWhiteSpace(base64Pfx))
        {
            throw new InvalidOperationException(
                $"{settingName} must be configured outside Development. " +
                "Ephemeral keys would invalidate every issued token on each restart.");
        }

        byte[] pfx;
        try
        {
            pfx = Convert.FromBase64String(base64Pfx.Trim());
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException($"{settingName} is not valid base64.", ex);
        }

        // Keep the private key in memory only: no user profile or key container is needed on Windows
        // App Service. macOS does not support ephemeral key sets.
        var flags = OperatingSystem.IsMacOS()
            ? X509KeyStorageFlags.DefaultKeySet
            : X509KeyStorageFlags.EphemeralKeySet;

        X509Certificate2 certificate;
        try
        {
            certificate = new X509Certificate2(pfx, password, flags);
        }
        catch (CryptographicException ex)
        {
            throw new InvalidOperationException(
                $"{settingName} could not be opened as a PFX. Check the value and its password.", ex);
        }

        if (!certificate.HasPrivateKey)
        {
            throw new InvalidOperationException($"{settingName} does not contain a private key.");
        }

        return certificate;
    }
}
