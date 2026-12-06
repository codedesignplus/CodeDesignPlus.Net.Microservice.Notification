using CodeDesignPlus.Net.Microservice.Notification.Domain.Enums;
using CodeDesignPlus.Net.Microservice.Notification.Domain.Services;

namespace CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.BroadcastNotification;

public class BroadcastNotificationCommandHandler(INotifierGateway notifier, INotificationsRepository repository) : ICommandHandler<BroadcastNotificationCommand, bool>
{
    public async ValueTask<bool> Handle(BroadcastNotificationCommand request, CancellationToken cancellationToken)
    {
        var aggregate = NotificationsAggregate.Create(request.Id, request.EventName, NotificationType.Broadcast, request.JsonPayload, request.Tenant, request.SentBy);

        try
        {
            await notifier.BroadcastAsync(request.Tenant, request.EventName, request.JsonPayload, cancellationToken);

            aggregate.MarkAsSent(Guid.Empty);
        }
        catch (Exception ex)
        {
            aggregate.MarkAsFailed(ex.Message, Guid.Empty);
        }

        await repository.CreateAsync(aggregate, cancellationToken);

        return aggregate.WasSuccess;
    }
}