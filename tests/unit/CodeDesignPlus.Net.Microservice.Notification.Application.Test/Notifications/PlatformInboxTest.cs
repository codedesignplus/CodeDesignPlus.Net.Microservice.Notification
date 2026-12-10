using CodeDesignPlus.Net.Core.Abstractions.Models.Pager;
using CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.MarkAsRead;
using CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Queries.GetInbox;
using CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Queries.GetUnreadCount;
using CodeDesignPlus.Net.Microservice.Notification.Domain.ValueObjects;

namespace CodeDesignPlus.Net.Microservice.Notification.Application.Test.Notifications;

/// <summary>
/// La campana de quien opera la plataforma: entra sin tenant y lee los avisos de plataforma con sus roles de plataforma
/// (pendings/796).
/// </summary>
public class PlatformInboxTest
{
    private const string PlatformRole = "20000000-0000-0000-0000-000000000010";

    private static readonly Guid Operator = Guid.Parse("cc000000-0000-4000-8000-000000000010");
    private static readonly Guid NoticeId = Guid.Parse("aa000000-0000-4000-8000-000000000010");

    private readonly Mock<INotificationsRepository> repository = new();
    private readonly Mock<INotificationReadRepository> reads = new();
    private readonly Mock<IUserContext> user = new();
    private readonly Mock<IRoleDirectory> directory = new();

    public PlatformInboxTest()
    {
        user.SetupGet(x => x.Tenant).Returns(Guid.Empty);
        user.SetupGet(x => x.IdUser).Returns(Operator);

        directory.Setup(x => x.GetRolesAsync(Operator, Guid.Empty, It.IsAny<CancellationToken>())).ReturnsAsync([PlatformRole]);
    }

    [Fact]
    public async Task GetInbox_NoTenant_ReadsThePlatformNoticesWithThePlatformRoles()
    {
        // Arrange
        var notice = NotificationsAggregate.CreateNotice(NoticeId, Audience.ForRoles([PlatformRole]), "support.alert_fired", "Alerta", "Texto", null, null, Guid.Empty, Guid.Empty, Instant.FromUtc(2026, 12, 10, 15, 0));

        reads.Setup(x => x.GetReadIdsAsync(Guid.Empty, Operator, It.IsAny<IEnumerable<Guid>>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        repository
            .Setup(x => x.GetInboxAsync(Guid.Empty, Operator, new[] { PlatformRole }, It.IsAny<C.Criteria>(), null, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Pagination<NotificationsAggregate>.Create([notice], 1, 10, 0));

        // Act
        var inbox = await new GetInboxQueryHandler(repository.Object, reads.Object, user.Object, directory.Object).Handle(new GetInboxQuery(new C.Criteria(), false), default);

        // Assert
        Assert.Equal(NoticeId, Assert.Single(inbox.Data).Id);
    }

    [Fact]
    public async Task GetUnreadCount_NoTenant_CountsWithThePlatformRoles()
    {
        // Arrange
        reads.Setup(x => x.GetAllReadIdsAsync(Guid.Empty, Operator, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        repository.Setup(x => x.CountPendingAsync(Guid.Empty, Operator, new[] { PlatformRole }, It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>())).ReturnsAsync(2);

        // Act
        var count = await new GetUnreadCountQueryHandler(repository.Object, reads.Object, user.Object, directory.Object).Handle(new GetUnreadCountQuery(), default);

        // Assert
        Assert.Equal(2, count);
    }

    [Fact]
    public async Task MarkAsRead_NoTenant_StoresTheReceiptWithoutTenant()
    {
        // Arrange
        NotificationReadAggregate? receipt = null;

        reads.Setup(x => x.MarkAsReadAsync(It.IsAny<NotificationReadAggregate>(), It.IsAny<CancellationToken>())).Callback<NotificationReadAggregate, CancellationToken>((x, _) => receipt = x).Returns(Task.CompletedTask);

        // Act
        await new MarkAsReadCommandHandler(reads.Object, user.Object).Handle(new MarkAsReadCommand(NoticeId), default);

        // Assert
        Assert.Equal((NoticeId, Operator, Guid.Empty), (receipt!.NotificationId, receipt.UserId, receipt.Tenant));
    }
}
