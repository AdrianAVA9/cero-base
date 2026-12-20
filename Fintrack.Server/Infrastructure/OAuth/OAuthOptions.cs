namespace Fintrack.Server.Infrastructure.OAuth;

/// <summary>
/// Settings for the embedded OAuth 2.1 authorization server (configuration section <c>OAuth</c>).
/// </summary>
public sealed class OAuthOptions
{
    public const string SectionName = "OAuth";

    /// <summary>
    /// Public origin of the authorization server as clients see it (e.g. <c>https://cerobase.com/</c>).
    /// Required when the app sits behind a reverse proxy that rewrites the host: without it, tokens,
    /// metadata and login redirects would advertise the internal host. Left empty, the request host is used.
    /// </summary>
    public string? Issuer { get; set; }

    /// <summary>
    /// Where the authorization endpoint sends a user who has no login session.
    /// Relative to this host by default; set an absolute URL when the SPA lives on another origin.
    /// The original authorization request is appended as <c>returnUrl</c>.
    /// </summary>
    public string LoginUrl { get; set; } = "/auth/login";

    /// <summary>
    /// Where the authorization endpoint sends a logged-in user who has not yet approved the client.
    /// Receives the original authorization request as <c>returnUrl</c>, like <see cref="LoginUrl"/>.
    /// </summary>
    public string ConsentUrl { get; set; } = "/auth/consent";

    /// <summary>
    /// How many OAuth clients may self-register (dynamic client registration) per hour, for the whole server.
    /// </summary>
    public int RegistrationsPerHour { get; set; } = 30;

    /// <summary>
    /// Base64-encoded PFX (with private key) used to sign tokens. Required outside Development/Testing.
    /// Supplied through configuration (e.g. the App Service setting <c>OAuth__SigningCertificate</c>), never committed.
    /// </summary>
    public string? SigningCertificate { get; set; }

    /// <summary>Password of <see cref="SigningCertificate"/>, if the PFX has one.</summary>
    public string? SigningCertificatePassword { get; set; }

    /// <summary>
    /// Base64-encoded PFX (with private key) used to encrypt tokens. Required outside Development/Testing.
    /// </summary>
    public string? EncryptionCertificate { get; set; }

    /// <summary>Password of <see cref="EncryptionCertificate"/>, if the PFX has one.</summary>
    public string? EncryptionCertificatePassword { get; set; }
}
