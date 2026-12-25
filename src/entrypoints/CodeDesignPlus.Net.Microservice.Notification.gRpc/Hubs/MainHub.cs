using CodeDesignPlus.Net.Microservice.Notification.Domain.Constants;
using CodeDesignPlus.Net.Security.Abstractions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace CodeDesignPlus.Net.Microservice.Notification.gRpc.Hubs;

[Authorize]
public class MainHub(IUserContext context, IRoleDirectory roleDirectory, ILogger<MainHub> logger) : Hub
{
    public override async Task OnConnectedAsync()
    {
        logger.LogInformation("Client connected: {ConnectionId} | User Id: {UserId} | Tenant Id: {TenantId}", Context.ConnectionId, context.IdUser, context.Tenant);

        if (context.Tenant != Guid.Empty)
        {
            logger.LogInformation("Adding connection {ConnectionId} to tenant group {TenantGroup}", Context.ConnectionId, context.Tenant);

            await Groups.AddToGroupAsync(Context.ConnectionId, $"{GroupConstants.TenantGroupPrefix}:{context.Tenant}");
        }

        // Sin tenant también: fuera de todo tenant el directorio devuelve solo los roles de plataforma, y así lo dirigido
        // a un rol de plataforma llega en vivo a quien lo tiene (pendings/796). Quien no tiene ninguno no entra a nada.
        await JoinRoleGroupsAsync();

        await base.OnConnectedAsync();
    }

    /// <summary>
    /// Une la conexion al grupo de cada rol que la persona tiene en el tenant, o a los de sus roles de plataforma si la
    /// conexion no trae tenant.
    /// </summary>
    /// <remarks>
    /// Lo dirigido a un rol se emite a <c>Tenant:{tenant}:Role:{role}</c>, y nadie estaba en ese grupo: el aviso
    /// quedaba en la bandeja pero no llegaba en vivo. Un cliente no puede unirse por su cuenta (el prefijo esta
    /// reservado), asi que la unica entrada es esta, con los roles que dice el directorio.
    /// <para>
    /// Los roles salen del <see cref="IRoleDirectory"/> y no del claim del token, que trae los grupos de todo el
    /// directorio sin saber de tenants. Se resuelven al conectar: un cambio de rol se ve en la siguiente conexion.
    /// </para>
    /// <para>
    /// Si el directorio falla, la conexion sigue. Perder lo en vivo de un rol es tolerable, porque lo durable sigue
    /// en la bandeja; tumbar la conexion dejaria a la persona tambien sin lo suyo y sin lo del tenant.
    /// </para>
    /// </remarks>
    private async Task JoinRoleGroupsAsync()
    {
        if (context.IdUser == Guid.Empty)
        {
            return;
        }

        try
        {
            var roles = await roleDirectory.GetRolesAsync(context.IdUser, context.Tenant, Context.ConnectionAborted);

            var groups = roles
                .Where(role => !string.IsNullOrWhiteSpace(role))
                .Select(role => GroupConstants.BuildRoleGroupName(context.Tenant, role))
                .Distinct()
                .ToList();

            foreach (var group in groups)
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, group, Context.ConnectionAborted);
            }

            logger.LogInformation("Connection {ConnectionId} joined {RoleGroupCount} role groups of tenant {TenantId}", Context.ConnectionId, groups.Count, context.Tenant);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Role groups could not be joined for user {UserId} in tenant {TenantId}; the connection {ConnectionId} continues without them", context.IdUser, context.Tenant, Context.ConnectionId);
        }
    }

    /// <summary>
    /// Rechaza los nombres de grupo que solo el servidor puede asignar.
    /// </summary>
    /// <remarks>
    /// Sin esto cualquier cliente autenticado se unia a <c>Role:{id}</c> y recibia lo dirigido a un rol que no tiene.
    /// </remarks>
    private void EnsureGroupIsNotReserved(string groupName)
    {
        if (!GroupConstants.IsReservedGroupName(groupName))
        {
            return;
        }

        logger.LogWarning("Connection {ConnectionId} of user {UserId} asked for the reserved group {Group}", Context.ConnectionId, context.IdUser, groupName);

        throw new HubException($"The group prefix '{GroupConstants.RoleGroupPrefix}:' is reserved: only the server adds connections to role groups.");
    }

    public async Task JoinGroup(string groupName)
    {
        EnsureGroupIsNotReserved(groupName);

        var group = GroupConstants.BuildTenantGroupName(context.Tenant, groupName);
        logger.LogWarning("Added connection id {ConnectionId} to Group {Group}", Context.ConnectionId, group);

        await Groups.AddToGroupAsync(Context.ConnectionId, group);
    }

    public async Task LeaveGroup(string groupName)
    {
        EnsureGroupIsNotReserved(groupName);

        var group = GroupConstants.BuildTenantGroupName(context.Tenant, groupName);
        logger.LogWarning("Removed connection id {ConnectionId} to Group {Group}", Context.ConnectionId, group);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, group);
    }
}