using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Fintrack.Server.Infrastructure.OAuth;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;
using OpenIddict.Server;

namespace Fintrack.Tests.Infrastructure.OAuth;

public class OAuthCertificateLoaderTests
{
    private const string Setting = "OAuth:SigningCertificate";

    private static (string Base64, string Thumbprint, RSAParameters PublicKey) CreatePfx(
        string? password, X509KeyUsageFlags usage)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=Test OAuth", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(usage, critical: true));

        using var certificate = request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-1),
            DateTimeOffset.UtcNow.AddYears(1));

        return (
            Convert.ToBase64String(certificate.Export(X509ContentType.Pfx, password)),
            certificate.Thumbprint,
            rsa.ExportParameters(includePrivateParameters: false));
    }

    private static string CreateBase64Pfx(string? password, X509KeyUsageFlags usage) =>
        CreatePfx(password, usage).Base64;

    // ── Loader ──────────────────────────────────────────────────────

    [Fact]
    public void Should_LoadTheCertificatesPrivateKey_When_PfxHasPassword()
    {
        var (pfx, thumbprint, publicKey) = CreatePfx("pfx-password", X509KeyUsageFlags.DigitalSignature);

        var key = OAuthCertificateLoader.Load(Setting, pfx, "pfx-password");

        key.PrivateKeyStatus.Should().Be(PrivateKeyStatus.Exists);
        key.KeyId.Should().Be(thumbprint);
        key.Rsa.ExportParameters(false).Modulus.Should().Equal(publicKey.Modulus);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Should_LoadKey_When_PfxHasNoPassword(string? suppliedPassword)
    {
        var pfx = CreateBase64Pfx(password: null, X509KeyUsageFlags.DigitalSignature);

        var key = OAuthCertificateLoader.Load(Setting, pfx, suppliedPassword);

        key.PrivateKeyStatus.Should().Be(PrivateKeyStatus.Exists);
    }

    [Fact]
    public void Should_ProduceAKeyThatSignsAndDecrypts()
    {
        var pfx = CreateBase64Pfx("pfx-password", X509KeyUsageFlags.DigitalSignature);
        var key = OAuthCertificateLoader.Load(Setting, pfx, "pfx-password");
        var data = Encoding.UTF8.GetBytes("round trip");

        var signature = key.Rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var encrypted = key.Rsa.Encrypt(data, RSAEncryptionPadding.OaepSHA1);

        key.Rsa.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1).Should().BeTrue();
        key.Rsa.Decrypt(encrypted, RSAEncryptionPadding.OaepSHA1).Should().Equal(data);
    }

    [Fact]
    public void Should_ReturnTheSameKeyId_When_TheSamePfxIsLoadedAgain()
    {
        // A restart must not change the key id, or tokens issued earlier could not be matched to the key.
        var pfx = CreateBase64Pfx("pfx-password", X509KeyUsageFlags.DigitalSignature);

        var first = OAuthCertificateLoader.Load(Setting, pfx, "pfx-password");
        var second = OAuthCertificateLoader.Load(Setting, pfx, "pfx-password");

        second.KeyId.Should().Be(first.KeyId);
    }

    [Fact]
    public void Should_IgnoreSurroundingWhitespace_In_TheBase64Value()
    {
        var pfx = CreateBase64Pfx("pfx-password", X509KeyUsageFlags.DigitalSignature);

        var key = OAuthCertificateLoader.Load(Setting, $"  {pfx}\r\n", "pfx-password");

        key.PrivateKeyStatus.Should().Be(PrivateKeyStatus.Exists);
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
    public void Should_Throw_When_ValueIsBase64ButNotAPfx()
    {
        var notAPfx = Convert.ToBase64String(Encoding.UTF8.GetBytes("this is not a certificate file"));

        var act = () => OAuthCertificateLoader.Load(Setting, notAPfx, "pfx-password");

        act.Should().Throw<InvalidOperationException>().WithMessage("*could not be opened as a PFX*");
    }

    [Theory]
    [InlineData("wrong")]
    [InlineData("")]
    [InlineData(null)]
    public void Should_Throw_When_PasswordIsWrong(string? suppliedPassword)
    {
        var pfx = CreateBase64Pfx("pfx-password", X509KeyUsageFlags.DigitalSignature);

        var act = () => OAuthCertificateLoader.Load(Setting, pfx, suppliedPassword);

        act.Should().Throw<InvalidOperationException>().WithMessage("*could not be opened as a PFX*");
    }

    [Fact]
    public void Should_Throw_When_PfxHasNoPrivateKey()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=Public only", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var withKey = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        using var publicOnly = new X509Certificate2(withKey.Export(X509ContentType.Cert));
        var pfx = Convert.ToBase64String(publicOnly.Export(X509ContentType.Pfx, "pfx-password"));

        var act = () => OAuthCertificateLoader.Load(Setting, pfx, "pfx-password");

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
        var signing = CreatePfx("s", X509KeyUsageFlags.DigitalSignature);
        var encryption = CreatePfx("e", X509KeyUsageFlags.KeyEncipherment);
        var configuration = Configuration(new()
        {
            ["OAuth:Issuer"] = "https://cerobase.com/",
            ["OAuth:SigningCertificate"] = signing.Base64,
            ["OAuth:SigningCertificatePassword"] = "s",
            ["OAuth:EncryptionCertificate"] = encryption.Base64,
            ["OAuth:EncryptionCertificatePassword"] = "e"
        });

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOAuthServer(configuration, ProductionEnvironment());

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptionsMonitor<OpenIddictServerOptions>>().CurrentValue;

        options.SigningCredentials.Should().ContainSingle().Which.Key.KeyId.Should().Be(signing.Thumbprint);
        options.EncryptionCredentials.Should().ContainSingle().Which.Key.KeyId.Should().Be(encryption.Thumbprint);
        options.Issuer.Should().Be(new Uri("https://cerobase.com/"));
    }

    [Fact]
    public void Should_UseConfiguredCertificates_When_EnvironmentIsDevelopment()
    {
        // Lets a developer exercise the production certificate path locally.
        var signing = CreatePfx("s", X509KeyUsageFlags.DigitalSignature);
        var encryption = CreatePfx("e", X509KeyUsageFlags.KeyEncipherment);
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(Environments.Development);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOAuthServer(
            Configuration(new()
            {
                ["OAuth:SigningCertificate"] = signing.Base64,
                ["OAuth:SigningCertificatePassword"] = "s",
                ["OAuth:EncryptionCertificate"] = encryption.Base64,
                ["OAuth:EncryptionCertificatePassword"] = "e"
            }),
            environment);

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptionsMonitor<OpenIddictServerOptions>>().CurrentValue;

        options.SigningCredentials.Should().ContainSingle().Which.Key.KeyId.Should().Be(signing.Thumbprint);
        options.EncryptionCredentials.Should().ContainSingle().Which.Key.KeyId.Should().Be(encryption.Thumbprint);
    }

    [Fact]
    public void Should_FailAtStartup_When_OnlyOneCertificateIsConfiguredInDevelopment()
    {
        var environment = Substitute.For<IHostEnvironment>();
        environment.EnvironmentName.Returns(Environments.Development);
        var services = new ServiceCollection();
        services.AddLogging();

        var act = () => services.AddOAuthServer(
            Configuration(new()
            {
                ["OAuth:SigningCertificate"] = CreateBase64Pfx("s", X509KeyUsageFlags.DigitalSignature),
                ["OAuth:SigningCertificatePassword"] = "s"
            }),
            environment);

        act.Should().Throw<InvalidOperationException>().WithMessage("OAuth:EncryptionCertificate must be configured*");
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
