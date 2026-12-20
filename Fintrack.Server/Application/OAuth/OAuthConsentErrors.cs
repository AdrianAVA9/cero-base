using Fintrack.Server.Domain.Abstractions;

namespace Fintrack.Server.Application.OAuth;

public static class OAuthConsentErrors
{
    public static readonly Error ClientNotFound = new(
        "OAuthConsent.ClientNotFound",
        "The requesting application is not registered.");

    public static readonly Error ScopesRequired = new(
        "OAuthConsent.ScopesRequired",
        "At least one scope is required.");

    public static Error ScopeNotAllowed(string scope) => new(
        "OAuthConsent.ScopeNotAllowed",
        $"The application is not allowed to request the scope '{scope}'.");
}
