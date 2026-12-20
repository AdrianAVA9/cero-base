using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using Microsoft.IdentityModel.Tokens;

namespace Fintrack.Server.Infrastructure.OAuth;

/// <summary>
/// Loads a token signing/encryption key from a base64-encoded PFX held in configuration.
/// <para>
/// The PFX is parsed in managed code and the private key is imported straight into memory. It
/// deliberately does NOT go through the Windows certificate store (<c>new X509Certificate2(pfx, ...)</c>):
/// that import needs a user profile, which Azure App Service does not load, and fails there with
/// "The system cannot find the file specified" even with <c>EphemeralKeySet</c>.
/// </para>
/// </summary>
public static class OAuthCertificateLoader
{
    public static RsaSecurityKey Load(string settingName, string? base64Pfx, string? password)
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

        // PKCS#12 distinguishes "no password" from "empty password", and tools differ in which one
        // they write for an unprotected file, so both are tried when none is configured.
        string?[] candidates = string.IsNullOrEmpty(password) ? [null, string.Empty] : [password];

        byte[]? encryptedPrivateKey = null;
        X509Certificate2? certificate = null;

        try
        {
            var info = Pkcs12Info.Decode(pfx, out _, skipCopy: true);

            if (info.IntegrityMode == Pkcs12IntegrityMode.Password)
            {
                var match = Array.FindIndex(candidates, candidate => info.VerifyMac(candidate));
                if (match < 0)
                {
                    throw new CryptographicException("The PFX password is incorrect.");
                }

                candidates = [candidates[match]];
            }

            password = candidates[0];

            foreach (var safe in info.AuthenticatedSafe)
            {
                if (safe.ConfidentialityMode == Pkcs12ConfidentialityMode.Password)
                {
                    safe.Decrypt(password);
                }
                else if (safe.ConfidentialityMode != Pkcs12ConfidentialityMode.None)
                {
                    continue;
                }

                foreach (var bag in safe.GetBags())
                {
                    switch (bag)
                    {
                        case Pkcs12ShroudedKeyBag keyBag when encryptedPrivateKey is null:
                            encryptedPrivateKey = keyBag.EncryptedPkcs8PrivateKey.ToArray();
                            break;

                        // Public part only: creating it touches no key storage.
                        case Pkcs12CertBag certBag when certificate is null && certBag.IsX509Certificate:
                            certificate = certBag.GetCertificate();
                            break;
                    }
                }
            }
        }
        catch (CryptographicException ex)
        {
            throw new InvalidOperationException(
                $"{settingName} could not be opened as a PFX. Check the value and its password.", ex);
        }

        if (encryptedPrivateKey is null)
        {
            certificate?.Dispose();
            throw new InvalidOperationException($"{settingName} does not contain a private key.");
        }

        // In-memory key (no key container, no user profile). It lives for the lifetime of the app.
        var rsa = RSA.Create();
        try
        {
            rsa.ImportEncryptedPkcs8PrivateKey(password.AsSpan(), encryptedPrivateKey, out _);
        }
        catch (CryptographicException ex)
        {
            rsa.Dispose();
            certificate?.Dispose();
            throw new InvalidOperationException(
                $"{settingName} must contain an RSA private key protected by the configured password.", ex);
        }

        // A stable key id, so tokens issued before a restart are still matched to this key after it.
        var keyId = certificate?.Thumbprint
            ?? Convert.ToHexString(SHA256.HashData(rsa.ExportSubjectPublicKeyInfo()));
        certificate?.Dispose();

        return new RsaSecurityKey(rsa) { KeyId = keyId };
    }
}
