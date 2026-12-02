using CodeDesignPlus.Net.Microservice.Notification.Domain.ValueObjects;

namespace CodeDesignPlus.Net.Microservice.Notification.Domain.Repositories;

/// <summary>
/// What a resolution closed: how many stored notices, and who each of them was addressed to.
/// </summary>
/// <param name="Count">How many stored notices were closed.</param>
/// <param name="Audiences">The audience of each closed notice, one entry per notice. Empty when nothing was closed.</param>
public record ResolvedNotices(long Count, IReadOnlyList<Audience> Audiences)
{
    /// <summary>Nothing was closed.</summary>
    public static ResolvedNotices None { get; } = new(0, []);
}
