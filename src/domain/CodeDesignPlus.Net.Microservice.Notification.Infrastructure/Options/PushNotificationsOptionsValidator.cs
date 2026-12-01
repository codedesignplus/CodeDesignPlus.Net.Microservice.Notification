namespace CodeDesignPlus.Net.Microservice.Notification.Infrastructure.Options;

/// <summary>
/// Valida <see cref="PushNotificationsOptions"/> al arrancar.
/// </summary>
/// <remarks>
/// No se usa <c>ValidateDataAnnotations</c> porque recorre el tipo por reflexión, y el proyecto se publica con AOT.
/// </remarks>
public sealed class PushNotificationsOptionsValidator : IValidateOptions<PushNotificationsOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, PushNotificationsOptions options)
    {
        var errors = options.Validate().Select(x => x.ErrorMessage ?? string.Empty).ToList();

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
