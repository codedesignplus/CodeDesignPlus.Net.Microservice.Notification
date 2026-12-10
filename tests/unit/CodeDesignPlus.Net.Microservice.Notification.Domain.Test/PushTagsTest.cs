using CodeDesignPlus.Net.Microservice.Notification.Domain.Constants;
using CodeDesignPlus.Net.Microservice.Notification.Domain.ValueObjects;

namespace CodeDesignPlus.Net.Microservice.Notification.Domain.Test;

/// <summary>
/// Cómo una audiencia se vuelve expresión de etiquetas, y cómo se arman las etiquetas de un teléfono (pendings/776).
/// </summary>
public class PushTagsTest
{
    private static readonly Guid Tenant = Guid.Parse("bb000000-0000-4000-8000-000000000002");
    private static readonly Guid OtherTenant = Guid.Parse("bb000000-0000-4000-8000-000000000003");
    private static readonly Guid User = Guid.Parse("cc000000-0000-4000-8000-000000000003");
    private const string AdministrationRole = "20000000-0000-0000-0000-000000000001";
    private const string AccountantRole = "20000000-0000-0000-0000-000000000004";
    private const string PlatformRole = "20000000-0000-0000-0000-000000000010";

    /// <summary>
    /// El proveedor admite 20 etiquetas en una expresión de solo <c>||</c>: 45 personas son tres envíos.
    /// </summary>
    [Fact]
    public void ExpressionsFor_FortyFiveUsers_SplitsIntoBatchesOfTwenty()
    {
        // Arrange
        var users = Enumerable.Range(1, 45).Select(x => Guid.Parse($"cc000000-0000-4000-8000-{x:D12}")).ToList();

        // Act
        var expressions = PushTags.ExpressionsFor(Audience.ForUsers(users), Tenant);

        // Assert
        Assert.Equal([20, 20, 5], expressions.Select(x => x.Split(" || ").Length));
        Assert.StartsWith($"u:{users[0]} || u:{users[1]}", expressions[0]);
    }

    [Fact]
    public void ExpressionsFor_Roles_QualifiesEachRoleWithTheTenant()
    {
        // Act
        var expressions = PushTags.ExpressionsFor(Audience.ForRoles([AdministrationRole, AccountantRole]), Tenant);

        // Assert
        Assert.Equal($"t:{Tenant}:r:{AdministrationRole} || t:{Tenant}:r:{AccountantRole}", Assert.Single(expressions));
    }

    [Fact]
    public void ExpressionsFor_TenantAudience_TargetsTheTenantTag()
    {
        // Act
        var expressions = PushTags.ExpressionsFor(Audience.ForTenant(), Tenant);

        // Assert
        Assert.Equal($"t:{Tenant}", Assert.Single(expressions));
    }

    /// <summary>
    /// Un aviso de plataforma a personas va a su teléfono aunque no tenga tenant (pendings/796).
    /// </summary>
    [Fact]
    public void ExpressionsFor_PlatformNoticeToUsers_TargetsTheUserTags()
    {
        // Act
        var expressions = PushTags.ExpressionsFor(Audience.ForUsers([User]), Guid.Empty);

        // Assert
        Assert.Equal($"u:{User}", Assert.Single(expressions));
    }

    /// <summary>
    /// Un aviso de plataforma a un rol va a la etiqueta de ese rol de plataforma, no a la de ningún tenant.
    /// </summary>
    [Fact]
    public void ExpressionsFor_PlatformNoticeToRoles_TargetsThePlatformRoleTags()
    {
        // Act
        var expressions = PushTags.ExpressionsFor(Audience.ForRoles([PlatformRole.ToUpperInvariant()]), Guid.Empty);

        // Assert
        Assert.Equal($"p:r:{PlatformRole}", Assert.Single(expressions));
    }

    /// <summary>
    /// Un aviso a todo el tenant sin tenant no tiene a quién llegar.
    /// </summary>
    [Fact]
    public void ExpressionsFor_TenantAudienceWithoutTenant_ReturnsNothing()
    {
        // Act
        var expressions = PushTags.ExpressionsFor(Audience.ForTenant(), Guid.Empty);

        // Assert
        Assert.Empty(expressions);
    }

    /// <summary>
    /// Un rol con caracteres que el proveedor no admite no tumba el envío a los demás.
    /// </summary>
    [Fact]
    public void ExpressionsFor_RoleWithInvalidCharacters_IsSkipped()
    {
        // Act
        var expressions = PushTags.ExpressionsFor(Audience.ForRoles(["Junta Directiva", AccountantRole]), Tenant);

        // Assert
        Assert.Equal($"t:{Tenant}:r:{AccountantRole}", Assert.Single(expressions));
    }

    /// <summary>
    /// El registro y el envío tienen que dar la misma etiqueta aunque el identificador del rol llegue en mayúsculas.
    /// </summary>
    [Fact]
    public void ForTenantRole_UppercaseRoleId_IsNormalized()
    {
        // Act
        var tag = PushTags.ForTenantRole(Tenant, AccountantRole.ToUpperInvariant());

        // Assert
        Assert.Equal($"t:{Tenant}:r:{AccountantRole}", tag);
    }

    [Fact]
    public void Compose_TwoTenants_TagsUserTenantsAndRoles()
    {
        // Act
        var tagSet = PushTags.Compose(User, Tenant, [], [Roles(Tenant, AdministrationRole), Roles(OtherTenant, AccountantRole)]);

        // Assert
        Assert.Equal([$"u:{User}", $"t:{Tenant}", $"t:{Tenant}:r:{AdministrationRole}", $"t:{OtherTenant}", $"t:{OtherTenant}:r:{AccountantRole}"], tagSet.Tags);
    }

    /// <summary>
    /// Con más tenants de los que caben en 60 etiquetas, entran la persona y el tenant de la petición aunque llegue el
    /// último, y el que no cabe se queda fuera entero.
    /// </summary>
    [Fact]
    public void Compose_MoreThanSixtyTags_KeepsUserAndCurrentTenantFirst()
    {
        // Arrange
        var others = Enumerable.Range(1, 40).Select(x => Roles(Guid.Parse($"ee000000-0000-4000-8000-{x:D12}"), AdministrationRole)).ToList();
        var current = Roles(Tenant, AdministrationRole, AccountantRole);

        // Act
        var tagSet = PushTags.Compose(User, Tenant, [], [.. others, current]);

        // Assert
        Assert.Equal(PushTags.MaxTagsPerInstallation, tagSet.Tags.Count);
        Assert.Equal([$"u:{User}", $"t:{Tenant}", $"t:{Tenant}:r:{AdministrationRole}", $"t:{Tenant}:r:{AccountantRole}"], tagSet.Tags.Take(4));
        Assert.Equal(12, tagSet.DroppedTenants.Count);
    }

    [Fact]
    public void Compose_TenantWithoutRoles_AddsNoTags()
    {
        // Act
        var tagSet = PushTags.Compose(User, Tenant, [], [Roles(OtherTenant)]);

        // Assert
        Assert.Equal([$"u:{User}"], tagSet.Tags);
    }

    /// <summary>
    /// Los roles de plataforma van justo después de la persona y antes de cualquier tenant.
    /// </summary>
    [Fact]
    public void Compose_PlatformRoles_GoRightAfterTheUser()
    {
        // Act
        var tagSet = PushTags.Compose(User, Tenant, [PlatformRole], [Roles(Tenant, AdministrationRole)]);

        // Assert
        Assert.Equal([$"u:{User}", $"p:r:{PlatformRole}", $"t:{Tenant}", $"t:{Tenant}:r:{AdministrationRole}"], tagSet.Tags);
    }

    /// <summary>
    /// Sin ningún tenant el teléfono queda con la persona y sus roles de plataforma.
    /// </summary>
    [Fact]
    public void Compose_NoTenants_TagsUserAndPlatformRoles()
    {
        // Act
        var tagSet = PushTags.Compose(User, Guid.Empty, [PlatformRole, PlatformRole.ToUpperInvariant()], []);

        // Assert
        Assert.Equal([$"u:{User}", $"p:r:{PlatformRole}"], tagSet.Tags);
    }

    /// <summary>
    /// Los roles de plataforma cuentan para el tope de 60: un tenant que ya no cabe se queda fuera entero.
    /// </summary>
    [Fact]
    public void Compose_PlatformRolesNearTheLimit_DropsTheTenantThatNoLongerFits()
    {
        // Arrange
        var platformRoles = Enumerable.Range(1, 58).Select(x => $"20000000-0000-0000-0000-{x:D12}").ToList();

        // Act
        var tagSet = PushTags.Compose(User, Tenant, platformRoles, [Roles(Tenant, AdministrationRole, AccountantRole)]);

        // Assert
        Assert.Equal((59, Tenant), (tagSet.Tags.Count, Assert.Single(tagSet.DroppedTenants)));
    }

    private static KeyValuePair<Guid, IReadOnlyCollection<string>> Roles(Guid tenant, params string[] roles) => new(tenant, roles);

    /// <summary>
    /// Un rol con el prefijo de operación en un aviso sin tenant va a su audiencia de operación, no a un rol de
    /// plataforma (pendings/796).
    /// </summary>
    [Fact]
    public void ExpressionsFor_PlatformNoticeToOperatorRole_TargetsTheOperatorTag()
    {
        // Act
        var expressions = PushTags.ExpressionsFor(Audience.ForRoles(["op:HelpDesk"]), Guid.Empty);

        // Assert
        Assert.Equal("op:HelpDesk", Assert.Single(expressions));
    }

    [Fact]
    public void ExpressionsFor_PlatformNoticeToOperatorAndPlatformRoles_TargetsBoth()
    {
        // Act
        var expressions = PushTags.ExpressionsFor(Audience.ForRoles(["op:HelpDesk", PlatformRole]), Guid.Empty);

        // Assert
        Assert.Equal($"op:HelpDesk || p:r:{PlatformRole}", Assert.Single(expressions));
    }

    /// <summary>
    /// Una audiencia de operación no pertenece a ningún tenant: con tenant no se vuelve etiqueta.
    /// </summary>
    [Fact]
    public void ExpressionsFor_TenantNoticeToOperatorRole_ReturnsNothing()
    {
        // Act
        var expressions = PushTags.ExpressionsFor(Audience.ForRoles(["op:HelpDesk"]), Tenant);

        // Assert
        Assert.Empty(expressions);
    }

    [Fact]
    public void ExpressionsFor_BareOperatorPrefix_IsTreatedAsPlatformRole()
    {
        // Act
        var expressions = PushTags.ExpressionsFor(Audience.ForRoles(["op:"]), Guid.Empty);

        // Assert
        Assert.Equal("p:r:op:", Assert.Single(expressions));
    }

    [Fact]
    public void ComposeOperator_Roles_TagsUserAndOperatorRolesOnly()
    {
        // Act
        var tagSet = PushTags.ComposeOperator(User, ["HelpDesk", "HelpDesk", "Billing"]);

        // Assert
        Assert.Equal([$"u:{User}", "op:HelpDesk", "op:Billing"], tagSet.Tags);
    }

    [Fact]
    public void ComposeOperator_RoleWithInvalidCharacters_IsSkipped()
    {
        // Act
        var tagSet = PushTags.ComposeOperator(User, ["Help Desk"]);

        // Assert
        Assert.Equal([$"u:{User}"], tagSet.Tags);
    }
}
