using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Fintrack.IntegrationTests.Infrastructure
{
    /// <summary>
    /// Same host as <see cref="IntegrationTestWebAppFactory"/> but WITHOUT the fake <see cref="TestAuthHandler"/>
    /// as default scheme, so requests go through the real cookie / OAuth bearer authentication.
    /// </summary>
    public class OAuthIntegrationTestWebAppFactory : IntegrationTestWebAppFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);

            builder.ConfigureTestServices(services =>
            {
                // Undo the TestScheme defaults; the app's own DefaultScheme (cookie-or-bearer) applies again.
                services.PostConfigure<AuthenticationOptions>(options =>
                {
                    options.DefaultAuthenticateScheme = null;
                    options.DefaultChallengeScheme = null;
                });
            });
        }
    }
}
