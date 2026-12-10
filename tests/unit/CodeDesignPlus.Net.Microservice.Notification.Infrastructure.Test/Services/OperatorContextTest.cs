using System.Security.Claims;
using CodeDesignPlus.Net.Microservice.Notification.Infrastructure.Options;
using CodeDesignPlus.Net.Microservice.Notification.Infrastructure.Services;
using Microsoft.AspNetCore.Http;

namespace CodeDesignPlus.Net.Microservice.Notification.Infrastructure.Test.Services;

/// <summary>
/// Who entered with the operator token, read from the identity its scheme leaves (pendings/796).
/// </summary>
public class OperatorContextTest
{
    private static readonly Guid OperatorId = Guid.Parse("dd000000-0000-4000-8000-000000000005");

    private static readonly OperatorAuthenticationOptions Options = new()
    {
        Enable = true,
        Authority = "https://login.example.com/tenant/v2.0",
        ValidIssuers = ["https://login.example.com/tenant/v2.0"],
        ValidAudiences = ["api://ops"],
        RequiredScopes = ["access_as_helpdesk"],
        AudienceRoles = ["HelpDesk"],
        UserIdClaim = "oid",
        RoleClaim = "roles",
        ScopeClaim = "scp"
    };

    [Fact]
    public void IsOperator_OperatorIdentity_IsTrue()
    {
        // Act
        var context = Build(OperatorAuthenticationOptions.Scheme);

        // Assert
        Assert.True(context.IsOperator);
    }

    /// <summary>
    /// The platform token leaves another identity type: it never counts as an operator, whatever claims it carries.
    /// </summary>
    [Fact]
    public void IsOperator_PlatformIdentityWithTheSameClaims_IsFalse()
    {
        // Act
        var context = Build("AuthenticationTypes.Federation");

        // Assert
        Assert.False(context.IsOperator);
    }

    [Fact]
    public void IsOperator_Disabled_IsFalse()
    {
        // Act
        var context = Build(OperatorAuthenticationOptions.Scheme, options: new OperatorAuthenticationOptions { Enable = false });

        // Assert
        Assert.False(context.IsOperator);
    }

    [Fact]
    public void UserId_OperatorIdentity_ReadsTheConfiguredClaim()
    {
        // Act
        var context = Build(OperatorAuthenticationOptions.Scheme);

        // Assert
        Assert.Equal(OperatorId, context.UserId);
    }

    [Fact]
    public void Roles_OperatorIdentity_KeepsOnlyTheConfiguredRoles()
    {
        // Act
        var context = Build(OperatorAuthenticationOptions.Scheme, roles: ["HelpDesk", "Reader", "helpdesk"]);

        // Assert
        Assert.Equal(["HelpDesk"], context.Roles);
    }

    [Fact]
    public void HasRequiredScope_ScopeAmongOthers_IsTrue()
    {
        // Act
        var context = Build(OperatorAuthenticationOptions.Scheme, scope: "openid access_as_helpdesk");

        // Assert
        Assert.True(context.HasRequiredScope);
    }

    [Fact]
    public void HasRequiredScope_OtherScope_IsFalse()
    {
        // Act
        var context = Build(OperatorAuthenticationOptions.Scheme, scope: "User.Read");

        // Assert
        Assert.False(context.HasRequiredScope);
    }

    private static OperatorContext Build(string authenticationType, string[]? roles = null, string scope = "access_as_helpdesk", OperatorAuthenticationOptions? options = null)
    {
        var claims = new List<Claim> { new("oid", OperatorId.ToString()), new("scp", scope) };

        claims.AddRange((roles ?? ["HelpDesk"]).Select(x => new Claim("roles", x)));

        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType)) };

        return new OperatorContext(new HttpContextAccessor { HttpContext = http }, Microsoft.Extensions.Options.Options.Create(options ?? Options));
    }
}
