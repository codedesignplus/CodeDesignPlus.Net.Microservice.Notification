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
    /// Un aviso de plataforma no tiene tenant y no va por push.
    /// </summary>
    [Fact]
    public void ExpressionsFor_NoTenant_ReturnsNothing()
    {
        // Act
        var expressions = PushTags.ExpressionsFor(Audience.ForUsers([User]), Guid.Empty);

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
        var tagSet = PushTags.Compose(User, Tenant, [Roles(Tenant, AdministrationRole), Roles(OtherTenant, AccountantRole)]);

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
        var tagSet = PushTags.Compose(User, Tenant, [.. others, current]);

        // Assert
        Assert.Equal(PushTags.MaxTagsPerInstallation, tagSet.Tags.Count);
        Assert.Equal([$"u:{User}", $"t:{Tenant}", $"t:{Tenant}:r:{AdministrationRole}", $"t:{Tenant}:r:{AccountantRole}"], tagSet.Tags.Take(4));
        Assert.Equal(12, tagSet.DroppedTenants.Count);
    }

    [Fact]
    public void Compose_TenantWithoutRoles_AddsNoTags()
    {
        // Act
        var tagSet = PushTags.Compose(User, Tenant, [Roles(OtherTenant)]);

        // Assert
        Assert.Equal([$"u:{User}"], tagSet.Tags);
    }

    private static KeyValuePair<Guid, IReadOnlyCollection<string>> Roles(Guid tenant, params string[] roles) => new(tenant, roles);
}
