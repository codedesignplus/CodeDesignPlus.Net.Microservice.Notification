using CodeDesignPlus.Net.Microservice.Notification.Domain.Enums;

namespace CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.DataTransferObjects;

/// <summary>
/// El cuerpo con que el teléfono se registra. El identificador de la instalación va en la ruta y el usuario en el token.
/// </summary>
/// <param name="Platform">Servicio de push del sistema operativo (<c>fcmv1</c> o <c>1</c>).</param>
/// <param name="PushChannel">El token que el servicio de push le dio al teléfono.</param>
/// <param name="Tenants">Los tenants de la persona en el teléfono.</param>
public record RegisterDeviceDto(PushPlatform Platform, string PushChannel, List<Guid> Tenants);
