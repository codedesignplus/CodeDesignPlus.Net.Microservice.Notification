namespace CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.DataTransferObjects;

/// <summary>
/// A notification of the caller's inbox.
/// </summary>
/// <remarks>
/// The audience the notification was sent to is not returned: it says how the notification was routed, not something the
/// reader needs, and it would reveal who else received it.
/// </remarks>
public record NotificationDto(
    Guid Id,
    string Kind,
    string Title,
    string Body,
    ResourceDto? Resource,
    string? PayloadPreview,
    Instant OccurredAt,
    bool IsRead,
    Instant? ResolvedAt = null)
{
    /// <summary>
    /// The identifier of the notification.
    /// </summary>
    /// <example>5d7c3a1e-8f2b-4c6d-9e0a-1b2c3d4e5f60</example>
    public Guid Id { get; init; } = Id;

    /// <summary>
    /// The stable key of the kind of notification. Clients use it to choose the text and the icon they show.
    /// </summary>
    /// <example>expenses.expense_approval_required</example>
    public string Kind { get; init; } = Kind;

    /// <summary>
    /// The title to show when the client does not know the <c>kind</c>.
    /// </summary>
    /// <example>Gasto pendiente de aprobación</example>
    public string Title { get; init; } = Title;

    /// <summary>
    /// The text of the notification.
    /// </summary>
    /// <example>El gasto de mantenimiento de ascensores por $1.250.000 espera su aprobación.</example>
    public string Body { get; init; } = Body;

    /// <summary>
    /// The record the notification leads to, or <c>null</c> if it leads nowhere.
    /// </summary>
    public ResourceDto? Resource { get; init; } = Resource;

    /// <summary>
    /// The data that comes with the notification, serialized as JSON. May be <c>null</c>.
    /// </summary>
    /// <example>{"expenseId":"b709b9ec-a9c7-4645-aed0-883f8dc1efb7","supplier":"Ascensores Andinos S.A.S."}</example>
    public string? PayloadPreview { get; init; } = PayloadPreview;

    /// <summary>
    /// When the event the notification is about happened, which is not when the notification was stored.
    /// </summary>
    /// <example>2026-11-24T15:30:00Z</example>
    public Instant OccurredAt { get; init; } = OccurredAt;

    /// <summary>
    /// Whether the caller has already read the notification. A notification closed without being opened is not read.
    /// </summary>
    /// <example>false</example>
    public bool IsRead { get; init; } = IsRead;

    /// <summary>
    /// When the task the notification asked for was done, or <c>null</c> while it is still open.
    /// </summary>
    /// <example>2026-11-25T09:10:00Z</example>
    public Instant? ResolvedAt { get; init; } = ResolvedAt;
}

/// <summary>
/// The record a notification leads to.
/// </summary>
/// <remarks>
/// A module and an identifier, never a route: each client decides which screen shows the record.
/// </remarks>
public record ResourceDto(string Module, string AggregateId)
{
    /// <summary>
    /// The module that owns the record.
    /// </summary>
    /// <example>expenses</example>
    public string Module { get; init; } = Module;

    /// <summary>
    /// The identifier of the record in its module.
    /// </summary>
    /// <example>b709b9ec-a9c7-4645-aed0-883f8dc1efb7</example>
    public string AggregateId { get; init; } = AggregateId;
}
