using Fintrack.Server.Domain.Abstractions;

namespace Fintrack.Server.Application.OAuth;

/// <summary>
/// What a self-registering OAuth client (RFC 7591) is allowed to declare. Registration is open to
/// anyone, so these rules are the only gate on what ends up stored and later shown to users.
/// </summary>
public static class OAuthClientMetadataRules
{
    public const int MaxRedirectUris = 10;
    public const int MaxRedirectUriLength = 2048;
    public const int MaxClientNameLength = 100;

    public const string GrantAuthorizationCode = "authorization_code";
    public const string GrantRefreshToken = "refresh_token";
    public const string ResponseTypeCode = "code";
    public const string ApplicationTypeNative = "native";
    public const string ApplicationTypeWeb = "web";

    private const string InvalidRedirectUri = "invalid_redirect_uri";
    private const string InvalidClientMetadata = "invalid_client_metadata";

    // Schemes that can execute script, read local files or are not a way back into an application.
    private static readonly HashSet<string> ForbiddenSchemes = new(StringComparer.OrdinalIgnoreCase)
    {
        "javascript", "data", "vbscript", "file", "about", "blob", "ftp", "ws", "wss", "mailto", "tel", "sms"
    };

    /// <summary>Returns the first problem found, or null when the metadata is acceptable.</summary>
    public static Error? Validate(
        IReadOnlyCollection<string>? redirectUris,
        string? clientName,
        IReadOnlyCollection<string>? grantTypes,
        IReadOnlyCollection<string>? responseTypes,
        string? applicationType)
    {
        if (redirectUris is null || redirectUris.Count == 0)
        {
            return new Error(InvalidRedirectUri, "At least one redirect_uri is required.");
        }

        if (redirectUris.Count > MaxRedirectUris)
        {
            return new Error(InvalidRedirectUri, $"At most {MaxRedirectUris} redirect_uris are allowed.");
        }

        foreach (var redirectUri in redirectUris)
        {
            var problem = ValidateRedirectUri(redirectUri);
            if (problem is not null)
            {
                return new Error(InvalidRedirectUri, problem);
            }
        }

        if (clientName is not null && clientName.Length > MaxClientNameLength)
        {
            return new Error(InvalidClientMetadata, $"client_name must be at most {MaxClientNameLength} characters.");
        }

        if (grantTypes is { Count: > 0 })
        {
            if (!grantTypes.Contains(GrantAuthorizationCode))
            {
                return new Error(InvalidClientMetadata, "grant_types must include authorization_code.");
            }

            if (grantTypes.Any(g => g is not (GrantAuthorizationCode or GrantRefreshToken)))
            {
                return new Error(InvalidClientMetadata, "Only the authorization_code and refresh_token grant types are supported.");
            }
        }

        if (responseTypes is { Count: > 0 } && responseTypes.Any(r => r != ResponseTypeCode))
        {
            return new Error(InvalidClientMetadata, "Only the code response type is supported.");
        }

        if (applicationType is not (null or ApplicationTypeNative or ApplicationTypeWeb))
        {
            return new Error(InvalidClientMetadata, "application_type must be native or web.");
        }

        return null;
    }

    /// <summary>Returns why <paramref name="redirectUri"/> is not acceptable, or null when it is.</summary>
    public static string? ValidateRedirectUri(string? redirectUri)
    {
        if (string.IsNullOrWhiteSpace(redirectUri))
        {
            return "redirect_uris cannot contain empty values.";
        }

        if (redirectUri.Length > MaxRedirectUriLength)
        {
            return $"redirect_uris must be at most {MaxRedirectUriLength} characters each.";
        }

        if (!Uri.TryCreate(redirectUri, UriKind.Absolute, out var uri))
        {
            return $"'{redirectUri}' is not an absolute URI.";
        }

        if (!string.IsNullOrEmpty(uri.Fragment))
        {
            return "redirect_uris must not contain a fragment.";
        }

        if (uri.Scheme == Uri.UriSchemeHttps)
        {
            return null;
        }

        if (uri.Scheme == Uri.UriSchemeHttp)
        {
            return uri.IsLoopback
                ? null
                : "http redirect_uris are only allowed for loopback addresses (localhost, 127.0.0.1, [::1]).";
        }

        // Private-use schemes for native applications (e.g. myapp://callback).
        return ForbiddenSchemes.Contains(uri.Scheme)
            ? $"The '{uri.Scheme}' scheme is not allowed in redirect_uris."
            : null;
    }

    /// <summary>
    /// A client is native when it says so or when any redirect URI can only belong to an application
    /// on the user's device (loopback or private-use scheme).
    /// </summary>
    public static string ResolveApplicationType(IEnumerable<string> redirectUris, string? requested)
    {
        var hasDeviceRedirect = redirectUris
            .Select(value => new Uri(value, UriKind.Absolute))
            .Any(uri => uri.Scheme != Uri.UriSchemeHttps);

        return hasDeviceRedirect || requested == ApplicationTypeNative
            ? ApplicationTypeNative
            : ApplicationTypeWeb;
    }

    /// <summary>The name shown on the consent screen: trimmed, without control characters, never empty.</summary>
    public static string NormalizeClientName(string? clientName)
    {
        var cleaned = new string((clientName ?? string.Empty).Where(c => !char.IsControl(c)).ToArray()).Trim();
        return cleaned.Length == 0 ? "Unnamed application" : cleaned;
    }
}
