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
    private const string PlatformRole = "20000000-0000-0000-0000-000000000010";

    private static readonly Guid InstallationId = Guid.Parse("ff000000-0000-4000-8000-000000000001");
    private static readonly Guid Tenant = Guid.Parse("bb000000-0000-4000-8000-000000000002");
    private static readonly Guid OtherTenant = Guid.Parse("bb000000-0000-4000-8000-000000000003");
    private static readonly Guid ForeignTenant = Guid.Parse("bb000000-0000-4000-8000-000000000004");
    private static readonly Guid User = Guid.Parse("cc000000-0000-4000-8000-000000000003");

    private readonly Mock<IPushGateway> pushGateway = new();
    private readonly Mock<IRoleDirectory> roleDirectory = new();
    private readonly Mock<IUserContext> user = new();
    private readonly Mock<IOperatorContext> operatorContext = new();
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
        roleDirectory.Setup(x => x.GetRolesAsync(User, Guid.Empty, It.IsAny<CancellationToken>())).ReturnsAsync([]);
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

    /// <summary>
    /// Quien opera la plataforma registra el teléfono sin ningún tenant y queda con su persona y su rol de plataforma,
    /// calculados en el servidor (pendings/796).
    /// </summary>
    [Fact]
    public async Task RegisterDevice_NoTenantWithPlatformRole_TagsUserAndPlatformRole()
    {
        // Arrange
        user.SetupGet(x => x.Tenant).Returns(Guid.Empty);
        roleDirectory.Setup(x => x.GetRolesAsync(User, Guid.Empty, It.IsAny<CancellationToken>())).ReturnsAsync([PlatformRole]);

        // Act
        await BuildRegisterHandler().Handle(Register(), default);

        // Assert
        Assert.Equal([$"u:{User}", $"p:r:{PlatformRole}"], registered!.Tags);
    }

    /// <summary>
    /// Con tenants, el rol de plataforma se suma a las etiquetas de cada tenant sin quitarles nada.
    /// </summary>
    [Fact]
    public async Task RegisterDevice_TenantAndPlatformRole_KeepsTheTenantTags()
    {
        // Arrange
        roleDirectory.Setup(x => x.GetRolesAsync(User, Guid.Empty, It.IsAny<CancellationToken>())).ReturnsAsync([PlatformRole]);

        // Act
        await BuildRegisterHandler().Handle(Register(Tenant), default);

        // Assert
        Assert.Equal([$"u:{User}", $"p:r:{PlatformRole}", $"t:{Tenant}", $"t:{Tenant}:r:{AdministrationRole}"], registered!.Tags);
    }

    /// <summary>
    /// Sin roles de plataforma ni tenants, el teléfono solo recibe lo dirigido a la persona.
    /// </summary>
    [Fact]
    public async Task RegisterDevice_NoTenantNoPlatformRole_TagsOnlyTheUser()
    {
        // Arrange
        user.SetupGet(x => x.Tenant).Returns(Guid.Empty);

        // Act
        await BuildRegisterHandler().Handle(Register(), default);

        // Assert
        Assert.Equal([$"u:{User}"], registered!.Tags);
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

    /// <summary>
    /// Con el token de operación el teléfono queda con la persona de ese proveedor y sus audiencias de operación, sin
    /// tenants aunque la petición los traiga y sin preguntarle nada al directorio de roles de la plataforma (pendings/796).
    /// </summary>
    [Fact]
    public async Task RegisterDevice_OperatorToken_TagsOperatorAndItsRoles()
    {
        // Arrange
        var operatorId = Guid.Parse("dd000000-0000-4000-8000-000000000005");

        operatorContext.SetupGet(x => x.IsOperator).Returns(true);
        operatorContext.SetupGet(x => x.UserId).Returns(operatorId);
        operatorContext.SetupGet(x => x.Roles).Returns(["HelpDesk"]);

        // Act
        await BuildRegisterHandler().Handle(Register(Tenant), default);

        // Assert
        Assert.Equal([$"u:{operatorId}", "op:HelpDesk"], registered!.Tags);
    }

    [Fact]
    public async Task RegisterDevice_OperatorToken_DoesNotAskThePlatformRoles()
    {
        // Arrange
        operatorContext.SetupGet(x => x.IsOperator).Returns(true);
        operatorContext.SetupGet(x => x.UserId).Returns(Guid.NewGuid());
        operatorContext.SetupGet(x => x.Roles).Returns(["HelpDesk"]);

        // Act
        await BuildRegisterHandler().Handle(Register(Tenant), default);

        // Assert
        roleDirectory.Verify(x => x.GetRolesAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RegisterDevice_OperatorWithoutIdentifier_Throws()
    {
        // Arrange
        operatorContext.SetupGet(x => x.IsOperator).Returns(true);
        operatorContext.SetupGet(x => x.UserId).Returns(Guid.Empty);
        operatorContext.SetupGet(x => x.Roles).Returns(["HelpDesk"]);

        // Act
        var exception = await Assert.ThrowsAsync<CodeDesignPlus.Net.Exceptions.CodeDesignPlusException>(async () => await BuildRegisterHandler().Handle(Register(), default));

        // Assert
        Assert.Equal(CodeDesignPlus.Net.Microservice.Notification.Application.Errors.OperatorWithoutIdentifier.Code, exception.Code);
    }

    private RegisterDeviceCommandHandler BuildRegisterHandler() => new(pushGateway.Object, roleDirectory.Object, user.Object, operatorContext.Object, NullLogger<RegisterDeviceCommandHandler>.Instance);

    private UnregisterDeviceCommandHandler BuildUnregisterHandler() => new(pushGateway.Object, user.Object, NullLogger<UnregisterDeviceCommandHandler>.Instance);

    private static RegisterDeviceCommand Register(params Guid[] tenants) => new(InstallationId, PushPlatform.FcmV1, "fcm-token", [.. tenants]);
}
