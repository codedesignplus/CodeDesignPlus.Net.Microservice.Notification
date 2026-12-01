namespace CodeDesignPlus.Net.Microservice.Notification.Domain.Enums;

/// <summary>
/// El servicio de push del sistema operativo con el que se registra un teléfono.
/// </summary>
/// <remarks>
/// Es un enum y no un catálogo, y pasa las tres pruebas de la regla 27:
/// <list type="number">
/// <item>Cada valor exige su propia plantilla de mensaje en la instalación (FCM v1 y APNs no comparten formato), así
/// que añadir uno obliga a escribir código.</item>
/// <item>La lista la deciden los fabricantes de los sistemas operativos, no un usuario de la plataforma.</item>
/// <item>Nadie de fuera del equipo puede necesitar añadir una plataforma sin que se escriba su plantilla.</item>
/// </list>
/// </remarks>
public enum PushPlatform
{
    /// <summary>
    /// Firebase Cloud Messaging con la API HTTP v1 (Android).
    /// </summary>
    FcmV1 = 1
}
