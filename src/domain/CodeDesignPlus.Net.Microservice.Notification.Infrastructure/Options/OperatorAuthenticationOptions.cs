using System.ComponentModel.DataAnnotations;
using CodeDesignPlus.Net.Microservice.Notification.Domain.Constants;

namespace CodeDesignPlus.Net.Microservice.Notification.Infrastructure.Options;

/// <summary>
/// El segundo proveedor de identidad que acepta el registro del teléfono: el de quienes operan el producto y no son
/// usuarios de ningún tenant (pendings/796).
/// </summary>
/// <remarks>
/// Todo sale de aquí y nada del código: el emisor del token, sus audiencias, el scope que se exige, los claims de la
/// persona y de sus roles, y qué roles de aplicación se vuelven audiencias de push (<c>op:{rol}</c>). Sin secretos: la
/// firma se valida con las llaves públicas que publica la autoridad. Apagado (el valor por defecto) el micro solo
/// acepta el token de la plataforma, como siempre.
/// </remarks>
public class OperatorAuthenticationOptions : IValidatableObject
{
    /// <summary>
    /// Nombre de la sección en la configuración.
    /// </summary>
    public static readonly string Section = "OperatorAuthentication";

    /// <summary>
    /// El nombre del esquema de autenticación y del tipo de identidad que deja.
    /// </summary>
    /// <remarks>
    /// El tipo de identidad es lo que distingue después, sin volver a leer el token, a quien entró por este esquema.
    /// </remarks>
    public const string Scheme = "Operator";

    /// <summary>
    /// Si se acepta el token de operación.
    /// </summary>
    public bool Enable { get; set; }

    /// <summary>
    /// La autoridad OpenID Connect de la que se leen las llaves de firma.
    /// </summary>
    public string? Authority { get; set; }

    /// <summary>
    /// Los emisores aceptados. Junto con <see cref="ValidAudiences"/> deciden qué tokens se validan con este esquema y
    /// no con el de la plataforma: puede ser el mismo emisor de la plataforma si la audiencia es otra.
    /// </summary>
    public List<string> ValidIssuers { get; set; } = [];

    /// <summary>
    /// Las audiencias aceptadas. Ninguna puede ser también una audiencia de la plataforma.
    /// </summary>
    public List<string> ValidAudiences { get; set; } = [];

    /// <summary>
    /// Los scopes de los que el token debe traer al menos uno. Vacío, no se exige ninguno.
    /// </summary>
    public List<string> RequiredScopes { get; set; } = [];

    /// <summary>
    /// Los roles de aplicación que se vuelven audiencias de push. Un token sin ninguno no puede registrar el teléfono.
    /// </summary>
    public List<string> AudienceRoles { get; set; } = [];

    /// <summary>
    /// El claim con el identificador de la persona, que debe ser un UUID.
    /// </summary>
    public string? UserIdClaim { get; set; }

    /// <summary>
    /// El claim con los roles de aplicación.
    /// </summary>
    public string? RoleClaim { get; set; }

    /// <summary>
    /// El claim con los scopes, separados por espacios.
    /// </summary>
    public string? ScopeClaim { get; set; }

    /// <summary>
    /// Si la autoridad debe servirse por HTTPS.
    /// </summary>
    public bool RequireHttpsMetadata { get; set; } = true;

    /// <summary>
    /// Valida las opciones; solo exige los valores cuando está encendido.
    /// </summary>
    /// <param name="validationContext">Contexto de validación.</param>
    /// <returns>Los errores encontrados.</returns>
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => Validate();

    /// <summary>
    /// Valida las opciones sin contexto de validación, que se construye por reflexión y el proyecto se publica con AOT.
    /// </summary>
    /// <returns>Los errores encontrados.</returns>
    public IReadOnlyList<ValidationResult> Validate()
    {
        var results = new List<ValidationResult>();

        if (!Enable)
        {
            return results;
        }

        if (!Uri.TryCreate(Authority, UriKind.Absolute, out _))
        {
            results.Add(new ValidationResult($"The {nameof(Authority)} must be an absolute URL when the operator authentication is enabled.", [nameof(Authority)]));
        }

        RequireAny(ValidIssuers, nameof(ValidIssuers), results);
        RequireAny(ValidAudiences, nameof(ValidAudiences), results);
        RequireAny(AudienceRoles, nameof(AudienceRoles), results);
        Require(UserIdClaim, nameof(UserIdClaim), results);
        Require(RoleClaim, nameof(RoleClaim), results);

        if (RequiredScopes.Count > 0)
        {
            Require(ScopeClaim, nameof(ScopeClaim), results);
        }

        // El rol se vuelve etiqueta tal cual: uno que el proveedor de push no acepta no llegaría a nadie y nadie sabría por qué.
        var invalid = AudienceRoles.Where(role => string.IsNullOrWhiteSpace(role) || !PushTags.IsValid(PushTags.ForOperatorRole(role))).ToList();

        if (invalid.Count > 0)
        {
            results.Add(new ValidationResult($"The {nameof(AudienceRoles)} contain values that are not valid push tags: {string.Join(", ", invalid)}.", [nameof(AudienceRoles)]));
        }

        return results;
    }

    private static void Require(string? value, string name, List<ValidationResult> results)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            results.Add(new ValidationResult($"The {name} field is required when the operator authentication is enabled.", [name]));
        }
    }

    private static void RequireAny(List<string> values, string name, List<ValidationResult> results)
    {
        if (values.Count == 0 || values.Any(string.IsNullOrWhiteSpace))
        {
            results.Add(new ValidationResult($"The {name} field needs at least one value, and no empty one, when the operator authentication is enabled.", [name]));
        }
    }
}
