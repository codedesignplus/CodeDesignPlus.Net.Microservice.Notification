using CodeDesignPlus.Net.Microservice.Notification.Domain.Services;
using CodeDesignPlus.Net.Microservice.Notification.Infrastructure.Options;
using Microsoft.AspNetCore.Http;

namespace CodeDesignPlus.Net.Microservice.Notification.Infrastructure.Services;

/// <summary>
/// Lee del usuario de la petición si entró con el token de operación, y con qué persona, roles y scopes.
/// </summary>
/// <remarks>
/// Reconoce el token por el tipo de identidad que deja su esquema (<see cref="OperatorAuthenticationOptions.Scheme"/>),
/// que fija el servidor al validarlo: un token no puede ponérselo. Fuera de una petición HTTP (el gRPC y los jobs) nunca
/// hay operador.
/// </remarks>
/// <param name="httpContextAccessor">El acceso a la petición en curso.</param>
/// <param name="options">La configuración del token de operación.</param>
public sealed class OperatorContext(IHttpContextAccessor httpContextAccessor, IOptions<OperatorAuthenticationOptions> options) : IOperatorContext
{
    private System.Security.Claims.ClaimsIdentity? Identity => httpContextAccessor.HttpContext?.User.Identities.FirstOrDefault(x => x.IsAuthenticated && x.AuthenticationType == OperatorAuthenticationOptions.Scheme);

    /// <inheritdoc />
    public bool IsOperator => options.Value.Enable && this.Identity is not null;

    /// <inheritdoc />
    public Guid UserId => this.IsOperator && Guid.TryParse(this.Identity!.FindFirst(options.Value.UserIdClaim!)?.Value, out var id) ? id : Guid.Empty;

    /// <inheritdoc />
    public IReadOnlyList<string> Roles
    {
        get
        {
            if (!this.IsOperator)
            {
                return [];
            }

            var allowed = options.Value.AudienceRoles;

            // Se compara exacto: el rol se vuelve etiqueta tal cual, y la del registro y la del envío deben coincidir.
            return [.. this.Identity!.FindAll(options.Value.RoleClaim!).Select(x => x.Value).Where(allowed.Contains).Distinct()];
        }
    }

    /// <inheritdoc />
    public bool HasRequiredScope
    {
        get
        {
            if (!this.IsOperator)
            {
                return false;
            }

            var required = options.Value.RequiredScopes;

            if (required.Count == 0)
            {
                return true;
            }

            var scopes = this.Identity!.FindAll(options.Value.ScopeClaim!).SelectMany(x => x.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries));

            return scopes.Any(required.Contains);
        }
    }
}
