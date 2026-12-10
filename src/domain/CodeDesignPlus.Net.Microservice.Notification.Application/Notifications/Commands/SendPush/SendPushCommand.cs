namespace CodeDesignPlus.Net.Microservice.Notification.Application.Notifications.Commands.SendPush;

/// <summary>
/// Envía por push un aviso que ya está en la bandeja. Lo ejecuta un job de Hangfire, nunca el stream gRPC.
/// </summary>
/// <remarks>
/// Solo lleva identificadores: el aviso se vuelve a leer al ejecutar, así el job no serializa la audiencia ni el texto.
/// </remarks>
/// <param name="NotificationId">El aviso.</param>
/// <param name="Tenant">El tenant del aviso; vacío en un aviso de plataforma (pendings/796).</param>
public record SendPushCommand(Guid NotificationId, Guid Tenant) : ICommand;

/// <summary>
/// Validador de <see cref="SendPushCommand"/>.
/// </summary>
public class Validator : AbstractValidator<SendPushCommand>
{
    /// <summary>
    /// Inicializa las reglas de validación.
    /// </summary>
    public Validator()
    {
        RuleFor(x => x.NotificationId).NotEmpty();
    }
}
