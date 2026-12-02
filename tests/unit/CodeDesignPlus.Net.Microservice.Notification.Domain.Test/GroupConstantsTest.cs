using CodeDesignPlus.Net.Microservice.Notification.Domain.Constants;

namespace CodeDesignPlus.Net.Microservice.Notification.Domain.Test;

/// <summary>
/// Los nombres de grupo del hub: el de rol lo construyen igual quien emite y quien une, y su prefijo está reservado.
/// </summary>
public class GroupConstantsTest
{
    private static readonly Guid Tenant = Guid.Parse("bb000000-0000-4000-8000-000000000002");

    [Fact]
    public void BuildRoleGroupName_RoleIdentifier_IsQualifiedWithTenantAndRolePrefix()
    {
        // Arrange
        var role = "20000000-0000-4000-8000-00000000000a";

        // Act
        var group = GroupConstants.BuildRoleGroupName(Tenant, role);

        // Assert
        Assert.Equal($"Tenant:{Tenant}:Role:{role}", group);
    }

    [Fact]
    public void BuildRoleGroupName_SameIdentifierInDifferentCase_GivesTheSameGroup()
    {
        // Arrange
        var role = "20000000-0000-4000-8000-00000000000a";

        // Act
        var lower = GroupConstants.BuildRoleGroupName(Tenant, role);
        var upper = GroupConstants.BuildRoleGroupName(Tenant, role.ToUpperInvariant());

        // Assert
        Assert.Equal(lower, upper);
    }

    [Fact]
    public void BuildRoleGroupName_RoleThatIsNotAnIdentifier_IsKeptAsIs()
    {
        // Act
        var group = GroupConstants.BuildRoleGroupName(Tenant, "Reviewer");

        // Assert
        Assert.Equal($"Tenant:{Tenant}:Role:Reviewer", group);
    }

    [Theory]
    [InlineData("Role:anything", true)]
    [InlineData("role:anything", true)]
    [InlineData("  ROLE:anything ", true)]
    [InlineData("Role:", true)]
    [InlineData("Role", false)]
    [InlineData("roles-board", false)]
    [InlineData("assembly-42", false)]
    [InlineData("board:Role:anything", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsReservedGroupName_GroupName_TellsWhetherOnlyTheServerMayAssignIt(string? groupName, bool expected)
    {
        // Act
        var reserved = GroupConstants.IsReservedGroupName(groupName);

        // Assert
        Assert.Equal(expected, reserved);
    }
}
