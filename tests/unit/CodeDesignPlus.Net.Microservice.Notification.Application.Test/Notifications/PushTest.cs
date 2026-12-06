using System.Linq.Expressions;
using CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.Notify;
using CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.SendPush;
using CodeDesignPlus.Net.Microservice.Notification.Domain.ValueObjects;
using Hangfire;
using Hangfire.Common;
using Hangfire.Storage;
using Mediator;

namespace CodeDesignPlus.Net.Microservice.Notification.Application.Test.Notifications;

/// <summary>
/// La push al teléfono sale de un job encolado después de guardar el aviso, y el job la reparte por etiquetas
/// (pendings/776).
/// </summary>
public class PushTest
{
    private const string Kind = "expenses.expense_approval_required";

    private static readonly Guid Id = Guid.Parse("aa000000-0000-4000-8000-000000000001");
    private static readonly Guid Tenant = Guid.Parse("bb000000-0000-4000-8000-000000000002");
    private static readonly Guid Owner = Guid.Parse("cc000000-0000-4000-8000-000000000003");
    private static readonly Guid Approver = Guid.Parse("dd000000-0000-4000-8000-000000000004");
    private static readonly Instant Requested = Instant.FromUtc(2026, 10, 13, 15, 0);
    private static readonly Instant Approved = Instant.FromUtc(2026, 10, 13, 16, 0);

    private readonly Mock<INotifierGateway> notifier = new();
    private readonly Mock<INotificationsRepository> repository = new();
    private readonly Mock<IPushGateway> pushGateway = new();
    private readonly Mock<IJobService> jobService = new();

    public PushTest()
    {
        pushGateway.SetupGet(x => x.IsEnabled).Returns(true);
        pushGateway
            .Setup(x => x.SendAsync(It.IsAny<PushMessage>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PushSendResult("Enqueued", "tracking", 0, 0));
    }

    // ── Encolado ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Notify_NoticeWithTenant_EnqueuesThePush()
    {
        // Act
        await BuildNotifyHandler().Handle(Notice(Tenant, Audience.ForUsers([Owner])), default);

        // Assert
        jobService.Verify(x => x.Enqueue(It.IsAny<Expression<Action<IMediator>>>()), Times.Once);
    }

    /// <summary>
    /// El job se encola después de guardar: si la push falla, el aviso ya está en la bandeja.
    /// </summary>
    [Fact]
    public async Task Notify_NoticeWithTenant_EnqueuesAfterSaving()
    {
        // Arrange
        var calls = new List<string>();

        repository.Setup(x => x.CreateAsync(It.IsAny<NotificationsAggregate>(), It.IsAny<CancellationToken>())).Callback(() => calls.Add("save")).Returns(Task.CompletedTask);
        jobService.Setup(x => x.Enqueue(It.IsAny<Expression<Action<IMediator>>>())).Callback(() => calls.Add("enqueue")).Returns("job");

        // Act
        await BuildNotifyHandler().Handle(Notice(Tenant, Audience.ForUsers([Owner])), default);

        // Assert
        Assert.Equal(["save", "enqueue"], calls);
    }

    /// <summary>
    /// Un aviso de plataforma no tiene tenant: se guarda, pero no va por push.
    /// </summary>
    [Fact]
    public async Task Notify_PlatformNoticeWithoutTenant_DoesNotEnqueue()
    {
        // Act
        await BuildNotifyHandler().Handle(Notice(Guid.Empty, Audience.ForUsers([Owner])), default);

        // Assert
        jobService.VerifyNoOtherCalls();
    }

    /// <summary>
    /// Un aviso que nace cerrado ya no pide nada: no va por push.
    /// </summary>
    [Fact]
    public async Task Notify_NoticeBornResolved_DoesNotEnqueue()
    {
        // Arrange
        var resolution = NotificationResolutionAggregate.Create(Tenant, Kind, "expenses", "b709b9ec-a9c7-4645-aed0-883f8dc1efb7", Approver, Approved);

        repository
            .Setup(x => x.FindAsync<NotificationResolutionAggregate>(It.IsAny<Guid>(), Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(resolution);

        // Act
        await BuildNotifyHandler().Handle(Notice(Tenant, Audience.ForUsers([Owner]), ResourceRef.Create("expenses", "b709b9ec-a9c7-4645-aed0-883f8dc1efb7")), default);

        // Assert
        jobService.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Notify_RedeliveredNotice_DoesNotEnqueueAgain()
    {
        // Arrange
        repository.Setup(x => x.ExistsAsync<NotificationsAggregate>(Id, Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        // Act
        await BuildNotifyHandler().Handle(Notice(Tenant, Audience.ForUsers([Owner])), default);

        // Assert
        jobService.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Notify_PushDisabled_DoesNotEnqueue()
    {
        // Arrange
        pushGateway.SetupGet(x => x.IsEnabled).Returns(false);

        // Act
        await BuildNotifyHandler().Handle(Notice(Tenant, Audience.ForUsers([Owner])), default);

        // Assert
        jobService.VerifyNoOtherCalls();
    }

    /// <summary>
    /// Si Hangfire no responde, el emisor no se entera: el aviso ya se guardó.
    /// </summary>
    [Fact]
    public async Task Notify_EnqueueFails_StillSucceeds()
    {
        // Arrange
        jobService.Setup(x => x.Enqueue(It.IsAny<Expression<Action<IMediator>>>())).Throws(new InvalidOperationException("storage down"));

        // Act
        var result = await BuildNotifyHandler().Handle(Notice(Tenant, Audience.ForUsers([Owner])), default);

        // Assert
        Assert.True(result);
    }

    /// <summary>
    /// The enqueued job goes to Hangfire storage and comes back in the gRpc process: once deserialized it must still
    /// send the same push command through the mediator.
    /// </summary>
    [Fact]
    public async Task Notify_EnqueuedJob_SurvivesHangfireStorage()
    {
        // Arrange
        Expression<Action<IMediator>>? enqueued = null;
        var mediator = new Mock<IMediator>();

        jobService.Setup(x => x.Enqueue(It.IsAny<Expression<Action<IMediator>>>())).Callback<Expression<Action<IMediator>>>(x => enqueued = x).Returns("job");
        GlobalConfiguration.Configuration.UseRecommendedSerializerSettings();

        await BuildNotifyHandler().Handle(Notice(Tenant, Audience.ForUsers([Owner])), default);

        var stored = InvocationData.SerializeJob(Job.FromExpression(enqueued!));

        // Act
        var job = new InvocationData(stored.Type, stored.Method, stored.ParameterTypes, stored.Arguments).DeserializeJob();

        job.Method.Invoke(mediator.Object, [.. job.Args]);

        // Assert
        mediator.Verify(x => x.Send(It.Is<ICommand<Unit>>(c => c.Equals(new SendPushCommand(Id, Tenant))), It.IsAny<CancellationToken>()), Times.Once);
    }

    // ── Envío ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task SendPush_TwentyFiveUsers_SendsTwoBatches()
    {
        // Arrange
        var users = Enumerable.Range(1, 25).Select(x => Guid.Parse($"cc000000-0000-4000-8000-{x:D12}")).ToList();

        StoreNotice(Audience.ForUsers(users));

        // Act
        await BuildSendHandler().Handle(new SendPushCommand(Id, Tenant), default);

        // Assert
        pushGateway.Verify(x => x.SendAsync(It.Is<PushMessage>(m => m.NotificationId == Id && m.Title == "Aviso"), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task SendPush_RoleAudience_SendsToTheTenantRoleTags()
    {
        // Arrange
        StoreNotice(Audience.ForRoles(["20000000-0000-0000-0000-000000000001"]));

        // Act
        await BuildSendHandler().Handle(new SendPushCommand(Id, Tenant), default);

        // Assert
        pushGateway.Verify(x => x.SendAsync(It.IsAny<PushMessage>(), $"t:{Tenant}:r:20000000-0000-0000-0000-000000000001", It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Si el aviso se cerró entre el guardado y el job, ya no hay nada que avisar.
    /// </summary>
    [Fact]
    public async Task SendPush_NoticeResolvedMeanwhile_SendsNothing()
    {
        // Arrange
        var notice = StoreNotice(Audience.ForUsers([Owner]));

        notice.Resolve(Approver, Approved);

        // Act
        await BuildSendHandler().Handle(new SendPushCommand(Id, Tenant), default);

        // Assert
        pushGateway.Verify(x => x.SendAsync(It.IsAny<PushMessage>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Un lote que falla no detiene los demás ni relanza: un reintento repetiría los lotes que sí salieron.
    /// </summary>
    [Fact]
    public async Task SendPush_FirstBatchFails_SendsTheNextOne()
    {
        // Arrange
        var users = Enumerable.Range(1, 25).Select(x => Guid.Parse($"cc000000-0000-4000-8000-{x:D12}")).ToList();

        StoreNotice(Audience.ForUsers(users));

        pushGateway
            .SetupSequence(x => x.SendAsync(It.IsAny<PushMessage>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("hub down"))
            .ReturnsAsync(new PushSendResult("Enqueued", "tracking", 0, 0));

        // Act
        await BuildSendHandler().Handle(new SendPushCommand(Id, Tenant), default);

        // Assert
        pushGateway.Verify(x => x.SendAsync(It.IsAny<PushMessage>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task SendPush_PushDisabled_DoesNothing()
    {
        // Arrange
        pushGateway.SetupGet(x => x.IsEnabled).Returns(false);

        StoreNotice(Audience.ForUsers([Owner]));

        // Act
        await BuildSendHandler().Handle(new SendPushCommand(Id, Tenant), default);

        // Assert
        repository.VerifyNoOtherCalls();
    }

    private NotificationsAggregate StoreNotice(Audience audience)
    {
        var notice = NotificationsAggregate.CreateNotice(Id, audience, Kind, "Aviso", "Texto", null, null, Tenant, Approver, Requested);

        repository.Setup(x => x.FindAsync<NotificationsAggregate>(Id, Tenant, It.IsAny<CancellationToken>())).ReturnsAsync(notice);

        return notice;
    }

    private NotifyCommandHandler BuildNotifyHandler() => new(notifier.Object, repository.Object, pushGateway.Object, jobService.Object, NullLogger<NotifyCommandHandler>.Instance);

    private SendPushCommandHandler BuildSendHandler() => new(pushGateway.Object, repository.Object, NullLogger<SendPushCommandHandler>.Instance);

    private static NotifyCommand Notice(Guid tenant, Audience audience, ResourceRef? resource = null) => new(Id, tenant, audience, Kind, "Aviso", "Texto", resource, null, Approver, Requested);
}
