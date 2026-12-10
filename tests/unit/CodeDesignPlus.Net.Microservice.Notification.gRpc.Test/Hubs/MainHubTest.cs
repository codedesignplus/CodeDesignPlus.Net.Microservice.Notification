using System.Collections.Generic;
using CodeDesignPlus.Net.Hangfire.Abstractions;
using CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.Notify;
using CodeDesignPlus.Net.Microservice.Notification.Domain.Repositories;
using CodeDesignPlus.Net.Microservice.Notification.Domain.Services;
using DomainAudience = CodeDesignPlus.Net.Microservice.Notification.Domain.ValueObjects.Audience;
using CodeDesignPlus.Net.Microservice.Notification.gRpc.Hubs;
using CodeDesignPlus.Net.Redis.Abstractions;
using CodeDesignPlus.Net.Security.Abstractions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NodaTime;

namespace CodeDesignPlus.Net.Microservice.Notification.gRpc.Test.Hubs;

/// <summary>
/// Los grupos de rol del hub: quién entra, y que solo el servidor puede meterlo.
/// </summary>
/// <remarks>
/// Lo dirigido a un rol se emite a <c>Tenant:{tenant}:Role:{role}</c>. Si el hub no une la conexión a ese grupo, el
/// aviso no llega en vivo y nada falla; si un cliente pudiera unirse solo, recibiría lo de un rol que no tiene.
/// </remarks>
public class MainHubTest
{
    private const string ConnectionId = "connection-1";

    private static readonly Guid Tenant = Guid.Parse("bb000000-0000-4000-8000-000000000002");
    private static readonly Guid User = Guid.Parse("cc000000-0000-4000-8000-000000000003");
    private static readonly Guid FirstRole = Guid.Parse("20000000-0000-4000-8000-00000000000a");
    private static readonly Guid SecondRole = Guid.Parse("20000000-0000-4000-8000-00000000000b");

    private readonly Mock<IUserContext> userContext = new();
    private readonly Mock<IRoleDirectory> roleDirectory = new();
    private readonly Mock<IGroupManager> groups = new();
    private readonly Mock<ILogger<MainHub>> logger = new();

    public MainHubTest()
    {
        userContext.SetupGet(x => x.Tenant).Returns(Tenant);
        userContext.SetupGet(x => x.IdUser).Returns(User);

        roleDirectory
            .Setup(x => x.GetRolesAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
    }

    [Fact]
    public async Task OnConnectedAsync_UserWithRolesInTenant_JoinsOneGroupPerRole()
    {
        // Arrange
        roleDirectory
            .Setup(x => x.GetRolesAsync(User, Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync([FirstRole.ToString(), SecondRole.ToString()]);

        // Act
        await BuildHub().OnConnectedAsync();

        // Assert
        VerifyJoined($"Tenant:{Tenant}", Times.Once());
        VerifyJoined($"Tenant:{Tenant}:Role:{FirstRole}", Times.Once());
        VerifyJoined($"Tenant:{Tenant}:Role:{SecondRole}", Times.Once());
        groups.Verify(x => x.AddToGroupAsync(ConnectionId, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
    }

    [Fact]
    public async Task OnConnectedAsync_RoleNotice_IsEmittedToTheGroupTheHubJoined()
    {
        // Arrange: el directorio devuelve el rol en mayúsculas y el emisor lo manda en minúsculas. SignalR distingue
        // mayúsculas en los nombres de grupo, así que los dos extremos tienen que construir el mismo.
        roleDirectory
            .Setup(x => x.GetRolesAsync(User, Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync([FirstRole.ToString().ToUpperInvariant()]);

        var joined = new List<string>();
        groups
            .Setup(x => x.AddToGroupAsync(ConnectionId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, CancellationToken>((_, group, _) => joined.Add(group))
            .Returns(Task.CompletedTask);

        var emitted = new List<string>();
        var notifier = new Mock<INotifierGateway>();
        notifier
            .Setup(x => x.SendToGroupAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, string, CancellationToken>((group, _, _, _) => emitted.Add(group))
            .Returns(Task.CompletedTask);

        var emitter = new NotifyCommandHandler(notifier.Object, Mock.Of<INotificationsRepository>(), Mock.Of<IPushGateway>(), Mock.Of<IJobService>(), NullLogger<NotifyCommandHandler>.Instance);
        var notice = new NotifyCommand(
            Guid.NewGuid(), Tenant, DomainAudience.ForRoles([FirstRole.ToString()]), "sample.kind", "Title", "Body",
            null, "{}", Guid.Empty, Instant.FromUtc(2026, 12, 2, 15, 0));

        // Act
        await BuildHub().OnConnectedAsync();
        await emitter.Handle(notice, CancellationToken.None);

        // Assert
        var group = Assert.Single(emitted);
        Assert.Contains(group, joined);
    }

    [Fact]
    public async Task OnConnectedAsync_RoleDirectoryFails_KeepsTheConnectionAndLogsAWarning()
    {
        // Arrange
        roleDirectory
            .Setup(x => x.GetRolesAsync(User, Tenant, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("role directory down"));

        // Act
        var exception = await Record.ExceptionAsync(() => BuildHub().OnConnectedAsync());

        // Assert
        Assert.Null(exception);
        VerifyJoined($"Tenant:{Tenant}", Times.Once());
        groups.Verify(x => x.AddToGroupAsync(ConnectionId, It.Is<string>(group => group.Contains(":Role:")), It.IsAny<CancellationToken>()), Times.Never);
        logger.Verify(
            x => x.Log(LogLevel.Warning, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<InvalidOperationException>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    /// <summary>
    /// Sin tenant y sin roles de plataforma, la conexión no entra a ningún grupo.
    /// </summary>
    [Fact]
    public async Task OnConnectedAsync_NoTenantAndNoPlatformRoles_JoinsNoGroup()
    {
        // Arrange
        userContext.SetupGet(x => x.Tenant).Returns(Guid.Empty);

        // Act
        await BuildHub().OnConnectedAsync();

        // Assert
        groups.Verify(x => x.AddToGroupAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Quien opera la plataforma se conecta sin tenant y entra al grupo de su rol de plataforma, el mismo al que se emite
    /// un aviso de plataforma dirigido a ese rol (pendings/796).
    /// </summary>
    [Fact]
    public async Task OnConnectedAsync_NoTenantWithPlatformRole_JoinsTheGroupAPlatformNoticeIsEmittedTo()
    {
        // Arrange
        userContext.SetupGet(x => x.Tenant).Returns(Guid.Empty);
        roleDirectory
            .Setup(x => x.GetRolesAsync(User, Guid.Empty, It.IsAny<CancellationToken>()))
            .ReturnsAsync([FirstRole.ToString()]);

        var joined = new List<string>();
        groups
            .Setup(x => x.AddToGroupAsync(ConnectionId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, CancellationToken>((_, group, _) => joined.Add(group))
            .Returns(Task.CompletedTask);

        var emitted = new List<string>();
        var notifier = new Mock<INotifierGateway>();
        notifier
            .Setup(x => x.SendToGroupAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, string, CancellationToken>((group, _, _, _) => emitted.Add(group))
            .Returns(Task.CompletedTask);

        var emitter = new NotifyCommandHandler(notifier.Object, Mock.Of<INotificationsRepository>(), Mock.Of<IPushGateway>(), Mock.Of<IJobService>(), NullLogger<NotifyCommandHandler>.Instance);
        var notice = new NotifyCommand(
            Guid.NewGuid(), Guid.Empty, DomainAudience.ForRoles([FirstRole.ToString().ToUpperInvariant()]), "sample.kind", "Title", "Body",
            null, "{}", Guid.Empty, Instant.FromUtc(2026, 12, 10, 15, 0));

        // Act
        await BuildHub().OnConnectedAsync();
        await emitter.Handle(notice, CancellationToken.None);

        // Assert
        Assert.Equal(joined, emitted);
    }

    [Theory]
    [InlineData("Role:20000000-0000-4000-8000-00000000000a")]
    [InlineData("role:20000000-0000-4000-8000-00000000000a")]
    [InlineData("ROLE:anything")]
    [InlineData("  Role:anything")]
    [InlineData("\tRoLe:anything ")]
    [InlineData("Role:")]
    public async Task JoinGroup_ReservedRolePrefix_IsRejected(string groupName)
    {
        // Act
        var exception = await Assert.ThrowsAsync<HubException>(() => BuildHub().JoinGroup(groupName));

        // Assert
        Assert.Contains("reserved", exception.Message);
        groups.Verify(x => x.AddToGroupAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("Role:20000000-0000-4000-8000-00000000000a")]
    [InlineData("role:anything")]
    [InlineData("  ROLE:anything")]
    public async Task LeaveGroup_ReservedRolePrefix_IsRejected(string groupName)
    {
        // Act
        var exception = await Assert.ThrowsAsync<HubException>(() => BuildHub().LeaveGroup(groupName));

        // Assert
        Assert.Contains("reserved", exception.Message);
        groups.Verify(x => x.RemoveFromGroupAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("assembly-42")]
    [InlineData("roles-board")]
    [InlineData("Role")]
    public async Task JoinGroup_OrdinaryGroup_JoinsItQualifiedWithTheTenant(string groupName)
    {
        // Act
        await BuildHub().JoinGroup(groupName);

        // Assert
        VerifyJoined($"Tenant:{Tenant}:{groupName}", Times.Once());
    }

    [Fact]
    public async Task LeaveGroup_OrdinaryGroup_LeavesItQualifiedWithTheTenant()
    {
        // Act
        await BuildHub().LeaveGroup("assembly-42");

        // Assert
        groups.Verify(x => x.RemoveFromGroupAsync(ConnectionId, $"Tenant:{Tenant}:assembly-42", It.IsAny<CancellationToken>()), Times.Once);
    }

    private void VerifyJoined(string group, Times times) =>
        groups.Verify(x => x.AddToGroupAsync(ConnectionId, group, It.IsAny<CancellationToken>()), times);

    /// <summary>
    /// El hub con su conexión y sus grupos simulados. Redis y Hangfire van sin configurar: la reentrega de pendientes
    /// no es lo que se prueba aquí y el hub ya tolera que Redis no responda.
    /// </summary>
    private MainHub BuildHub()
    {
        var connection = new Mock<HubCallerContext>();
        connection.SetupGet(x => x.ConnectionId).Returns(ConnectionId);
        connection.SetupGet(x => x.ConnectionAborted).Returns(CancellationToken.None);

        return new MainHub(userContext.Object, Mock.Of<IJobService>(), Mock.Of<IRedisFactory>(), roleDirectory.Object, logger.Object)
        {
            Context = connection.Object,
            Groups = groups.Object
        };
    }
}
