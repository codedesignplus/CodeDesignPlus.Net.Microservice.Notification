namespace CodeDesignPlus.Net.Microservice.Notification.Domain.Constants;

/// <summary>
/// Las etiquetas de una instalación y los tenants que no cupieron en ellas.
/// </summary>
/// <param name="Tags">Las etiquetas, con la del usuario primero.</param>
/// <param name="DroppedTenants">Los tenants con rol que se quedaron fuera por el tope de etiquetas.</param>
public sealed record PushTagSet(IReadOnlyList<string> Tags, IReadOnlyList<Guid> DroppedTenants);
