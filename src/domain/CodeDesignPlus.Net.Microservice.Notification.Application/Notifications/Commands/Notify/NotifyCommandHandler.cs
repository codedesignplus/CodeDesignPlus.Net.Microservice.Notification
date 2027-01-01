using CodeDesignPlus.Net.Microservice.Notification.Domain.Constants;
using CodeDesignPlus.Net.Microservice.Notification.Domain.Enums;
using CodeDesignPlus.Net.Microservice.Notification.Domain.Services;
using CodeDesignPlus.Net.Hangfire.Abstractions;
using CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.SendPush;

namespace CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.Notify;

/// <summary>
/// Manejador de <see cref="NotifyCommand"/>.
/// </summary>
/// <remarks>
/// El orden importa: <b>se guarda pase lo que pase con el push</b>. Si guardar dependiera de empujar, el
/// aviso se perderia justo cuando mas falta hace, que es cuando el destinatario no esta mirando.
/// <para>
/// Y ojo con lo que significa "empujado": <c>Clients.User(id)</c> sin conexiones es un no-op que no lanza,
/// asi que <c>WasSuccess</c> quiere decir "no exploto", no "llego". Quien no estaba conectado
/// lo encuentra en la bandeja al entrar.
/// </para>
/// <para>
/// La push al teléfono va por un job de Hangfire que se encola después de guardar (pendings/776): el stream gRPC no
/// espera al proveedor de push, y si la push falla el aviso ya está en la bandeja. No van por push los avisos que nacen
/// cerrados ni las reentregas. Los de plataforma (sin tenant) sí van desde pendings/796: a la persona o al rol de
/// plataforma, nunca a un tenant.
/// </para>
/// </remarks>
public class NotifyCommandHandler(INotifierGateway notifier, INotificationsRepository repository, IPushGateway pushGateway, IJobService jobService, ILogger<NotifyCommandHandler> logger)
    : ICommandHandler<NotifyCommand, bool>
{
    /// <summary>Persiste el aviso y lo empuja segun su audiencia.</summary>
    public async ValueTask<bool> Handle(NotifyCommand request, CancellationToken cancellationToken)
    {
        // Una reentrega del bus llega con el mismo id, porque el emisor lo deriva del evento (pendings/250). Ese aviso
        // ya se guardo y se empujo: repetir el push mostraria el hecho dos veces, y guardarlo de nuevo chocaria con el
        // _id ya guardado.
        if (await repository.ExistsAsync<NotificationsAggregate>(request.Id, request.Tenant, cancellationToken))
            return true;

        var aggregate = NotificationsAggregate.CreateNotice(
            request.Id, request.Audience, request.Kind, request.Title, request.Body,
            request.Resource, request.JsonPayload, request.Tenant, request.SentBy, request.OccurredAt, request.Silent);

        // El cierre va directo y el aviso por una cola: si la tarea ya se hizo despues del hecho que avisa, el aviso nace
        // cerrado y no se empuja, porque ya no hay nada que hacer (pendings/325).
        if (request.Resource is { } resource)
        {
            var resolution = await repository.FindAsync<NotificationResolutionAggregate>(
                NotificationResolutionAggregate.IdFor(request.Tenant, request.Kind, resource.Module, resource.AggregateId), request.Tenant, cancellationToken);

            if (resolution is not null && resolution.Covers(request.OccurredAt))
            {
                aggregate.Resolve(resolution.ResolvedBy, resolution.ResolvedAt);
                aggregate.MarkAsSent(request.SentBy);

                await repository.CreateAsync(aggregate, cancellationToken);

                return true;
            }
        }

        var payload = request.JsonPayload ?? "{}";

        try
        {
            switch (request.Audience.Kind)
            {
                case AudienceKind.User:
                    foreach (var userId in request.Audience.Values)
                        await notifier.SendToUserAsync(Guid.Parse(userId), request.Kind, payload, cancellationToken);
                    break;

                case AudienceKind.Role:
                    foreach (var role in request.Audience.Values)
                        await notifier.SendToGroupAsync(
                            GroupConstants.BuildRoleGroupName(request.Tenant, role),
                            request.Kind, payload, cancellationToken);
                    break;

                case AudienceKind.Tenant:
                default:
                    await notifier.BroadcastAsync(request.Tenant, request.Kind, payload, cancellationToken);
                    break;
            }

            aggregate.MarkAsSent(request.SentBy);
        }
        catch (Exception ex)
        {
            aggregate.MarkAsFailed(ex.Message, request.SentBy);
        }

        await repository.CreateAsync(aggregate, cancellationToken);

        EnqueuePush(request);

        return aggregate.WasSuccess;
    }

    /// <summary>
    /// Encola la push del aviso si la push está encendida y la audiencia da alguna etiqueta.
    /// </summary>
    /// <remarks>
    /// Un fallo al encolar no se propaga: el aviso ya está guardado y el emisor no tiene por qué reintentarlo. Una
    /// audiencia sin ninguna etiqueta válida no encola: el job no tendría a quién enviar.
    /// </remarks>
    private void EnqueuePush(NotifyCommand request)
    {
        if (!pushGateway.IsEnabled || PushTags.ExpressionsFor(request.Audience, request.Tenant).Count == 0)
        {
            return;
        }

        try
        {
            var command = new SendPushCommand(request.Id, request.Tenant);

            jobService.Enqueue<IMediator>(mediator => mediator.Send(command, default));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Push for notification {NotificationId} could not be enqueued; the notice stays in the inbox", request.Id);
        }
    }
}
