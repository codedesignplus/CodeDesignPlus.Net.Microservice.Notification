using CodeDesignPlus.Net.Microservice.Notification.Domain.Services;
using CodeDesignPlus.Net.Microservice.Notification.Infrastructure.Options;
using CodeDesignPlus.Net.Microservice.Notification.Infrastructure.Services;
using Microsoft.Azure.NotificationHubs;

namespace CodeDesignPlus.Net.Microservice.Notification.Infrastructure.Extensions;

/// <summary>
/// Registro de la push al teléfono.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registra <see cref="IPushGateway"/> según la sección <c>PushNotifications</c>.
    /// </summary>
    /// <remarks>
    /// Sin la sección, o con <c>Enable</c> en <c>false</c>, se registra la push apagada: nada se conecta a Azure y
    /// nada se registra ni se envía. Encendida, las opciones se validan al arrancar, así que una cadena o un canal que
    /// falten tumban el arranque en vez de perder avisos en silencio.
    /// </remarks>
    /// <param name="services">La colección de servicios.</param>
    /// <param name="configuration">La configuración de la aplicación.</param>
    /// <returns>La misma colección, para encadenar.</returns>
    public static IServiceCollection AddPushNotifications(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var section = configuration.GetSection(PushNotificationsOptions.Section);

        services
            .AddOptions<PushNotificationsOptions>()
            .Bind(section)
            .ValidateOnStart();

        services.AddSingleton<IValidateOptions<PushNotificationsOptions>, PushNotificationsOptionsValidator>();

        var options = section.Get<PushNotificationsOptions>() ?? new PushNotificationsOptions();

        if (!options.Enable)
        {
            services.AddSingleton<IPushGateway, DisabledPushGateway>();

            return services;
        }

        services.AddSingleton<INotificationHubClient>(sp =>
        {
            var value = sp.GetRequiredService<IOptions<PushNotificationsOptions>>().Value;

            return NotificationHubClient.CreateClientFromConnectionString(value.ConnectionString, value.HubName);
        });

        services.AddSingleton<IPushGateway, NotificationHubsPushGateway>();

        return services;
    }
}
