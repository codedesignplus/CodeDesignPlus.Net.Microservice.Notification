namespace CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.ResolveNotifications;

/// <summary>
/// Cierra los avisos de una tarea que ya se hizo, por su clave de correlacion: el tipo de aviso mas el recurso al que llevan.
/// </summary>
/// <remarks>
/// Es generico a proposito: el servicio no sabe que tarea pedia el aviso ni quien puede hacerla. Lo decide el micro dueño
/// del recurso, que es quien sabe cuando se hizo (pendings/325).
/// </remarks>
/// <param name="Tenant">La copropiedad.</param>
/// <param name="Kinds">Los tipos de aviso que se cierran.</param>
/// <param name="Module">El modulo dueño del recurso.</param>
/// <param name="AggregateId">El recurso.</param>
/// <param name="ResolvedBy">Quien hizo la tarea, o el usuario de sistema.</param>
/// <param name="ResolvedAt">Cuando se hizo: los avisos de hechos posteriores son otra tarea y no se cierran.</param>
public record ResolveNotificationsCommand(Guid Tenant, IReadOnlyList<string> Kinds, string Module, string AggregateId, Guid ResolvedBy, Instant ResolvedAt) : IRequest<long>;

/// <summary>Validador de <see cref="ResolveNotificationsCommand"/>.</summary>
public class Validator : AbstractValidator<ResolveNotificationsCommand>
{
    /// <summary>Inicializa las reglas de validacion.</summary>
    public Validator()
    {
        RuleFor(x => x.Tenant).NotEmpty();
        RuleFor(x => x.Kinds).NotEmpty();
        RuleForEach(x => x.Kinds).NotEmpty();
        RuleFor(x => x.Module).NotEmpty();
        RuleFor(x => x.AggregateId).NotEmpty();
    }
}
