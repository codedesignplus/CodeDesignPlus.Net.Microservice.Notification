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
/// Los roles de plataforma (los que no cuelgan de ningún tenant, como el de quien opera la plataforma) se piden al mismo
/// directorio sin tenant: fuera de todo tenant los roles efectivos son solo los de plataforma. Van como <c>p:r:</c> y
/// hacen que el teléfono reciba los avisos de plataforma aunque no tenga ningún tenant (pendings/796).
/// </para>
/// <para>
/// Con el token de operación (<see cref="IOperatorContext"/>, pendings/796) no hay tenants ni roles del directorio: el
/// teléfono lleva <c>u:</c> con el identificador de la persona en ese proveedor y un <c>op:</c> por cada rol de
/// aplicación admitido. Los tenants de la petición se ignoran.
/// </para>
/// <para>
/// Las etiquetas quedan como estaban al registrar. Si un rol cambia, se ponen al día la siguiente vez que el teléfono
/// se registra (al iniciar sesión, al cambiar de tenant o al renovarse el token).
/// </para>
/// </remarks>
public class RegisterDeviceCommandHandler(IPushGateway pushGateway, IRoleDirectory roleDirectory, IUserContext user, IOperatorContext operatorContext, ILogger<RegisterDeviceCommandHandler> logger) : ICommandHandler<RegisterDeviceCommand>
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

        if (operatorContext.IsOperator)
        {
            return await RegisterOperatorAsync(request, cancellationToken);
        }

        var platformRoles = await roleDirectory.GetRolesAsync(user.IdUser, Guid.Empty, cancellationToken);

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

        var tagSet = PushTags.Compose(user.IdUser, user.Tenant, platformRoles, rolesByTenant);

        if (tagSet.DroppedTenants.Count > 0)
        {
            logger.LogWarning("Push installation {InstallationId} of user {UserId} reached {MaxTags} tags; tenants left out: {DroppedTenants}", request.InstallationId, user.IdUser, PushTags.MaxTagsPerInstallation, tagSet.DroppedTenants);
        }

        await pushGateway.UpsertInstallationAsync(new(request.InstallationId.ToString(), request.Platform, request.PushChannel, tagSet.Tags), cancellationToken);

        logger.LogInformation("Push installation {InstallationId} registered for user {UserId} with {TagCount} tags", request.InstallationId, user.IdUser, tagSet.Tags.Count);

        return Unit.Value;
    }

    /// <summary>
    /// Registra el teléfono de quien entró con el token de operación.
    /// </summary>
    /// <remarks>
    /// La autorización ya exige el identificador y algún rol admitido; se comprueba otra vez porque una instalación sin
    /// persona quedaría con la etiqueta <c>u:</c> de nadie.
    /// </remarks>
    private async ValueTask<Unit> RegisterOperatorAsync(RegisterDeviceCommand request, CancellationToken cancellationToken)
    {
        var userId = operatorContext.UserId;

        ApplicationGuard.GuidIsEmpty(userId, Errors.OperatorWithoutIdentifier);

        var tagSet = PushTags.ComposeOperator(userId, operatorContext.Roles);

        await pushGateway.UpsertInstallationAsync(new(request.InstallationId.ToString(), request.Platform, request.PushChannel, tagSet.Tags), cancellationToken);

        logger.LogInformation("Push installation {InstallationId} registered for operator {UserId} with {TagCount} tags", request.InstallationId, userId, tagSet.Tags.Count);

        return Unit.Value;
    }
}
