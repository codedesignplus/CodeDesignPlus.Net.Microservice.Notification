namespace CodeDesignPlus.Net.Microservice.Notification.Domain.Services;

/// <summary>
/// Quien llama cuando entra con el token de operación, el del segundo proveedor de identidad configurado en
/// <c>OperatorAuthentication</c>.
/// </summary>
/// <remarks>
/// Ese token no trae tenant ni los roles del directorio de la plataforma: trae el identificador de la persona en su
/// proveedor y sus roles de aplicación. Con el token de la plataforma <see cref="IsOperator"/> es <c>false</c> y lo
/// demás va vacío.
/// </remarks>
public interface IOperatorContext
{
    /// <summary>
    /// Si la petición se autenticó con el token de operación.
    /// </summary>
    bool IsOperator { get; }

    /// <summary>
    /// El identificador de la persona en el proveedor de operación; vacío si no es de operación o no lo trae.
    /// </summary>
    Guid UserId { get; }

    /// <summary>
    /// Los roles de aplicación del token que están en la lista configurada; los demás se ignoran.
    /// </summary>
    IReadOnlyList<string> Roles { get; }

    /// <summary>
    /// Si el token trae alguno de los scopes exigidos, o si la configuración no exige ninguno.
    /// </summary>
    bool HasRequiredScope { get; }
}
