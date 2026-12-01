namespace CodeDesignPlus.Net.Microservice.Notification.Domain.Services;

/// <summary>
/// La salida hacia el proveedor de notificaciones push: registra teléfonos y les envía avisos por etiquetas.
/// </summary>
/// <remarks>
/// El proveedor guarda los tokens y reparte por etiquetas, así que este servicio nunca sabe qué teléfonos hay detrás
/// de un usuario o de un rol. Las etiquetas las calcula siempre el servidor (<see cref="Constants.PushTags"/>), nunca
/// el teléfono.
/// </remarks>
public interface IPushGateway
{
    /// <summary>
    /// Si la push está encendida. Apagada (desarrollo y pruebas) no se registra ni se envía nada.
    /// </summary>
    bool IsEnabled { get; }

    /// <summary>
    /// Crea o reemplaza una instalación.
    /// </summary>
    /// <remarks>
    /// Es idempotente: si el teléfono cambió de dueño, la instalación queda con las etiquetas del dueño nuevo.
    /// </remarks>
    /// <param name="installation">La instalación con las etiquetas que calculó el servidor.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    Task UpsertInstallationAsync(PushInstallation installation, CancellationToken cancellationToken);

    /// <summary>
    /// Borra una instalación: el teléfono deja de recibir avisos por push.
    /// </summary>
    /// <param name="installationId">Identificador de la instalación.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    Task DeleteInstallationAsync(string installationId, CancellationToken cancellationToken);

    /// <summary>
    /// Envía un aviso a todas las instalaciones cuyas etiquetas cumplen la expresión.
    /// </summary>
    /// <param name="message">El aviso que se envía.</param>
    /// <param name="tagExpression">La expresión de etiquetas, como la arma <see cref="Constants.PushTags.ExpressionsFor"/>.</param>
    /// <param name="cancellationToken">Token de cancelación.</param>
    /// <returns>Lo que respondió el proveedor.</returns>
    Task<PushSendResult> SendAsync(PushMessage message, string tagExpression, CancellationToken cancellationToken);
}
