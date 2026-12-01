namespace CodeDesignPlus.Net.Microservice.Notification.Domain.Services;

/// <summary>
/// Lo que respondió el proveedor de push al recibir un envío.
/// </summary>
/// <param name="State">Estado del envío según el proveedor (por ejemplo, encolado).</param>
/// <param name="TrackingId">Identificador con el que el proveedor rastrea el envío.</param>
/// <param name="Success">Entregas confirmadas, si el proveedor las informa.</param>
/// <param name="Failure">Entregas fallidas, si el proveedor las informa.</param>
public sealed record PushSendResult(string State, string? TrackingId, long Success, long Failure);
