using CodeDesignPlus.Net.Microservice.Notification.Domain.Enums;
using CodeDesignPlus.Net.Microservice.Notification.Domain.Services;
using CodeDesignPlus.Net.Microservice.Notification.Infrastructure.Extensions;
using CodeDesignPlus.Net.Microservice.Notification.Infrastructure.Options;
using CodeDesignPlus.Net.Microservice.Notification.Infrastructure.Services;
using Microsoft.Azure.NotificationHubs;
using Newtonsoft.Json.Linq;

namespace CodeDesignPlus.Net.Microservice.Notification.Infrastructure.Test.Services;

/// <summary>
/// La push con Azure Notification Hubs: la plantilla FCM v1 de la instalación, el envío y el registro (pendings/776).
/// </summary>
public class NotificationHubsPushGatewayTest
{
    private static readonly Guid NotificationId = Guid.Parse("aa000000-0000-4000-8000-000000000001");
    private static readonly Guid Tenant = Guid.Parse("bb000000-0000-4000-8000-000000000002");

    private readonly Mock<INotificationHubClient> client = new();

    private static readonly PushNotificationsOptions Enabled = new()
    {
        Enable = true,
        ConnectionString = "Endpoint=sb://example.servicebus.windows.net/;SharedAccessKeyName=listen-send;SharedAccessKey=key",
        HubName = "hub",
        AndroidChannelId = "notices",
        AndroidSilentChannelId = "silent-notices",
        AndroidVisibility = "PRIVATE"
    };

    [Fact]
    public void BuildFcmV1Template_EnabledOptions_PutsTitleBodyChannelAndVisibility()
    {
        // Act
        var message = JObject.Parse(NotificationHubsPushGateway.BuildFcmV1Template(Enabled))["message"]!;

        // Assert
        Assert.Equal(
            ("$(title)", "$(body)", "$(channel)", "PRIVATE"),
            ((string?)message["notification"]!["title"], (string?)message["notification"]!["body"], (string?)message["android"]!["notification"]!["channel_id"], (string?)message["android"]!["notification"]!["visibility"]));
    }

    /// <summary>
    /// <c>data</c> lleva lo que la app necesita para abrir el aviso al tocarlo.
    /// </summary>
    [Fact]
    public void BuildFcmV1Template_EnabledOptions_CarriesTheNoticeInData()
    {
        // Act
        var data = (JObject)JObject.Parse(NotificationHubsPushGateway.BuildFcmV1Template(Enabled))["message"]!["data"]!;

        // Assert
        Assert.Equal(["notificationId", "tenant", "kind", "module", "aggregateId"], data.Properties().Select(x => x.Name));
    }

    [Theory]
    [InlineData(false, "silent-notices", "notices")]
    [InlineData(true, "silent-notices", "silent-notices")]
    [InlineData(true, "", "notices")]
    public void BuildProperties_Silent_ChoosesTheChannel(bool silent, string silentChannel, string expected)
    {
        // Arrange
        var options = new PushNotificationsOptions { AndroidChannelId = "notices", AndroidSilentChannelId = silentChannel };

        // Act
        var properties = NotificationHubsPushGateway.BuildProperties(new PushMessage(NotificationId, Tenant, "k", "t", "b", null, null, silent), options);

        // Assert
        Assert.Equal(expected, properties["channel"]);
    }

    [Fact]
    public void BuildFcmV1Template_NoVisibility_LeavesItToTheSystem()
    {
        // Arrange
        var options = new PushNotificationsOptions { Enable = true, AndroidChannelId = "notices" };

        // Act
        var android = JObject.Parse(NotificationHubsPushGateway.BuildFcmV1Template(options))["message"]!["android"]!["notification"]!;

        // Assert
        Assert.Null(android["visibility"]);
    }

    [Fact]
    public async Task UpsertInstallationAsync_FcmV1_SendsTagsAndTemplate()
    {
        // Arrange
        Installation? sent = null;

        client
            .Setup(x => x.CreateOrUpdateInstallationAsync(It.IsAny<Installation>(), It.IsAny<CancellationToken>()))
            .Callback<Installation, CancellationToken>((x, _) => sent = x)
            .Returns(Task.CompletedTask);

        // Act
        await BuildGateway().UpsertInstallationAsync(new PushInstallation("installation", PushPlatform.FcmV1, "fcm-token", ["u:1", "t:2"]), default);

        // Assert
        Assert.Equal(
            ("installation", NotificationPlatform.FcmV1, "fcm-token", "u:1 t:2", NotificationHubsPushGateway.BuildFcmV1Template(Enabled)),
            (sent!.InstallationId, sent.Platform, sent.PushChannel, string.Join(" ", sent.Tags), sent.Templates[NotificationHubsPushGateway.TemplateName].Body));
    }

    [Fact]
    public async Task DeleteInstallationAsync_InstallationId_DeletesIt()
    {
        // Act
        await BuildGateway().DeleteInstallationAsync("installation", default);

        // Assert
        client.Verify(x => x.DeleteInstallationAsync("installation", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SendAsync_Message_SendsItsPropertiesToTheExpression()
    {
        // Arrange
        IDictionary<string, string>? properties = null;

        client
            .Setup(x => x.SendTemplateNotificationAsync(It.IsAny<IDictionary<string, string>>(), "u:1 || u:2", It.IsAny<CancellationToken>()))
            .Callback<IDictionary<string, string>, string, CancellationToken>((x, _, _) => properties = x)
            .ReturnsAsync(Outcome("tracking"));

        // Act
        var result = await BuildGateway().SendAsync(new PushMessage(NotificationId, Tenant, "invoice.issued", "Title", "Body", null, null), "u:1 || u:2", default);

        // Assert
        Assert.Equal(
            ("tracking", "Title", "Body", NotificationId.ToString(), Tenant.ToString(), string.Empty),
            (result.TrackingId, properties!["title"], properties["body"], properties["notificationId"], properties["tenant"], properties["module"]));
    }

    [Fact]
    public void AddPushNotifications_Disabled_RegistersTheDisabledGateway()
    {
        // Arrange
        var services = new ServiceCollection().AddPushNotifications(Configuration(new() { ["PushNotifications:Enable"] = "false" }));

        // Act
        var gateway = services.BuildServiceProvider().GetRequiredService<IPushGateway>();

        // Assert
        Assert.False(gateway.IsEnabled);
    }

    [Fact]
    public void AddPushNotifications_Enabled_RegistersNotificationHubs()
    {
        // Arrange
        var services = new ServiceCollection().AddPushNotifications(Configuration(new()
        {
            ["PushNotifications:Enable"] = "true",
            ["PushNotifications:ConnectionString"] = Enabled.ConnectionString,
            ["PushNotifications:HubName"] = "hub",
            ["PushNotifications:AndroidChannelId"] = "notices"
        }));

        // Act
        var gateway = services.BuildServiceProvider().GetRequiredService<IPushGateway>();

        // Assert
        Assert.IsType<NotificationHubsPushGateway>(gateway);
    }

    /// <summary>
    /// Encendida sin canal, el arranque falla en vez de mandar avisos a un canal que la app no creó.
    /// </summary>
    [Fact]
    public void AddPushNotifications_EnabledWithoutChannel_FailsValidation()
    {
        // Arrange
        var services = new ServiceCollection().AddPushNotifications(Configuration(new()
        {
            ["PushNotifications:Enable"] = "true",
            ["PushNotifications:ConnectionString"] = Enabled.ConnectionString,
            ["PushNotifications:HubName"] = "hub"
        }));

        // Act
        var exception = Assert.Throws<OptionsValidationException>(() => services.BuildServiceProvider().GetRequiredService<IOptions<PushNotificationsOptions>>().Value);

        // Assert
        Assert.Contains(nameof(PushNotificationsOptions.AndroidChannelId), exception.Message);
    }

    /// <summary>
    /// El SDK no deja construir un resultado con datos: sus propiedades no tienen setter público.
    /// </summary>
    private static NotificationOutcome Outcome(string trackingId)
    {
        var outcome = new NotificationOutcome();

        typeof(NotificationOutcome).GetProperty(nameof(NotificationOutcome.TrackingId))!.SetValue(outcome, trackingId);
        typeof(NotificationOutcome).GetProperty(nameof(NotificationOutcome.State))!.SetValue(outcome, NotificationOutcomeState.Enqueued);

        return outcome;
    }

    private NotificationHubsPushGateway BuildGateway() => new(client.Object, Microsoft.Extensions.Options.Options.Create(Enabled));

    private static IConfiguration Configuration(Dictionary<string, string?> values) => new ConfigurationBuilder().AddInMemoryCollection(values).Build();
}
