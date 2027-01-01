using System.Diagnostics;
using CodeDesignPlus.Net.Exceptions.Guards;
using CodeDesignPlus.Net.Microservice.Notification.Domain.Enums;
using CodeDesignPlus.Net.Microservice.Notification.Domain.Services;
using CodeDesignPlus.Net.Microservice.Notification.Infrastructure.Options;
using Microsoft.Azure.NotificationHubs;
using Newtonsoft.Json.Linq;

namespace CodeDesignPlus.Net.Microservice.Notification.Infrastructure.Services;

/// <summary>
/// La push con Azure Notification Hubs: guarda las instalaciones con su plantilla y envía por etiquetas.
/// </summary>
/// <remarks>
/// El envío es de plantilla: el servidor manda solo las propiedades del aviso y el hub las vuelca en la plantilla de
/// cada instalación. Por eso cuando llegue iOS basta con añadir la plantilla de APNs al registrar; el envío no cambia.
/// </remarks>
public sealed class NotificationHubsPushGateway(INotificationHubClient client, IOptions<PushNotificationsOptions> options) : IPushGateway
{
    /// <summary>
    /// Nombre de la plantilla en la instalación. Hay una por instalación: la de su plataforma.
    /// </summary>
    public const string TemplateName = "notice";

    /// <summary>
    /// La plataforma del hub que corresponde a cada plataforma del dominio. Hoy solo Android; iOS entra con su plantilla.
    /// </summary>
    private static readonly Dictionary<PushPlatform, NotificationPlatform> Platforms = new()
    {
        [PushPlatform.FcmV1] = NotificationPlatform.FcmV1
    };

    /// <summary>
    /// La plantilla FCM v1 de las instalaciones Android, armada una sola vez con la configuración.
    /// </summary>
    private readonly string fcmV1Template = BuildFcmV1Template(options.Value);

    /// <inheritdoc />
    public bool IsEnabled => true;

    /// <inheritdoc />
    public Task UpsertInstallationAsync(PushInstallation installation, CancellationToken cancellationToken)
    {
        InfrastructureGuard.IsFalse(Platforms.TryGetValue(installation.Platform, out var platform), Errors.PushPlatformIsNotSupported);

        var target = new Installation
        {
            InstallationId = installation.InstallationId,
            Platform = platform,
            PushChannel = installation.PushChannel,
            Tags = [.. installation.Tags],
            Templates = new Dictionary<string, InstallationTemplate>
            {
                [TemplateName] = new() { Body = fcmV1Template }
            }
        };

        return client.CreateOrUpdateInstallationAsync(target, cancellationToken);
    }

    /// <inheritdoc />
    public Task DeleteInstallationAsync(string installationId, CancellationToken cancellationToken) => client.DeleteInstallationAsync(installationId, cancellationToken);

    /// <inheritdoc />
    public async Task<PushSendResult> SendAsync(PushMessage message, string tagExpression, CancellationToken cancellationToken)
    {
        var outcome = await client.SendTemplateNotificationAsync(BuildProperties(message, options.Value), tagExpression, cancellationToken);

        // El plan Basic no tiene telemetría por mensaje: el TrackingId es lo único con que el soporte de Azure puede
        // seguir un envío, así que va también en la traza.
        Activity.Current?.SetTag("push.tracking_id", outcome.TrackingId);
        Activity.Current?.SetTag("push.state", outcome.State.ToString());

        return new PushSendResult(outcome.State.ToString(), outcome.TrackingId, outcome.Success, outcome.Failure);
    }

    /// <summary>
    /// Arma la plantilla FCM v1 de una instalación Android.
    /// </summary>
    /// <remarks>
    /// Es el objeto <c>message</c> de la API HTTP v1 de FCM sin el token, con expresiones <c>$(prop)</c> en los valores
    /// de texto (https://learn.microsoft.com/azure/notification-hubs/firebase-migration-sdk y
    /// https://learn.microsoft.com/azure/notification-hubs/notification-hubs-templates-cross-platform-push-messages).
    /// Se arma como JSON y no concatenando texto para que lo configurado no pueda romper el documento.
    /// <c>data</c> solo admite texto, así que todos sus valores son cadenas; una propiedad ausente queda vacía.
    /// </remarks>
    /// <param name="options">La configuración con la visibilidad de Android.</param>
    /// <returns>El cuerpo de la plantilla.</returns>
    public static string BuildFcmV1Template(PushNotificationsOptions options)
    {
        // El canal decide si suena, así que lo pone cada envío y no la plantilla.
        var androidNotification = new JObject { ["channel_id"] = Expression(PushProperties.Channel) };

        if (!string.IsNullOrEmpty(options.AndroidVisibility))
        {
            androidNotification["visibility"] = options.AndroidVisibility;
        }

        var template = new JObject
        {
            ["message"] = new JObject
            {
                ["notification"] = new JObject
                {
                    ["title"] = Expression(PushProperties.Title),
                    ["body"] = Expression(PushProperties.Body)
                },
                ["android"] = new JObject
                {
                    ["notification"] = androidNotification
                },
                ["data"] = new JObject
                {
                    [PushProperties.NotificationId] = Expression(PushProperties.NotificationId),
                    [PushProperties.Tenant] = Expression(PushProperties.Tenant),
                    [PushProperties.Kind] = Expression(PushProperties.Kind),
                    [PushProperties.Module] = Expression(PushProperties.Module),
                    [PushProperties.AggregateId] = Expression(PushProperties.AggregateId)
                }
            }
        };

        return template.ToString(Newtonsoft.Json.Formatting.None);
    }

    /// <summary>
    /// Las propiedades que el hub vuelca en la plantilla de cada instalación.
    /// </summary>
    /// <param name="message">El aviso.</param>
    /// <param name="options">La configuración con los canales de Android.</param>
    /// <returns>Las propiedades, todas presentes aunque estén vacías.</returns>
    public static Dictionary<string, string> BuildProperties(PushMessage message, PushNotificationsOptions options) => new()
    {
        [PushProperties.Title] = message.Title,
        [PushProperties.Body] = message.Body,
        [PushProperties.Channel] = (message.Silent && !string.IsNullOrEmpty(options.AndroidSilentChannelId) ? options.AndroidSilentChannelId : options.AndroidChannelId) ?? string.Empty,
        [PushProperties.NotificationId] = message.NotificationId.ToString(),
        [PushProperties.Tenant] = message.Tenant.ToString(),
        [PushProperties.Kind] = message.Kind,
        [PushProperties.Module] = message.Module ?? string.Empty,
        [PushProperties.AggregateId] = message.AggregateId ?? string.Empty
    };

    private static string Expression(string property) => $"$({property})";

    /// <summary>
    /// Los nombres de las propiedades de la plantilla, que son también las claves de <c>data</c> que lee la app (menos el canal).
    /// </summary>
    public static class PushProperties
    {
        /// <summary>
        /// Título del aviso.
        /// </summary>
        public const string Title = "title";

        /// <summary>
        /// Cuerpo del aviso.
        /// </summary>
        public const string Body = "body";

        /// <summary>
        /// Canal de Android en el que se muestra.
        /// </summary>
        public const string Channel = "channel";

        /// <summary>
        /// Identificador del aviso en la bandeja.
        /// </summary>
        public const string NotificationId = "notificationId";

        /// <summary>
        /// Tenant del aviso.
        /// </summary>
        public const string Tenant = "tenant";

        /// <summary>
        /// Tipo del aviso.
        /// </summary>
        public const string Kind = "kind";

        /// <summary>
        /// Módulo del recurso al que lleva el aviso.
        /// </summary>
        public const string Module = "module";

        /// <summary>
        /// Agregado al que lleva el aviso.
        /// </summary>
        public const string AggregateId = "aggregateId";
    }
}
