namespace CodeDesignPlus.Net.Microservice.Notification.Domain.Constants;

/// <summary>
/// The names of the ephemeral events this service pushes on its own, as opposed to the ones it relays for other services.
/// </summary>
/// <remarks>
/// They are never stored: a client that was not connected misses them, and its next read of the inbox is already right.
/// </remarks>
public static class LiveEvents
{
    /// <summary>
    /// Open notices were closed because their task was done: whoever had them open should read its pending count again.
    /// </summary>
    public const string NotificationResolved = "notification.resolved";
}
