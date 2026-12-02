namespace CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.ResolveNotifications;

/// <summary>
/// The payload of <see cref="Domain.Constants.LiveEvents.NotificationResolved"/>: the correlation key that was closed and how
/// many notices it closed for the recipient of the push.
/// </summary>
/// <remarks>
/// It carries no personal data and nothing of the notices themselves: the client only needs to know that it must read its
/// pending count again.
/// </remarks>
/// <param name="Tenant">The tenant.</param>
/// <param name="Module">The module that owns the resource.</param>
/// <param name="AggregateId">The resource.</param>
/// <param name="Kinds">The notice kinds that were closed.</param>
/// <param name="Resolved">How many notices addressed to the recipient of this push were closed.</param>
public record NotificationResolvedPayload(Guid Tenant, string Module, string AggregateId, IReadOnlyList<string> Kinds, long Resolved);
