using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.RegisterDevice;
using CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.UnregisterDevice;
using CodeDesignPlus.Net.Microservice.Notification.Infrastructure.Extensions;
using CodeDesignPlus.Net.Microservice.Notification.Rest.Controllers;
using CodeDesignPlus.Net.Microservice.Notification.Rest.Security;
using CodeDesignPlus.Net.Security.Extensions;
using Mediator;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Moq;

namespace CodeDesignPlus.Net.Microservice.Notification.Rest.Test.Security;

/// <summary>
/// The operator token registers and unregisters the phone and nothing else, while the platform token keeps working as
/// before (pendings/796). Each case runs with the operator on its own issuer and on the issuer of the platform, where
/// only the audience tells the two tokens apart. Runs the real security pipeline of the SDK and the real controller,
/// with the mediator mocked.
/// </summary>
public abstract class OperatorAuthenticationTest(string operatorIssuer) : IAsyncLifetime
{
    protected const string PlatformIssuer = "https://platform.example.com/tenant/v2.0";
    private const string PlatformAudience = "aaaaaaaa-0000-4000-8000-000000000001";
    private const string OperatorAudience = "bbbbbbbb-0000-4000-8000-000000000002";
    private const string OperatorScope = "access_as_helpdesk";
    private const string OperatorRole = "HelpDesk";
    private const string DevicePath = "/api/Notification/devices/ff000000-0000-4000-8000-000000000001";
    private const string DeviceBody = """{ "platform": "fcmv1", "pushChannel": "fcm-token", "tenants": [] }""";

    private static readonly SymmetricSecurityKey SigningKey = new(Encoding.UTF8.GetBytes("a-test-signing-key-that-is-long-enough-for-hs256"));

    private readonly Mock<IMediator> mediator = new();
    private WebApplication app = null!;
    private HttpClient client = null!;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();

        builder.WebHost.UseTestServer();

        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Security:ClientId"] = PlatformAudience,
            ["Security:ValidIssuer"] = PlatformIssuer,
            ["Security:ValidAudiences:0"] = PlatformAudience,
            ["Security:ValidateAudience"] = "true",
            ["Security:ValidateIssuer"] = "true",
            ["Security:ValidateLifetime"] = "true",
            ["Security:RequireHttpsMetadata"] = "false",
            ["OperatorAuthentication:Enable"] = "true",
            ["OperatorAuthentication:Authority"] = operatorIssuer,
            ["OperatorAuthentication:ValidIssuers:0"] = operatorIssuer,
            ["OperatorAuthentication:ValidAudiences:0"] = OperatorAudience,
            ["OperatorAuthentication:RequiredScopes:0"] = OperatorScope,
            ["OperatorAuthentication:AudienceRoles:0"] = OperatorRole,
            ["OperatorAuthentication:UserIdClaim"] = "oid",
            ["OperatorAuthentication:RoleClaim"] = "roles",
            ["OperatorAuthentication:ScopeClaim"] = "scp",
        });

        builder.Services.AddControllers().AddApplicationPart(typeof(NotificationController).Assembly).AddNewtonsoftJson();
        builder.Services.AddSingleton(mediator.Object);
        // The tenant context of the SDK reads the tenant of a request without X-Tenant from the event context: empty here.
        builder.Services.AddSingleton(new Mock<CodeDesignPlus.Net.Core.Abstractions.IEventContext>().Object);
        builder.Services.AddSecurity(builder.Configuration);
        builder.Services.AddOperatorContext(builder.Configuration);
        builder.Services.AddOperatorAuthentication(builder.Configuration, x =>
        {
            // The keys come from the authority in production; here they are fixed so no metadata is fetched.
            x.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(new OpenIdConnectConfiguration { Issuer = operatorIssuer });
            x.TokenValidationParameters.IssuerSigningKey = SigningKey;
        });
        builder.Services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, x => x.TokenValidationParameters.IssuerSigningKey = SigningKey);

        app = builder.Build();

        app.UseAuth();
        app.MapControllers().RequireAuthorization();

        await app.StartAsync();

        client = app.GetTestClient();
    }

    public async Task DisposeAsync()
    {
        client.Dispose();

        await app.DisposeAsync();
    }

    [Fact]
    public async Task RegisterDevice_OperatorToken_IsAccepted()
    {
        // Act
        var response = await SendAsync(HttpMethod.Put, DevicePath, OperatorToken());

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task RegisterDevice_OperatorToken_ReachesTheCommand()
    {
        // Act
        await SendAsync(HttpMethod.Put, DevicePath, OperatorToken());

        // Assert
        mediator.Verify(x => x.Send(It.IsAny<RegisterDeviceCommand>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UnregisterDevice_OperatorToken_IsAccepted()
    {
        // Act
        var response = await SendAsync(HttpMethod.Delete, DevicePath, OperatorToken());

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    /// <summary>
    /// The inbox belongs to a platform user: the operator token has no tenant and no platform role to read it with.
    /// </summary>
    [Fact]
    public async Task GetInbox_OperatorToken_IsForbidden()
    {
        // Act
        var response = await SendAsync(HttpMethod.Get, "/api/Notification", OperatorToken());

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RegisterDevice_OperatorWithoutConfiguredRole_IsForbidden()
    {
        // Act
        var response = await SendAsync(HttpMethod.Put, DevicePath, OperatorToken(roles: ["Reader"]));

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RegisterDevice_OperatorWithoutRequiredScope_IsForbidden()
    {
        // Act
        var response = await SendAsync(HttpMethod.Put, DevicePath, OperatorToken(scope: "User.Read"));

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task RegisterDevice_ExpiredOperatorToken_IsUnauthorized()
    {
        // Act
        var response = await SendAsync(HttpMethod.Put, DevicePath, OperatorToken(expires: DateTime.UtcNow.AddMinutes(-10)));

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>
    /// A token issued for another API opens neither the operator routes nor the ones of the users.
    /// </summary>
    [Theory]
    [InlineData("PUT", DevicePath)]
    [InlineData("GET", "/api/Notification")]
    public async Task Endpoints_TokenForAnotherAudience_AreUnauthorized(string method, string path)
    {
        // Act
        var response = await SendAsync(HttpMethod.Parse(method), path, OperatorToken(audience: "cccccccc-0000-4000-8000-000000000003"));

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetInbox_PlatformToken_IsServed()
    {
        // Act
        var response = await SendAsync(HttpMethod.Get, "/api/Notification", PlatformToken());

        // Assert
        Assert.True(response.IsSuccessStatusCode, $"Status {(int)response.StatusCode}");
    }

    /// <summary>
    /// The scope and the role of the operator on a platform token do not turn the user into an operator.
    /// </summary>
    [Fact]
    public async Task GetInbox_PlatformTokenWithOperatorClaims_IsServed()
    {
        // Act
        var response = await SendAsync(HttpMethod.Get, "/api/Notification", OperatorToken(audience: PlatformAudience, issuer: PlatformIssuer));

        // Assert
        Assert.True(response.IsSuccessStatusCode, $"Status {(int)response.StatusCode}");
    }

    [Fact]
    public async Task RegisterDevice_PlatformToken_IsAccepted()
    {
        // Act
        var response = await SendAsync(HttpMethod.Put, DevicePath, PlatformToken());

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task GetInbox_WithoutToken_IsUnauthorized()
    {
        // Act
        var response = await SendAsync(HttpMethod.Get, "/api/Notification", null);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>
    /// A token signed by someone else but claiming the operator issuer is validated by the operator scheme, and fails.
    /// </summary>
    [Fact]
    public async Task RegisterDevice_OperatorIssuerWithForeignSignature_IsUnauthorized()
    {
        // Arrange
        var foreignKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("another-signing-key-that-is-long-enough-for-hs256"));

        // Act
        var response = await SendAsync(HttpMethod.Put, DevicePath, OperatorToken(key: foreignKey));

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? token)
    {
        using var request = new HttpRequestMessage(method, path);

        if (method == HttpMethod.Put)
        {
            request.Content = new StringContent(DeviceBody, Encoding.UTF8, "application/json");
        }

        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await client.SendAsync(request);
    }

    private string OperatorToken(string[]? roles = null, string scope = OperatorScope, string audience = OperatorAudience, DateTime? expires = null, SecurityKey? key = null, string? issuer = null)
    {
        var claims = new Dictionary<string, object>
        {
            ["oid"] = "dd000000-0000-4000-8000-000000000005",
            ["scp"] = scope,
            ["roles"] = roles ?? [OperatorRole],
            ["email"] = "agent@example.com"
        };

        return CreateToken(issuer ?? operatorIssuer, audience, claims, expires, key);
    }

    private static string PlatformToken()
    {
        var claims = new Dictionary<string, object>
        {
            ["oid"] = "ee000000-0000-4000-8000-000000000006",
            ["userId"] = "cc000000-0000-4000-8000-000000000003"
        };

        return CreateToken(PlatformIssuer, PlatformAudience, claims, null, null);
    }

    private static string CreateToken(string issuer, string audience, Dictionary<string, object> claims, DateTime? expires, SecurityKey? key)
    {
        var expiresAt = expires ?? DateTime.UtcNow.AddMinutes(30);

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            Claims = claims,
            NotBefore = expiresAt.AddHours(-1),
            IssuedAt = expiresAt.AddHours(-1),
            Expires = expiresAt,
            SigningCredentials = new SigningCredentials(key ?? SigningKey, SecurityAlgorithms.HmacSha256)
        });
    }
}

/// <summary>
/// The operator comes from its own identity provider.
/// </summary>
public class SeparateIssuerOperatorAuthenticationTest() : OperatorAuthenticationTest("https://login.example.com/operators/v2.0");

/// <summary>
/// The operator comes from the identity provider of the platform: same issuer and same keys, another audience.
/// </summary>
public class SharedIssuerOperatorAuthenticationTest() : OperatorAuthenticationTest(PlatformIssuer);
