using System.ComponentModel.DataAnnotations;

namespace CodeDesignPlus.Net.Microservice.Notification.Infrastructure.Options;

/// <summary>
/// Configuración de la push al teléfono con Azure Notification Hubs.
/// </summary>
/// <remarks>
/// La cadena de conexión y el nombre del hub llegan de Vault; el canal y la visibilidad de Android, de los values del
/// despliegue. Apagada (el valor por defecto) no se registra ni se envía nada.
/// </remarks>
public class PushNotificationsOptions : IValidatableObject
{
    /// <summary>
    /// Nombre de la sección en la configuración.
    /// </summary>
    public static readonly string Section = "PushNotifications";

    /// <summary>
    /// Los valores de visibilidad de una notificación que acepta FCM v1 (<c>AndroidNotification.visibility</c>).
    /// </summary>
    public static readonly IReadOnlyCollection<string> AndroidVisibilities = ["PRIVATE", "PUBLIC", "SECRET"];

    /// <summary>
    /// Si la push está encendida.
    /// </summary>
    public bool Enable { get; set; }

    /// <summary>
    /// Cadena de conexión de la regla de acceso del hub (Listen y Send).
    /// </summary>
    public string? ConnectionString { get; set; }

    /// <summary>
    /// Nombre del hub.
    /// </summary>
    public string? HubName { get; set; }

    /// <summary>
    /// Canal de Android en el que se muestra la notificación. Lo crea la app; si no existe, Android usa el canal por
    /// defecto de FCM.
    /// </summary>
    public string? AndroidChannelId { get; set; }

    /// <summary>
    /// Canal de Android de los avisos silenciosos. También lo crea la app. Vacío, van por <see cref="AndroidChannelId"/> y suenan.
    /// </summary>
    public string? AndroidSilentChannelId { get; set; }

    /// <summary>
    /// Visibilidad de la notificación con el teléfono bloqueado (<c>PRIVATE</c>, <c>PUBLIC</c> o <c>SECRET</c>).
    /// Vacía, decide el sistema.
    /// </summary>
    public string? AndroidVisibility { get; set; }

    /// <summary>
    /// Valida las opciones; solo exige los valores cuando la push está encendida.
    /// </summary>
    /// <param name="validationContext">Contexto de validación.</param>
    /// <returns>Los errores encontrados.</returns>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => Validate();

    /// <summary>
    /// Valida las opciones sin contexto de validación, que se construye por reflexión y el proyecto se publica con AOT.
    /// </summary>
    /// <returns>Los errores encontrados.</returns>
    public IReadOnlyList<ValidationResult> Validate()
    {
        var results = new List<ValidationResult>();

        if (!Enable)
        {
            return results;
        }

        // Sin [Required]: la validación de atributos corre siempre, y apagada la push no necesita ninguno de estos valores.
        Require(ConnectionString, nameof(ConnectionString), results);
        Require(HubName, nameof(HubName), results);
        Require(AndroidChannelId, nameof(AndroidChannelId), results);

        if (!string.IsNullOrEmpty(AndroidVisibility) && !AndroidVisibilities.Contains(AndroidVisibility))
        {
            results.Add(new ValidationResult($"The {nameof(AndroidVisibility)} must be one of: {string.Join(", ", AndroidVisibilities)}.", [nameof(AndroidVisibility)]));
        }

        return results;
    }

    private static void Require(string? value, string name, List<ValidationResult> results)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            results.Add(new ValidationResult($"The {name} field is required when push notifications are enabled.", [name]));
        }
    }
}
