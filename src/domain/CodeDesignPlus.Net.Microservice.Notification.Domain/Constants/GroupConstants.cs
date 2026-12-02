namespace CodeDesignPlus.Net.Microservice.Notification.Domain.Constants;

public static class GroupConstants
{
    public const string TenantGroupPrefix = "Tenant";

    /// <summary>
    /// Prefijo de los grupos de rol dentro de un tenant: <c>Tenant:{tenant}:Role:{role}</c>.
    /// </summary>
    /// <remarks>
    /// Es un prefijo reservado: a esos grupos solo une conexiones el servidor, con los roles que el directorio dice
    /// que la persona tiene en el tenant. Un cliente que pudiera entrar por su cuenta recibiría lo dirigido a un rol
    /// que no tiene.
    /// </remarks>
    public const string RoleGroupPrefix = "Role";

    public static string BuildTenantGroupName(Guid tenant, string groupName)
        => $"{TenantGroupPrefix}:{tenant}:{groupName}";

    /// <summary>
    /// El grupo de quienes tienen un rol en un tenant.
    /// </summary>
    /// <remarks>
    /// Lo usan los dos extremos, quien emite a un rol y el hub al unir la conexión, para que el nombre no pueda
    /// diferir: SignalR distingue mayúsculas en los nombres de grupo, y un grupo al que nadie está unido no da error.
    /// Por eso un rol que es un identificador se normaliza, igual que en <see cref="PushTags.ForTenantRole"/>.
    /// </remarks>
    /// <param name="tenant">El tenant.</param>
    /// <param name="role">El rol, tal como lo guarda la audiencia y lo devuelve el directorio de roles.</param>
    /// <returns>El nombre <c>Tenant:{tenant}:Role:{role}</c>.</returns>
    public static string BuildRoleGroupName(Guid tenant, string role)
        => BuildTenantGroupName(tenant, $"{RoleGroupPrefix}:{(Guid.TryParse(role, out var id) ? id.ToString() : role)}");

    /// <summary>
    /// Si el nombre que pide un cliente cae en un prefijo reservado al servidor.
    /// </summary>
    /// <remarks>
    /// Se compara sin espacios alrededor y sin distinguir mayúsculas: se rechaza de más antes que dejar pasar una
    /// variante del prefijo.
    /// </remarks>
    /// <param name="groupName">El nombre sin calificar, como llega del cliente.</param>
    /// <returns><c>true</c> si el cliente no puede unirse ni salir de ese grupo por su cuenta.</returns>
    public static bool IsReservedGroupName(string? groupName)
        => groupName is not null && groupName.Trim().StartsWith($"{RoleGroupPrefix}:", StringComparison.OrdinalIgnoreCase);
}
