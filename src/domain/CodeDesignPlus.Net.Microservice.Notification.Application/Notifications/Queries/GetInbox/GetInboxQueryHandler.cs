using CodeDesignPlus.Net.Core.Abstractions.Models.Pager;
using CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.DataTransferObjects;

namespace CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Queries.GetInbox;

/// <summary>
/// Manejador de <see cref="GetInboxQuery"/>.
/// </summary>
/// <remarks>
/// La audiencia se resuelve aqui, al leer: resolverla al escribir habria obligado a que cada micro
/// supiera los identificadores de usuario detras de un rol.
/// <para>
/// Los roles salen del <c>IRoleDirectory</c> y no de <c>IUserContext.Roles</c>. Ese claim lo llena el
/// proveedor de identidad con todos los grupos del usuario en todo el directorio, porque no sabe que es
/// una copropiedad: quien administra una y en otra solo reside veria en la segunda los avisos de la
/// primera.
/// </para>
/// </remarks>
public class GetInboxQueryHandler(
    INotificationsRepository repository,
    INotificationReadRepository readRepository,
    IUserContext user,
    IRoleDirectory roleDirectory) : IQueryHandler<GetInboxQuery, Pagination<NotificationDto>>
{
    /// <summary>Trae una pagina de la bandeja del lector.</summary>
    public async ValueTask<Pagination<NotificationDto>> Handle(GetInboxQuery request, CancellationToken cancellationToken)
    {
        // Con "solo sin leer" los acuses se traen enteros y se descartan en la consulta. Filtrarlos
        // despues de paginar dejaria el total contando filas que el usuario no va a ver, y la tabla
        // anunciando paginas vacias.
        var yaLeidos = request.UnreadOnly
            ? await readRepository.GetAllReadIdsAsync(user.Tenant, user.IdUser, cancellationToken)
            : null;

        var roles = await roleDirectory.GetRolesAsync(user.IdUser, user.Tenant, cancellationToken);

        // Con "solo sin leer", uno cerrado tampoco sale: la tarea que pedia ya se hizo (pendings/325).
        var pagina = await repository.GetInboxAsync(user.Tenant, user.IdUser, roles, request.Criteria, yaLeidos, request.UnreadOnly, cancellationToken);

        var avisos = pagina.Data.ToList();

        if (avisos.Count == 0)
            return Pagination<NotificationDto>.Create([], pagina.TotalCount, pagina.Limit, pagina.Skip);

        // Se pregunta por los acuses de esta pagina, no por todos los del usuario: una bandeja de dos
        // años no cabe en memoria y no hace falta para pintar veinte filas. Con "solo sin leer" ya se
        // sabe la respuesta: ninguno esta leido, porque justo eso es lo que se descarto en la consulta.
        HashSet<Guid> leidos = request.UnreadOnly
            ? []
            : await readRepository.GetReadIdsAsync(user.Tenant, user.IdUser, avisos.Select(x => x.Id), cancellationToken);

        var data = avisos.Select(x => new NotificationDto(
            x.Id,
            x.Kind ?? string.Empty,
            x.Title ?? string.Empty,
            x.Body ?? string.Empty,
            x.Resource is null ? null : new ResourceDto(x.Resource.Module, x.Resource.AggregateId),
            x.PayloadPreview,
            x.OccurredAt,
            // Leido es que este lector lo abrio o lo marco, nada mas (pendings/202). Que la tarea ya se hizo lo dice
            // ResolvedAt: antes un aviso cerrado salia como leido aunque nadie lo hubiera abierto.
            leidos.Contains(x.Id),
            x.ResolvedAt));

        return Pagination<NotificationDto>.Create(data, pagina.TotalCount, pagina.Limit, pagina.Skip);
    }
}
