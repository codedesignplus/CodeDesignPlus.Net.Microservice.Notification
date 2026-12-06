using CodeDesignPlus.Net.Microservice.Notification.Domain.Enums;

namespace CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.DataTransferObjects;

/// <summary>
/// The phone that registers for push notifications. The installation identifier goes in the route and the user comes
/// from the token.
/// </summary>
public record RegisterDeviceDto(PushPlatform Platform, string PushChannel, List<Guid> Tenants)
{
    /// <summary>
    /// The push service of the phone's operating system.
    /// </summary>
    /// <example>1</example>
    public PushPlatform Platform { get; init; } = Platform;

    /// <summary>
    /// The token the push service gave the phone.
    /// </summary>
    /// <example>fJ3kQ8xYTm2:APA91bH7rLw0pZcX4vN9sD2eK6uQ1yT8iO5aB3gF7hJ0kL4mN6pR2sV9wX1zC5dE8</example>
    public string PushChannel { get; init; } = PushChannel;

    /// <summary>
    /// The tenants the person uses on the phone. Tenants where the person has no role are left out.
    /// </summary>
    /// <example>["3f6c2a9e-7b14-4d8a-9c25-61e0f4b8d7a3"]</example>
    public List<Guid> Tenants { get; init; } = Tenants;
}
