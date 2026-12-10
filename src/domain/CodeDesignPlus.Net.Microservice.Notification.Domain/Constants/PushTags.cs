using CodeDesignPlus.Net.Microservice.Notification.Domain.Enums;
using CodeDesignPlus.Net.Microservice.Notification.Domain.ValueObjects;

namespace CodeDesignPlus.Net.Microservice.Notification.Domain.Constants;

/// <summary>
/// Las etiquetas con las que el proveedor de push reparte los avisos, y cómo una audiencia se vuelve expresión.
/// </summary>
/// <remarks>
/// Hay cuatro formas:
/// <list type="bullet">
/// <item><c>u:{userId}</c>: el teléfono de una persona, con tenant o sin él.</item>
/// <item><c>t:{tenant}</c>: cualquier persona con algún rol en ese tenant.</item>
/// <item><c>t:{tenant}:r:{roleId}</c>: quien tiene ese rol en ese tenant.</item>
/// <item><c>p:r:{roleId}</c>: quien tiene ese rol de plataforma, el que no cuelga de ningún tenant (pendings/796).</item>
/// </list>
/// Un rol de tenant se etiqueta siempre junto a su tenant: el mismo rol en otro tenant es otra audiencia. Un aviso sin
/// tenant es de plataforma, y su rol se busca entre los de plataforma.
/// </remarks>
public static class PushTags
{
    /// <summary>
    /// Tope de etiquetas por instalación que impone Azure Notification Hubs.
    /// </summary>
    /// <remarks>
    /// Es un límite del proveedor, no una decisión de negocio: pasarlo hace que rechace la instalación.
    /// </remarks>
    public const int MaxTagsPerInstallation = 60;

    /// <summary>
    /// Tope de etiquetas en una expresión hecha solo de <c>||</c> que impone Azure Notification Hubs.
    /// </summary>
    /// <remarks>
    /// También es un límite del proveedor. Una audiencia más grande se parte en varios envíos.
    /// </remarks>
    public const int MaxTagsPerExpression = 20;

    /// <summary>
    /// Largo máximo de una etiqueta en Azure Notification Hubs.
    /// </summary>
    private const int MaxTagLength = 120;

    /// <summary>
    /// Los caracteres que Azure Notification Hubs admite en una etiqueta.
    /// </summary>
    private static readonly Regex AllowedTag = new("^[A-Za-z0-9_@#.:-]+$", RegexOptions.Compiled);

    /// <summary>
    /// La etiqueta del teléfono de una persona.
    /// </summary>
    /// <param name="userId">La persona.</param>
    /// <returns>La etiqueta <c>u:{userId}</c>.</returns>
    public static string ForUser(Guid userId) => $"u:{userId}";

    /// <summary>
    /// La etiqueta de todas las personas con algún rol en un tenant.
    /// </summary>
    /// <param name="tenant">El tenant.</param>
    /// <returns>La etiqueta <c>t:{tenant}</c>.</returns>
    public static string ForTenant(Guid tenant) => $"t:{tenant}";

    /// <summary>
    /// La etiqueta de quien tiene un rol en un tenant.
    /// </summary>
    /// <remarks>
    /// Si el rol es un identificador se normaliza, para que la etiqueta del registro y la del envío coincidan aunque
    /// uno llegue en mayúsculas y el otro no.
    /// </remarks>
    /// <param name="tenant">El tenant.</param>
    /// <param name="role">El rol, tal como lo guarda la audiencia y lo devuelve el directorio de roles.</param>
    /// <returns>La etiqueta <c>t:{tenant}:r:{role}</c>.</returns>
    public static string ForTenantRole(Guid tenant, string role) => $"t:{tenant}:r:{(Guid.TryParse(role, out var id) ? id.ToString() : role)}";

    /// <summary>
    /// La etiqueta de quien tiene un rol de plataforma.
    /// </summary>
    /// <remarks>
    /// Se normaliza igual que <see cref="ForTenantRole"/>, para que el registro y el envío den la misma etiqueta.
    /// </remarks>
    /// <param name="role">El rol de plataforma, tal como lo guarda la audiencia y lo devuelve el directorio de roles.</param>
    /// <returns>La etiqueta <c>p:r:{role}</c>.</returns>
    public static string ForPlatformRole(string role) => $"p:r:{(Guid.TryParse(role, out var id) ? id.ToString() : role)}";

    /// <summary>
    /// Si el proveedor acepta la etiqueta: largo y caracteres permitidos.
    /// </summary>
    /// <param name="tag">La etiqueta.</param>
    /// <returns><c>true</c> si se puede usar.</returns>
    public static bool IsValid(string? tag) => !string.IsNullOrEmpty(tag) && tag.Length <= MaxTagLength && AllowedTag.IsMatch(tag);

    /// <summary>
    /// Arma las etiquetas de una instalación respetando el tope del proveedor.
    /// </summary>
    /// <remarks>
    /// El orden es la prioridad: primero la persona, después sus roles de plataforma, luego el tenant de la petición y
    /// por último los demás, en el orden en que llegan. Los roles de plataforma van antes que los tenants porque son
    /// pocos y porque sin ellos quien opera la plataforma no recibe nada fuera de un tenant. Un tenant entra entero (su etiqueta y la de todos sus roles) o no entra: con medio tenant
    /// llegarían unos avisos de rol y otros no, y nadie sabría por qué. Un tenant sin ningún rol válido no aporta
    /// etiquetas.
    /// </remarks>
    /// <param name="userId">La persona dueña del teléfono.</param>
    /// <param name="currentTenant">El tenant de la petición, que va primero entre los tenants.</param>
    /// <param name="platformRoles">Los roles de plataforma de la persona.</param>
    /// <param name="rolesByTenant">Los roles de la persona en cada tenant.</param>
    /// <returns>Las etiquetas y los tenants que no cupieron.</returns>
    public static PushTagSet Compose(Guid userId, Guid currentTenant, IEnumerable<string> platformRoles, IEnumerable<KeyValuePair<Guid, IReadOnlyCollection<string>>> rolesByTenant)
    {
        var tags = new List<string> { ForUser(userId) };
        var dropped = new List<Guid>();

        // Caben siempre: un rol de plataforma es una etiqueta y una persona tiene muy pocos. Aun así se respeta el tope,
        // porque el proveedor rechazaría la instalación entera.
        tags.AddRange(platformRoles.Select(ForPlatformRole).Where(IsValid).Distinct().Take(MaxTagsPerInstallation - tags.Count));

        var ordered = rolesByTenant
            .Select((entry, index) => (entry, index))
            .OrderBy(x => x.entry.Key == currentTenant ? 0 : 1)
            .ThenBy(x => x.index)
            .Select(x => x.entry);

        foreach (var (tenant, roles) in ordered)
        {
            var roleTags = roles.Select(role => ForTenantRole(tenant, role)).Where(IsValid).Distinct().ToList();

            if (roleTags.Count == 0)
            {
                continue;
            }

            var group = new List<string>(roleTags.Count + 1) { ForTenant(tenant) };

            group.AddRange(roleTags);

            if (tags.Count + group.Count > MaxTagsPerInstallation)
            {
                dropped.Add(tenant);

                continue;
            }

            tags.AddRange(group);
        }

        return new PushTagSet(tags, dropped);
    }

    /// <summary>
    /// Traduce la audiencia de un aviso a las expresiones de etiquetas con que se envía.
    /// </summary>
    /// <remarks>
    /// Usuarios y roles se unen con <c>||</c> en lotes de <see cref="MaxTagsPerExpression"/>; cada lote es un envío.
    /// Un valor que no da una etiqueta válida se descarta: un rol mal escrito no puede tumbar el envío al resto.
    /// <para>
    /// Sin tenant el aviso es de plataforma (pendings/796): las personas van a su <c>u:</c> y los roles a su <c>p:r:</c>.
    /// Uno a todo el tenant sin tenant no tiene a quién llegar.
    /// </para>
    /// </remarks>
    /// <param name="audience">La audiencia del aviso.</param>
    /// <param name="tenant">El tenant del aviso; vacío en un aviso de plataforma.</param>
    /// <returns>Una expresión por envío; vacío si no hay a quién enviar.</returns>
    public static IReadOnlyList<string> ExpressionsFor(Audience audience, Guid tenant)
    {
        var isPlatform = tenant == Guid.Empty;

        IEnumerable<string> tags = audience.Kind switch
        {
            AudienceKind.User => audience.Values.Select(value => Guid.TryParse(value, out var userId) ? ForUser(userId) : string.Empty),
            AudienceKind.Role when isPlatform => audience.Values.Select(ForPlatformRole),
            AudienceKind.Role => audience.Values.Select(role => ForTenantRole(tenant, role)),
            _ when isPlatform => [],
            _ => [ForTenant(tenant)]
        };

        return [.. tags
            .Where(IsValid)
            .Distinct()
            .Chunk(MaxTagsPerExpression)
            .Select(chunk => string.Join(" || ", chunk))];
    }
}
