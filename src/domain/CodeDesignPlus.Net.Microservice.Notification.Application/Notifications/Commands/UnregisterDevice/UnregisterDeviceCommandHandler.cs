using CodeDesignPlus.Net.Microservice.Notification.Domain.Services;

namespace CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.UnregisterDevice;

/// <summary>
/// Manejador de <see cref="UnregisterDeviceCommand"/>.
/// </summary>
/// <remarks>
/// No comprueba que la instalación sea de quien llama, y es deliberado: leerla antes de borrarla no sirve justo después
/// de registrarla, porque el proveedor la hace visible con retraso, y un cierre de sesión rápido dejaría el teléfono
/// recibiendo avisos de una cuenta que ya salió. El identificador es un UUID que solo conoce el teléfono.
/// </remarks>
public class UnregisterDeviceCommandHandler(IPushGateway pushGateway, IUserContext user, ILogger<UnregisterDeviceCommandHandler> logger) : ICommandHandler<UnregisterDeviceCommand>
{
    /// <summary>
    /// Borra la instalación.
    /// </summary>
    public async ValueTask<Unit> Handle(UnregisterDeviceCommand request, CancellationToken cancellationToken)
    {
        if (!pushGateway.IsEnabled)
        {
            return Unit.Value;
        }

        await pushGateway.DeleteInstallationAsync(request.InstallationId.ToString(), cancellationToken);

        logger.LogInformation("Push installation {InstallationId} deleted by user {UserId}", request.InstallationId, user.IdUser);

        return Unit.Value;
    }
}
