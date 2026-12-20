using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Fintrack.Server.Infrastructure.OAuth;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;
using OpenIddict.Server;

namespace Fintrack.Tests.Infrastructure.OAuth;

public class OAuthCertificateLoaderTests
{
    private const string Setting = "OAuth:SigningCertificate";

    private static string CreateBase64Pfx(string? password, X509KeyUsageFlags usage, bool includePrivateKey = true)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=Test OAuth", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(usage, critical: true));

        using var certificate = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddYears(1));

        var bytes = includePrivateKey
            ? certificate.Export(X509ContentType.Pfx, password)
            : certificate.Export(X509ContentType.Cert);

        return Convert.ToBase64String(bytes);
    }

    // ── Loader ──────────────────────────────────────────────────────

    [Fact]
    public void Should_LoadCertificateWithPrivateKey_When_PfxHasPassword()
    {
        var pfx = CreateBase64Pfx("pfx-password", X509KeyUsageFlags.DigitalSignature);

        using var certificate = OAuthCertificateLoader.Load(Setting, pfx, "pfx-password");

        certificate.HasPrivateKey.Should().BeTrue();
        certificate.Subject.Should().Be("CN=Test OAuth");
    }

    [Fact]
    public void Should_LoadCertificate_When_PfxHasNoPassword()
    {
        var pfx = CreateBase64Pfx(password: null, X509KeyUsageFlags.DigitalSignature);

        using var certificate = OAuthCertificateLoader.Load(Setting, pfx, password: null);

        certificate.HasPrivateKey.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Should_Throw_When_SettingIsMissing(string? value)
    {
        var act = () => OAuthCertificateLoader.Load(Setting, value, null);

        act.Should().Throw<InvalidOperationException>().WithMessage($"{Setting} must be configured*");
    }

    [Fact]
    public void Should_Throw_When_ValueIsNotBase64()
    {
        var act = () => OAuthCertificateLoader.Load(Setting, "not base64 !!!", null);

        act.Should().Throw<InvalidOperationException>().WithMessage("*not valid base64*");
    }

    [Fact]
    public void Should_Throw_When_PasswordIsWrong()
    {
        var pfx = CreateBase64Pfx("pfx-password", X509KeyUsageFlags.DigitalSignature);

        var act = () => OAuthCertificateLoader.Load(Setting, pfx, "wrong");

        act.Should().Throw<InvalidOperationException>().WithMessage("*could not be opened as a PFX*");
    }

    [Fact]
    public void Should_Throw_When_CertificateHasNoPrivateKey()
    {
        var publicOnly = CreateBase64Pfx(null, X509KeyUsageFlags.DigitalSignature, includePrivateKey: false);

        var act = () => OAuthCertificateLoader.Load(Setting, publicOnly, null);

        act.Should().Throw<InvalidOperationException>().WithMessage("*does not contain a private key*");
    }

    // ── Server registration outside Development ─────────────────────

    private static IHostEnvironment ProductionEnvironment()
    {
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(Environments.Production);
        return environment;
    }

    private static IConfiguration Configuration(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    [Fact]
    public void Should_UseConfiguredCertificates_When_EnvironmentIsProduction()
    {
        var configuration = Configuration(new()
        {
            ["OAuth:Issuer"] = "https://cerobase.com/",
            ["OAuth:SigningCertificate"] = CreateBase64Pfx("s", X509KeyUsageFlags.DigitalSignature),
            ["OAuth:SigningCertificatePassword"] = "s",
            ["OAuth:EncryptionCertificate"] = CreateBase64Pfx("e", X509KeyUsageFlags.KeyEncipherment),
            ["OAuth:EncryptionCertificatePassword"] = "e"
        });

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOAuthServer(configuration, ProductionEnvironment());

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptionsMonitor<OpenIddictServerOptions>>().CurrentValue;

        options.SigningCredentials.Should().ContainSingle();
        options.EncryptionCredentials.Should().ContainSingle();
        options.Issuer.Should().Be(new Uri("https://cerobase.com/"));
    }

    [Fact]
    public void Should_FailAtStartup_When_CertificatesAreMissingInProduction()
    {
        var services = new ServiceCollection();
        services.AddLogging();

        // Thrown while services are registered, i.e. before the app can start serving requests.
        var act = () => services.AddOAuthServer(Configuration(new()), ProductionEnvironment());

        act.Should().Throw<InvalidOperationException>().WithMessage("OAuth:SigningCertificate must be configured*");
    }
}
