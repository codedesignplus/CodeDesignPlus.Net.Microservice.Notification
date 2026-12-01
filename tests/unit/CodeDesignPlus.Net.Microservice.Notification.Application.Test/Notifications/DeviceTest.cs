using RegisterDeviceValidator = CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.RegisterDevice.Validator;
using CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.RegisterDevice;
using CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.UnregisterDevice;
using CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.DataTransferObjects;
using CodeDesignPlus.Net.Microservice.Notification.Domain.Enums;

namespace CodeDesignPlus.Net.Microservice.Notification.Application.Test.Notifications;

/// <summary>
/// El registro del teléfono: el usuario sale del token y las etiquetas las calcula el servidor (pendings/776).
/// </summary>
public class DeviceTest
{
    private const string AdministrationRole = "20000000-0000-0000-0000-000000000001";
    private const string ResidentRole = "20000000-0000-0000-0000-000000000005";

    private static readonly Guid InstallationId = Guid.Parse("ff000000-0000-4000-8000-000000000001");
    private static readonly Guid Tenant = Guid.Parse("bb000000-0000-4000-8000-000000000002");
    private static readonly Guid OtherTenant = Guid.Parse("bb000000-0000-4000-8000-000000000003");
    private static readonly Guid ForeignTenant = Guid.Parse("bb000000-0000-4000-8000-000000000004");
    private static readonly Guid User = Guid.Parse("cc000000-0000-4000-8000-000000000003");

    private readonly Mock<IPushGateway> pushGateway = new();
    private readonly Mock<IRoleDirectory> roleDirectory = new();
    private readonly Mock<IUserContext> user = new();
    private PushInstallation? registered;

    public DeviceTest()
    {
        pushGateway.SetupGet(x => x.IsEnabled).Returns(true);
        pushGateway
            .Setup(x => x.UpsertInstallationAsync(It.IsAny<PushInstallation>(), It.IsAny<CancellationToken>()))
            .Callback<PushInstallation, CancellationToken>((x, _) => registered = x)
            .Returns(Task.CompletedTask);

        user.SetupGet(x => x.IdUser).Returns(User);
        user.SetupGet(x => x.Tenant).Returns(Tenant);

        roleDirectory.Setup(x => x.GetRolesAsync(User, Tenant, It.IsAny<CancellationToken>())).ReturnsAsync([AdministrationRole]);
        roleDirectory.Setup(x => x.GetRolesAsync(User, OtherTenant, It.IsAny<CancellationToken>())).ReturnsAsync([ResidentRole]);
        roleDirectory.Setup(x => x.GetRolesAsync(User, ForeignTenant, It.IsAny<CancellationToken>())).ReturnsAsync([]);
    }

    [Fact]
    public async Task RegisterDevice_TwoTenants_TagsUserTenantsAndRoles()
    {
        // Act
        await BuildRegisterHandler().Handle(Register(Tenant, OtherTenant), default);

        // Assert
        Assert.Equal([$"u:{User}", $"t:{Tenant}", $"t:{Tenant}:r:{AdministrationRole}", $"t:{OtherTenant}", $"t:{OtherTenant}:r:{ResidentRole}"], registered!.Tags);
    }

    /// <summary>
    /// Poner un tenant ajeno en la lista no suscribe a nadie a sus avisos.
    /// </summary>
    [Fact]
    public async Task RegisterDevice_TenantWithoutRole_IsDiscarded()
    {
        // Act
        await BuildRegisterHandler().Handle(Register(Tenant, ForeignTenant), default);

        // Assert
        Assert.DoesNotContain(registered!.Tags, x => x.Contains(ForeignTenant.ToString()));
    }

    [Fact]
    public async Task RegisterDevice_ValidRequest_RegistersTheTokenUnderTheInstallationId()
    {
        // Act
        await BuildRegisterHandler().Handle(Register(Tenant), default);

        // Assert
        Assert.Equal((InstallationId.ToString(), PushPlatform.FcmV1, "fcm-token"), (registered!.InstallationId, registered.Platform, registered.PushChannel));
    }

    [Fact]
    public async Task RegisterDevice_PushDisabled_RegistersNothing()
    {
        // Arrange
        pushGateway.SetupGet(x => x.IsEnabled).Returns(false);

        // Act
        await BuildRegisterHandler().Handle(Register(Tenant), default);

        // Assert
        Assert.Null(registered);
        roleDirectory.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task UnregisterDevice_ValidRequest_DeletesTheInstallation()
    {
        // Act
        await BuildUnregisterHandler().Handle(new UnregisterDeviceCommand(InstallationId), default);

        // Assert
        pushGateway.Verify(x => x.DeleteInstallationAsync(InstallationId.ToString(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UnregisterDevice_PushDisabled_DeletesNothing()
    {
        // Arrange
        pushGateway.SetupGet(x => x.IsEnabled).Returns(false);

        // Act
        await BuildUnregisterHandler().Handle(new UnregisterDeviceCommand(InstallationId), default);

        // Assert
        pushGateway.Verify(x => x.DeleteInstallationAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public void Validate_MoreTenantsThanTags_IsInvalid()
    {
        // Arrange
        var tenants = Enumerable.Range(1, 61).Select(x => Guid.Parse($"ee000000-0000-4000-8000-{x:D12}")).ToList();

        // Act
        var result = new RegisterDeviceValidator().Validate(new RegisterDeviceCommand(InstallationId, PushPlatform.FcmV1, "fcm-token", tenants));

        // Assert
        Assert.False(result.IsValid);
    }

    [Fact]
    public void Validate_UnknownPlatform_IsInvalid()
    {
        // Act
        var result = new RegisterDeviceValidator().Validate(new RegisterDeviceCommand(InstallationId, 0, "fcm-token", [Tenant]));

        // Assert
        Assert.False(result.IsValid);
    }

    /// <summary>
    /// La app manda la plataforma como texto, <c>"fcmv1"</c>, y el cuerpo lo lee Newtonsoft.
    /// </summary>
    [Fact]
    public void Deserialize_PlatformAsLowercaseText_ReadsFcmV1()
    {
        // Act
        var dto = Newtonsoft.Json.JsonConvert.DeserializeObject<RegisterDeviceDto>($$"""{ "platform": "fcmv1", "pushChannel": "fcm-token", "tenants": ["{{Tenant}}"] }""");

        // Assert
        Assert.Equal(PushPlatform.FcmV1, dto!.Platform);
    }

    private RegisterDeviceCommandHandler BuildRegisterHandler() => new(pushGateway.Object, roleDirectory.Object, user.Object, NullLogger<RegisterDeviceCommandHandler>.Instance);

    private UnregisterDeviceCommandHandler BuildUnregisterHandler() => new(pushGateway.Object, user.Object, NullLogger<UnregisterDeviceCommandHandler>.Instance);

    private static RegisterDeviceCommand Register(params Guid[] tenants) => new(InstallationId, PushPlatform.FcmV1, "fcm-token", [.. tenants]);
}
