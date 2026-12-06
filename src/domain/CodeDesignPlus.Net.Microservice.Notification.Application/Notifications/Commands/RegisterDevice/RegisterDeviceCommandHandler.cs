using CodeDesignPlus.Net.Microservice.Notification.Domain.Constants;
using CodeDesignPlus.Net.Microservice.Notification.Domain.Services;

namespace CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.RegisterDevice;

/// <summary>
/// Manejador de <see cref="RegisterDeviceCommand"/>.
/// </summary>
/// <remarks>
/// Los roles salen del <see cref="IRoleDirectory"/> por cada tenant, igual que en la bandeja, y no del claim de roles
/// del token, que no sabe de tenants. Un tenant donde la persona no tiene ningún rol se descarta: así nadie se suscribe
/// a los avisos de un tenant ajeno con solo poner su identificador en la lista.
/// <para>
/// Las etiquetas quedan como estaban al registrar. Si un rol cambia, se ponen al día la siguiente vez que el teléfono
/// se registra (al iniciar sesión, al cambiar de tenant o al renovarse el token).
/// </para>
/// </remarks>
public class RegisterDeviceCommandHandler(IPushGateway pushGateway, IRoleDirectory roleDirectory, IUserContext user, ILogger<RegisterDeviceCommandHandler> logger) : ICommandHandler<RegisterDeviceCommand>
{
    /// <summary>
    /// Calcula las etiquetas de la persona y crea o reemplaza la instalación.
    /// </summary>
    public async ValueTask<Unit> Handle(RegisterDeviceCommand request, CancellationToken cancellationToken)
    {
        if (!pushGateway.IsEnabled)
        {
            return Unit.Value;
        }

        var rolesByTenant = new List<KeyValuePair<Guid, IReadOnlyCollection<string>>>();

        foreach (var tenant in request.Tenants.Where(x => x != Guid.Empty).Distinct())
        {
            var roles = await roleDirectory.GetRolesAsync(user.IdUser, tenant, cancellationToken);

            if (roles.Length == 0)
            {
                logger.LogWarning("Tenant {Tenant} discarded from the push installation {InstallationId}: user {UserId} has no role in it", tenant, request.InstallationId, user.IdUser);

                continue;
            }

            rolesByTenant.Add(new(tenant, roles));
        }

        var tagSet = PushTags.Compose(user.IdUser, user.Tenant, rolesByTenant);

        if (tagSet.DroppedTenants.Count > 0)
        {
            logger.LogWarning("Push installation {InstallationId} of user {UserId} reached {MaxTags} tags; tenants left out: {DroppedTenants}", request.InstallationId, user.IdUser, PushTags.MaxTagsPerInstallation, tagSet.DroppedTenants);
        }

        await pushGateway.UpsertInstallationAsync(new(request.InstallationId.ToString(), request.Platform, request.PushChannel, tagSet.Tags), cancellationToken);

        logger.LogInformation("Push installation {InstallationId} registered for user {UserId} with {TagCount} tags", request.InstallationId, user.IdUser, tagSet.Tags.Count);

        return Unit.Value;
    }
}
