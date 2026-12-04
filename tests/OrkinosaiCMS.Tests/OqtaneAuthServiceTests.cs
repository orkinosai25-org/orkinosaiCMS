using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using Moq;
using OrkinosaiCMS.Core.Interfaces.Services;
using OrkinosaiCMS.Web.Services;

namespace OrkinosaiCMS.Tests;

[CollectionDefinition("Oqtane environment", DisableParallelization = true)]
public class OqtaneEnvironmentCollection
{
}

[Collection("Oqtane environment")]
public class OqtaneAuthServiceTests
{
    [Theory]
    [InlineData(null, false, "admin", false, null)]
    [InlineData("", false, "admin", false, null)]
    [InlineData("  ", false, "admin", false, null)]
    [InlineData("configured", false, "admin", false, null)]
    [InlineData("configured", true, "", false, null)]
    [InlineData("configured", true, "  ", false, null)]
    [InlineData("configured", true, "admin", true, "Administrator")]
    [InlineData("configured", true, "user", true, "User")]
    public async Task AuthenticateAsync_RequiresConfiguredSecret(
        string? configuration, bool correctSecret, string username, bool expected, string? role)
    {
        var originalSecret = Environment.GetEnvironmentVariable("CMS_AUTH_SECRET");
        var secret = configuration == "configured" ? Guid.NewGuid().ToString() : configuration;
        try
        {
            Environment.SetEnvironmentVariable("CMS_AUTH_SECRET", secret);
            var jwt = new Mock<IJwtTokenService>();
            jwt.Setup(service => service.GenerateToken(
                    It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                .Returns("token");
            var storage = new ProtectedSessionStorage(
                Mock.Of<IJSRuntime>(), new EphemeralDataProtectionProvider());
            var provider = new CustomAuthenticationStateProvider(
                storage, Mock.Of<IUserService>(), jwt.Object,
                NullLogger<CustomAuthenticationStateProvider>.Instance);
            var service = new OqtaneAuthService(
                NullLogger<OqtaneAuthService>.Instance, provider, jwt.Object);

            var suppliedSecret = correctSecret ? secret! : Guid.NewGuid().ToString();
            var result = await service.AuthenticateAsync(username, suppliedSecret);

            Assert.Equal(expected, result);
            var session = await service.GetCurrentOqtaneUserAsync();
            Assert.Equal(role, session?.Role);
            jwt.Verify(token => token.GenerateToken(
                It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()),
                expected ? Times.Once() : Times.Never());
        }
        finally
        {
            Environment.SetEnvironmentVariable("CMS_AUTH_SECRET", originalSecret);
        }
    }
}
