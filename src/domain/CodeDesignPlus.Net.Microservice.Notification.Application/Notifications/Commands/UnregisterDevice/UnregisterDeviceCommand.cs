namespace CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.UnregisterDevice;

/// <summary>
/// Da de baja un teléfono: deja de recibir avisos por push. Se usa al cerrar sesión.
/// </summary>
/// <param name="InstallationId">Identificador de la instalación del teléfono.</param>
public record UnregisterDeviceCommand(Guid InstallationId) : IRequest;

/// <summary>
/// Validador de <see cref="UnregisterDeviceCommand"/>.
/// </summary>
public class Validator : AbstractValidator<UnregisterDeviceCommand>
{
    /// <summary>
    /// Inicializa las reglas de validación.
    /// </summary>
    public Validator() => RuleFor(x => x.InstallationId).NotEmpty();
}
