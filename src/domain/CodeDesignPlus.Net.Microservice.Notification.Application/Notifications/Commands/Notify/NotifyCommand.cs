using CodeDesignPlus.Net.Microservice.Notification.Domain.ValueObjects;

namespace CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.Notify;

/// <summary>
/// Guarda un aviso durable y, si hay alguien conectado, lo empuja tambien.
/// </summary>
/// <remarks>
/// La pregunta que decide entre esto y <c>PushLiveCommand</c>, por cada punto de llamada:
/// <b>le sirve a alguien que no estaba mirando la pantalla?</b> Si -> aqui. No -> push efimero.
/// </remarks>
/// <param name="Id">Generado por el emisor: es la clave de idempotencia frente a reentregas del bus.</param>
/// <param name="Tenant">The tenant of the notice; empty for a platform notice sent to people or roles.</param>
/// <param name="Audience">Who receives the notice: users, roles or the whole tenant.</param>
/// <param name="Kind">The stable key of the kind of notice.</param>
/// <param name="Title">The title shown when the client does not know the kind.</param>
/// <param name="Body">The text of the notice.</param>
/// <param name="Resource">The record the notice leads to, if any.</param>
/// <param name="JsonPayload">The data that comes with the notice, serialized as JSON.</param>
/// <param name="SentBy">Who sent the notice.</param>
/// <param name="OccurredAt">Cuando ocurrio el hecho, que no es cuando se guarda el aviso.</param>
/// <param name="Silent">Whether the phone shows it without sound.</param>
public record NotifyCommand(
    Guid Id, Guid Tenant, Audience Audience, string Kind, string Title, string Body,
    ResourceRef? Resource, string? JsonPayload, Guid SentBy, Instant OccurredAt, bool Silent = false) : ICommand<bool>;

/// <summary>
/// Validador de <see cref="NotifyCommand"/>.
/// </summary>
public class Validator : AbstractValidator<NotifyCommand>
{
    /// <summary>Inicializa las reglas de validacion del comando.</summary>
    public Validator()
    {
        RuleFor(x => x.Id).NotEmpty();

        // Un aviso a personas o a roles puede ir sin copropiedad: es un aviso de plataforma, que se lee fuera de toda
        // copropiedad (los roles de plataforma, como el Super Admin, los leen asi). Uno a toda la copropiedad no: sin
        // copropiedad no tiene a quien llegar.
        RuleFor(x => x.Tenant).NotEmpty().When(x => x.Audience is null || x.Audience.Kind == Domain.Enums.AudienceKind.Tenant);
        RuleFor(x => x.Audience).NotNull();
        RuleFor(x => x.Kind).NotEmpty();
        RuleFor(x => x.Title).NotEmpty();
    }
}
