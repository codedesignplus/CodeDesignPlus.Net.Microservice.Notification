using CodeDesignPlus.Net.Microservice.Notification.Domain.Enums;

namespace CodeDesignPlus.Net.Microservice.Notification.Domain.Services;

/// <summary>
/// Un teléfono registrado para recibir avisos por push, con las etiquetas que calculó el servidor.
/// </summary>
/// <param name="InstallationId">Identificador que el teléfono genera una vez y conserva.</param>
/// <param name="Platform">Servicio de push del sistema operativo.</param>
/// <param name="PushChannel">El token que el servicio de push le dio al teléfono.</param>
/// <param name="Tags">Etiquetas de la instalación: el usuario, sus tenants y sus roles en cada uno.</param>
public sealed record PushInstallation(string InstallationId, PushPlatform Platform, string PushChannel, IReadOnlyList<string> Tags);
