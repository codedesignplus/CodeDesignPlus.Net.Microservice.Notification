using CodeDesignPlus.Net.Microservice.Notification.Domain.Services;

namespace CodeDesignPlus.Net.Microservice.Notification.Infrastructure.Services;

/// <summary>
/// La push apagada: no registra ni envía nada. Es la de desarrollo y pruebas.
/// </summary>
public sealed class DisabledPushGateway : IPushGateway
{
    /// <inheritdoc />
    public bool IsEnabled => false;

    /// <inheritdoc />
    public Task UpsertInstallationAsync(PushInstallation installation, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task DeleteInstallationAsync(string installationId, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public Task<PushSendResult> SendAsync(PushMessage message, string tagExpression, CancellationToken cancellationToken) => Task.FromResult(new PushSendResult("Disabled", null, 0, 0));
}
