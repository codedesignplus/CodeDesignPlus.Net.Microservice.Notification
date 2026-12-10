using CodeDesignPlus.Net.Microservice.Notification.Infrastructure.Options;

namespace CodeDesignPlus.Net.Microservice.Notification.Infrastructure.Test.Options;

/// <summary>
/// The operator token is configured entirely in the deployment; enabled with a gap, the service does not start.
/// </summary>
public class OperatorAuthenticationOptionsTest
{
    [Fact]
    public void Validate_Disabled_HasNoErrors()
    {
        // Act
        var errors = new OperatorAuthenticationOptions().Validate();

        // Assert
        Assert.Empty(errors);
    }

    [Fact]
    public void Validate_Complete_HasNoErrors()
    {
        // Act
        var errors = Complete().Validate();

        // Assert
        Assert.Empty(errors);
    }

    [Fact]
    public void Validate_EnabledWithoutAudienceRoles_Fails()
    {
        // Arrange
        var options = Complete();

        options.AudienceRoles = [];

        // Act
        var errors = options.Validate();

        // Assert
        Assert.Contains(errors, x => x.MemberNames.Contains(nameof(OperatorAuthenticationOptions.AudienceRoles)));
    }

    [Fact]
    public void Validate_RoleThatIsNotAValidTag_Fails()
    {
        // Arrange
        var options = Complete();

        options.AudienceRoles = ["Help Desk"];

        // Act
        var errors = options.Validate();

        // Assert
        Assert.Contains(errors, x => x.MemberNames.Contains(nameof(OperatorAuthenticationOptions.AudienceRoles)));
    }

    [Fact]
    public void Validate_EnabledWithoutIssuers_Fails()
    {
        // Arrange
        var options = Complete();

        options.ValidIssuers = [];

        // Act
        var errors = options.Validate();

        // Assert
        Assert.Contains(errors, x => x.MemberNames.Contains(nameof(OperatorAuthenticationOptions.ValidIssuers)));
    }

    [Fact]
    public void Validate_RequiredScopesWithoutScopeClaim_Fails()
    {
        // Arrange
        var options = Complete();

        options.ScopeClaim = null;

        // Act
        var errors = options.Validate();

        // Assert
        Assert.Contains(errors, x => x.MemberNames.Contains(nameof(OperatorAuthenticationOptions.ScopeClaim)));
    }

    private static OperatorAuthenticationOptions Complete() => new()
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
}
