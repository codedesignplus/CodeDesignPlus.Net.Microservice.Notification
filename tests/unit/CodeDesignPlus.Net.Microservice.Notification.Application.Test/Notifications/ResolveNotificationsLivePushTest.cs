using CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.ResolveNotifications;
using CodeDesignPlus.Net.Microservice.Notification.Domain.Constants;
using CodeDesignPlus.Net.Microservice.Notification.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace CodeDesignPlus.Net.Microservice.Notification.Application.Test.Notifications;

/// <summary>
/// Closing notices is announced live to whoever had them open, so their pending count drops without a reload.
/// </summary>
/// <remarks>
/// The event goes where each closed notice went when it was born (a user, the group of a role or the tenant group), once
/// per recipient, and it never undoes the close.
/// </remarks>
public class ResolveNotificationsLivePushTest
{
    private const string Kind = "expenses.expense_approval_required";
    private const string Module = "expenses";
    private const string ExpenseId = "b709b9ec-a9c7-4645-aed0-883f8dc1efb7";
    private const string CouncilRole = "20000000-0000-4000-8000-000000000003";
    private const string AuditorRole = "20000000-0000-4000-8000-000000000004";

    private static readonly Guid Tenant = Guid.Parse("bb000000-0000-4000-8000-000000000002");
    private static readonly Guid Approver = Guid.Parse("cc000000-0000-4000-8000-000000000003");
    private static readonly Guid FirstReader = Guid.Parse("dd000000-0000-4000-8000-000000000004");
    private static readonly Guid SecondReader = Guid.Parse("ee000000-0000-4000-8000-000000000005");
    private static readonly Instant Approved = Instant.FromUtc(2026, 10, 13, 16, 0);

    private readonly Mock<INotificationsRepository> repository = new();
    private readonly Mock<INotifierGateway> notifier = new();
    private readonly Mock<ILogger<ResolveNotificationsCommandHandler>> logger = new();

    [Fact]
    public async Task Resolve_NothingClosed_PushesNothing()
    {
        // Arrange
        Closes(ResolvedNotices.None);

        // Act
        var closed = await ResolveAsync();

        // Assert
        Assert.Equal(0, closed);
        notifier.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Resolve_SeveralNoticesOfTheSameUser_PushesOneEventWithTheirCount()
    {
        // Arrange
        Closes(new ResolvedNotices(3,
        [
            Audience.ForUsers([FirstReader]),
            Audience.ForUsers([FirstReader, SecondReader]),
            Audience.ForUsers([FirstReader, FirstReader])
        ]));

        // Act
        await ResolveAsync();

        // Assert
        notifier.Verify(x => x.SendToUserAsync(FirstReader, LiveEvents.NotificationResolved, Payload(3), It.IsAny<CancellationToken>()), Times.Once);
        notifier.Verify(x => x.SendToUserAsync(SecondReader, LiveEvents.NotificationResolved, Payload(1), It.IsAny<CancellationToken>()), Times.Once);
        notifier.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Resolve_NoticesAddressedToRoles_PushesOnceToEachRoleGroupOfTheTenant()
    {
        // Arrange
        Closes(new ResolvedNotices(2,
        [
            Audience.ForRoles([CouncilRole, AuditorRole]),
            Audience.ForRoles([CouncilRole.ToUpperInvariant()])
        ]));

        // Act
        await ResolveAsync();

        // Assert
        notifier.Verify(x => x.SendToGroupAsync(GroupConstants.BuildRoleGroupName(Tenant, CouncilRole), LiveEvents.NotificationResolved, Payload(2), It.IsAny<CancellationToken>()), Times.Once);
        notifier.Verify(x => x.SendToGroupAsync(GroupConstants.BuildRoleGroupName(Tenant, AuditorRole), LiveEvents.NotificationResolved, Payload(1), It.IsAny<CancellationToken>()), Times.Once);
        notifier.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Resolve_NoticesAddressedToTheTenant_BroadcastsOnceToThatTenant()
    {
        // Arrange
        Closes(new ResolvedNotices(2, [Audience.ForTenant(), Audience.ForTenant()]));

        // Act
        await ResolveAsync();

        // Assert
        notifier.Verify(x => x.BroadcastAsync(Tenant, LiveEvents.NotificationResolved, Payload(2), It.IsAny<CancellationToken>()), Times.Once);
        notifier.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Resolve_NoticeAddressedToOneUser_DoesNotReachTheRestOfTheTenant()
    {
        // Arrange
        Closes(new ResolvedNotices(1, [Audience.ForUsers([FirstReader])]));

        // Act
        await ResolveAsync();

        // Assert
        notifier.Verify(x => x.BroadcastAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        notifier.Verify(x => x.SendToGroupAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Resolve_HubFails_KeepsTheCloseLogsTheFailureAndStillPushesToTheOthers()
    {
        // Arrange
        Closes(new ResolvedNotices(2, [Audience.ForUsers([FirstReader]), Audience.ForUsers([SecondReader])]));

        notifier
            .Setup(x => x.SendToUserAsync(FirstReader, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("hub down"));

        // Act
        var closed = await ResolveAsync();

        // Assert
        Assert.Equal(2, closed);
        notifier.Verify(x => x.SendToUserAsync(SecondReader, LiveEvents.NotificationResolved, Payload(1), It.IsAny<CancellationToken>()), Times.Once);
        logger.Verify(x => x.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<InvalidOperationException>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    /// <summary>
    /// The contract the clients read: the event name and the serialized payload, field by field.
    /// </summary>
    [Fact]
    public void Contract_EventNameAndPayload_AreTheOnesTheClientsRead()
    {
        Assert.Equal("notification.resolved", LiveEvents.NotificationResolved);
        Assert.Equal(
            "{\"tenant\":\"bb000000-0000-4000-8000-000000000002\",\"module\":\"expenses\",\"aggregateId\":\"b709b9ec-a9c7-4645-aed0-883f8dc1efb7\",\"kinds\":[\"expenses.expense_approval_required\"],\"resolved\":3}",
            Payload(3));
    }

    private void Closes(ResolvedNotices resolved)
        => repository
            .Setup(x => x.ResolveAsync(Tenant, It.IsAny<IReadOnlyCollection<string>>(), Module, ExpenseId, Approver, Approved, It.IsAny<CancellationToken>()))
            .ReturnsAsync(resolved);

    private ValueTask<long> ResolveAsync()
        => new ResolveNotificationsCommandHandler(repository.Object, notifier.Object, logger.Object)
            .Handle(new ResolveNotificationsCommand(Tenant, [Kind], Module, ExpenseId, Approver, Approved), default);

    private static string Payload(long resolved)
        => $"{{\"tenant\":\"{Tenant}\",\"module\":\"{Module}\",\"aggregateId\":\"{ExpenseId}\",\"kinds\":[\"{Kind}\"],\"resolved\":{resolved}}}";
}
