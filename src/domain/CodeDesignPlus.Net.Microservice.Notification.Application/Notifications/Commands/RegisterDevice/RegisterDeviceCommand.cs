using CodeDesignPlus.Net.Microservice.Notification.Domain.Constants;
using CodeDesignPlus.Net.Microservice.Notification.Domain.Enums;

namespace CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.RegisterDevice;

/// <summary>
/// Registra (o pone al día) el teléfono de quien llama para que le lleguen los avisos por push.
/// </summary>
/// <remarks>
/// El usuario sale del token y las etiquetas las calcula el servidor: el teléfono solo dice en qué tenants cree estar,
/// y de esos se quedan los que de verdad le dan algún rol.
/// </remarks>
/// <param name="InstallationId">Identificador que el teléfono genera una vez y conserva.</param>
/// <param name="Platform">Servicio de push del sistema operativo.</param>
/// <param name="PushChannel">El token que el servicio de push le dio al teléfono.</param>
/// <param name="Tenants">Los tenants de la persona en el teléfono.</param>
public record RegisterDeviceCommand(Guid InstallationId, PushPlatform Platform, string PushChannel, List<Guid> Tenants) : ICommand;

/// <summary>
/// Validador de <see cref="RegisterDeviceCommand"/>.
/// </summary>
public class Validator : AbstractValidator<RegisterDeviceCommand>
{
    /// <summary>
    /// Inicializa las reglas de validación.
    /// </summary>
    public Validator()
    {
        RuleFor(x => x.InstallationId).NotEmpty();
        RuleFor(x => x.Platform).IsInEnum();
        RuleFor(x => x.PushChannel).NotEmpty().MaximumLength(FieldLength.Notes);
        RuleFor(x => x.Tenants).NotNull();

        // Cada tenant con rol ocupa al menos una etiqueta, así que más tenants que etiquetas nunca caben: el tope evita
        // una consulta al directorio de roles por cada tenant de una lista arbitraria.
        RuleFor(x => x.Tenants.Count).LessThanOrEqualTo(PushTags.MaxTagsPerInstallation).When(x => x.Tenants is not null);
    }
}
