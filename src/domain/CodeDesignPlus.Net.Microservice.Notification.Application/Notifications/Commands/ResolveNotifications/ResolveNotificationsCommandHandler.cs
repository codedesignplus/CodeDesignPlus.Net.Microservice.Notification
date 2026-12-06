using CodeDesignPlus.Net.Microservice.Notification.Domain.Constants;
using CodeDesignPlus.Net.Microservice.Notification.Domain.Enums;
using CodeDesignPlus.Net.Microservice.Notification.Domain.Services;
using CodeDesignPlus.Net.Microservice.Notification.Domain.ValueObjects;
using Newtonsoft.Json.Serialization;

namespace CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.ResolveNotifications;

/// <summary>
/// Handler of <see cref="ResolveNotificationsCommand"/>.
/// </summary>
/// <remarks>
/// <para>
/// It first stores the resolution of each kind and then closes the notices already stored. In that order, a notice stored
/// between the two steps is closed as well: the query closes it, or it is born closed when it sees the resolution.
/// </para>
/// <para>
/// After closing, it pushes <see cref="LiveEvents.NotificationResolved"/> to the audience of the notices it closed, so the
/// clients that had them open read their pending count again. The push is ephemeral and never undoes the close: if the hub
/// fails, the notices stay closed and the failure is logged.
/// </para>
/// </remarks>
public class ResolveNotificationsCommandHandler(INotificationsRepository repository, INotifierGateway notifier, ILogger<ResolveNotificationsCommandHandler> logger)
    : ICommandHandler<ResolveNotificationsCommand, long>
{
    /// <summary>The payload travels in camelCase, like every payload the clients read from the hub.</summary>
    private static readonly Newtonsoft.Json.JsonSerializerSettings PayloadSettings = JsonSerializer.CreateSettings(settings => settings.ContractResolver = new CamelCasePropertyNamesContractResolver());

    /// <summary>Stores the resolutions, closes the open notices they cover and announces it to whoever had them.</summary>
    /// <returns>How many stored notices were closed.</returns>
    public async ValueTask<long> Handle(ResolveNotificationsCommand request, CancellationToken cancellationToken)
    {
        var kinds = request.Kinds.Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.Ordinal).ToList();

        foreach (var kind in kinds)
        {
            var id = NotificationResolutionAggregate.IdFor(request.Tenant, kind, request.Module, request.AggregateId);

            var existing = await repository.FindAsync<NotificationResolutionAggregate>(id, request.Tenant, cancellationToken);

            if (existing is null)
            {
                await repository.CreateAsync(
                    NotificationResolutionAggregate.Create(request.Tenant, kind, request.Module, request.AggregateId, request.ResolvedBy, request.ResolvedAt), cancellationToken);
            }
            else if (existing.Advance(request.ResolvedBy, request.ResolvedAt))
            {
                await repository.UpdateAsync(existing, cancellationToken);
            }
        }

        var resolved = await repository.ResolveAsync(request.Tenant, kinds, request.Module, request.AggregateId, request.ResolvedBy, request.ResolvedAt, cancellationToken);

        if (resolved.Count > 0)
        {
            await AnnounceAsync(request, kinds, resolved.Audiences, cancellationToken);
        }

        return resolved.Count;
    }

    /// <summary>
    /// Pushes one event to each recipient of the closed notices, with how many of them were addressed to it.
    /// </summary>
    /// <remarks>
    /// The audience is stored as a descriptor and is not resolved to people (that happens on read), so the event goes
    /// where the notice went when it was born: to each user, to the group of each role, or to the tenant group. Each
    /// recipient gets a single event however many of its notices were closed.
    /// </remarks>
    private async Task AnnounceAsync(ResolveNotificationsCommand request, List<string> kinds, IReadOnlyList<Audience> audiences, CancellationToken cancellationToken)
    {
        var users = new Dictionary<Guid, long>();
        var roleGroups = new Dictionary<string, long>(StringComparer.Ordinal);
        var tenantWide = 0L;

        foreach (var audience in audiences)
        {
            switch (audience.Kind)
            {
                case AudienceKind.User:
                    foreach (var userId in audience.Values.Select(x => Guid.TryParse(x, out var parsed) ? parsed : Guid.Empty).Where(x => x != Guid.Empty).Distinct())
                        users[userId] = users.GetValueOrDefault(userId) + 1;
                    break;

                case AudienceKind.Role:
                    foreach (var group in audience.Values.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => GroupConstants.BuildRoleGroupName(request.Tenant, x)).Distinct(StringComparer.Ordinal))
                        roleGroups[group] = roleGroups.GetValueOrDefault(group) + 1;
                    break;

                case AudienceKind.Tenant:
                    tenantWide++;
                    break;
            }
        }

        string Payload(long count)
            => JsonSerializer.Serialize(new NotificationResolvedPayload(request.Tenant, request.Module, request.AggregateId, kinds, count), PayloadSettings);

        foreach (var (userId, count) in users)
            await PushAsync(() => notifier.SendToUserAsync(userId, LiveEvents.NotificationResolved, Payload(count), cancellationToken), request);

        foreach (var (group, count) in roleGroups)
            await PushAsync(() => notifier.SendToGroupAsync(group, LiveEvents.NotificationResolved, Payload(count), cancellationToken), request);

        if (tenantWide > 0)
            await PushAsync(() => notifier.BroadcastAsync(request.Tenant, LiveEvents.NotificationResolved, Payload(tenantWide), cancellationToken), request);
    }

    /// <summary>Pushes to one recipient; a failure is logged and neither stops the others nor undoes the close.</summary>
    private async Task PushAsync(Func<Task> push, ResolveNotificationsCommand request)
    {
        try
        {
            await push();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "The resolution of {Module}/{AggregateId} in tenant {Tenant} could not be pushed live; the notices stay closed", request.Module, request.AggregateId, request.Tenant);
        }
    }
}
