using CodeDesignPlus.Net.Microservice.Notification.Domain.Constants;
using CodeDesignPlus.Net.Microservice.Notification.Domain.Services;

namespace CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.SendPush;

/// <summary>
/// Manejador de <see cref="SendPushCommand"/>.
/// </summary>
/// <remarks>
/// Un fallo del proveedor se registra y no se relanza. El aviso ya está en la bandeja, y un reintento de Hangfire
/// volvería a mandar también los lotes que sí salieron: la persona vería el mismo aviso dos veces en el teléfono.
/// </remarks>
public class SendPushCommandHandler(IPushGateway pushGateway, INotificationsRepository repository, ILogger<SendPushCommandHandler> logger) : ICommandHandler<SendPushCommand>
{
    /// <summary>
    /// Traduce la audiencia del aviso a expresiones de etiquetas y envía un lote por cada una.
    /// </summary>
    public async ValueTask<Unit> Handle(SendPushCommand request, CancellationToken cancellationToken)
    {
        if (!pushGateway.IsEnabled)
        {
            return Unit.Value;
        }

        var notice = await repository.FindAsync<NotificationsAggregate>(request.NotificationId, request.Tenant, cancellationToken);

        if (notice?.Audience is null)
        {
            logger.LogWarning("Push skipped: notification {NotificationId} of tenant {Tenant} was not found or has no audience", request.NotificationId, request.Tenant);

            return Unit.Value;
        }

        // Entre el guardado y el job pudo cerrarse: la tarea ya se hizo y no hay nada que avisar (pendings/325).
        if (notice.ResolvedAt is not null)
        {
            logger.LogInformation("Push skipped: notification {NotificationId} was resolved before it was sent", request.NotificationId);

            return Unit.Value;
        }

        var message = new PushMessage(notice.Id, notice.Tenant, notice.Kind ?? string.Empty, notice.Title ?? string.Empty, notice.Body ?? string.Empty, notice.Resource?.Module, notice.Resource?.AggregateId, notice.Silent);

        foreach (var expression in PushTags.ExpressionsFor(notice.Audience, notice.Tenant))
        {
            try
            {
                var result = await pushGateway.SendAsync(message, expression, cancellationToken);

                logger.LogInformation("Push for notification {NotificationId} sent to {TagExpression}: state {State}, tracking {TrackingId}, success {Success}, failure {Failure}", notice.Id, expression, result.State, result.TrackingId, result.Success, result.Failure);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Push for notification {NotificationId} to {TagExpression} failed; the notice stays in the inbox", notice.Id, expression);
            }
        }

        return Unit.Value;
    }
}
