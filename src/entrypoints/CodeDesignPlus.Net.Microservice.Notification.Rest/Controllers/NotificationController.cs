using CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.MarkAllAsRead;
using CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.MarkAsRead;
using CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.RegisterDevice;
using CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.UnregisterDevice;
using CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.DataTransferObjects;
using CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Queries.GetInbox;
using CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Queries.GetInboxKinds;
using CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Queries.GetUnreadCount;
using Mediator;
using Microsoft.AspNetCore.Mvc;
using CodeDesignPlus.Net.Core.Abstractions.Models.Pager;
using System.ComponentModel;

namespace CodeDesignPlus.Net.Microservice.Notification.Rest.Controllers;

/// <summary>
/// Notifications: the inbox of the caller, what they have read and the phones that receive their push notifications.
/// </summary>
/// <remarks>
/// No endpoint takes the user or the tenant: both come from the token, so a caller only ever sees their own inbox.
/// </remarks>
/// <param name="mediator">Mediator instance for sending commands and queries.</param>
[ApiController]
[Route("api/[controller]")]
public class NotificationController(IMediator mediator) : ControllerBase
{
    /// <summary>
    /// Lists the caller's notifications
    /// </summary>
    /// <remarks>
    /// The notifications sent to the caller, to their roles or to the whole tenant, from the newest to the oldest. Filter,
    /// sort and page with the query parameters; they can only narrow the inbox, never widen it. For example, the
    /// notifications of one kind: <c>filters=kind=expenses.expense_approval_required&amp;limit=20</c>. A page holds at
    /// most 100 notifications.
    /// </remarks>
    /// <param name="criteria">Filters, order and paging.</param>
    /// <param name="unreadOnly">Only the notifications the caller has not read yet.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page of notifications.</returns>
    [HttpGet]
    [Description("Listar mis notificaciones")]
    [ProducesResponseType<Pagination<NotificationDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetInbox(
        [FromQuery] C.Criteria criteria,
        [FromQuery] bool unreadOnly = false,
        CancellationToken cancellationToken = default)
        => Ok(await mediator.Send(new GetInboxQuery(criteria, unreadOnly), cancellationToken));

    /// <summary>
    /// Lists the kinds of notification in the caller's inbox
    /// </summary>
    /// <remarks>
    /// Only the kinds the caller actually has, to fill a filter by kind. Each kind appears once.
    /// </remarks>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The kinds, in alphabetical order.</returns>
    [HttpGet("kinds")]
    [Description("Listar los tipos de mis notificaciones")]
    [ProducesResponseType<string[]>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetInboxKinds(CancellationToken cancellationToken)
        => Ok(await mediator.Send(new GetInboxKindsQuery(), cancellationToken));

    /// <summary>
    /// Counts the caller's unread notifications
    /// </summary>
    /// <remarks>
    /// The number to show on the notification bell.
    /// </remarks>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of unread notifications.</returns>
    [HttpGet("unread-count")]
    [Description("Contar mis notificaciones sin leer")]
    [ProducesResponseType<long>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUnreadCount(CancellationToken cancellationToken)
        => Ok(await mediator.Send(new GetUnreadCountQuery(), cancellationToken));

    /// <summary>
    /// Marks a notification as read
    /// </summary>
    /// <remarks>
    /// The mark belongs to the caller: other people who received the same notification still see it as unread. Marking a
    /// notification that is already read changes nothing.
    /// </remarks>
    /// <param name="id">The identifier of the notification.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The notification was marked as read.</returns>
    [HttpPost("{id:guid}/read")]
    [Description("Marcar una notificación como leída")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> MarkAsRead(Guid id, CancellationToken cancellationToken)
    {
        await mediator.Send(new MarkAsReadCommand(id), cancellationToken);

        return NoContent();
    }

    /// <summary>
    /// Marks all the caller's notifications as read
    /// </summary>
    /// <remarks>
    /// Marks up to 2,000 notifications per request, from the newest. If the inbox holds more, call it again to mark the
    /// rest.
    /// </remarks>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The notifications were marked as read.</returns>
    [HttpPost("read-all")]
    [Description("Marcar todas mis notificaciones como leídas")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> MarkAllAsRead(CancellationToken cancellationToken)
    {
        await mediator.Send(new MarkAllAsReadCommand(), cancellationToken);

        return NoContent();
    }

    /// <summary>
    /// Registers the caller's phone for push notifications
    /// </summary>
    /// <remarks>
    /// The phone receives the push notifications of the caller in each tenant of the list where the caller has a role;
    /// the other tenants are left out. Sending the same phone again replaces its registration, so call it after signing
    /// in, after switching tenants and whenever the push service renews the token of the phone.
    /// <para>
    /// It also accepts the operator token, when the service is configured for one: the phone is registered with no tenant,
    /// for the caller and for the application roles of the token the service admits, and the list of tenants is ignored.
    /// </para>
    /// </remarks>
    /// <param name="installationId">The identifier the phone generates once and keeps (a UUID).</param>
    /// <param name="data">The push service, the token of the phone and the caller's tenants.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The phone was registered.</returns>
    [HttpPut("devices/{installationId:guid}")]
    [AllowOperators]
    [Description("Registrar mi teléfono para recibir notificaciones")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RegisterDevice(Guid installationId, [FromBody] RegisterDeviceDto data, CancellationToken cancellationToken)
    {
        await mediator.Send(new RegisterDeviceCommand(installationId, data.Platform, data.PushChannel, data.Tenants), cancellationToken);

        return NoContent();
    }

    /// <summary>
    /// Unregisters the caller's phone from push notifications
    /// </summary>
    /// <remarks>
    /// The phone stops receiving push notifications. Call it when the person signs out. It also accepts the operator token.
    /// </remarks>
    /// <param name="installationId">The identifier of the phone, the one used to register it.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The phone was unregistered.</returns>
    [HttpDelete("devices/{installationId:guid}")]
    [AllowOperators]
    [Description("Dar de baja mi teléfono para las notificaciones")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> UnregisterDevice(Guid installationId, CancellationToken cancellationToken)
    {
        await mediator.Send(new UnregisterDeviceCommand(installationId), cancellationToken);

        return NoContent();
    }
}
