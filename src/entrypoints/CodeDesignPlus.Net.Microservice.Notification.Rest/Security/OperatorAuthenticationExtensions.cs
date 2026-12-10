namespace CodeDesignPlus.Net.Microservice.Notification.Rest.Security;

/// <summary>
/// Registers the operator token next to the platform token of the SDK (Kappali pendings/796).
/// </summary>
public static class OperatorAuthenticationExtensions
{
    /// <summary>
    /// The scheme that picks, request by request, which of the two tokens validates the bearer.
    /// </summary>
    public const string SelectorScheme = "PlatformOrOperator";

    /// <summary>
    /// Adds the operator JWT scheme, makes the selector the default scheme and keeps the operator inside the actions
    /// marked with <see cref="AllowOperatorsAttribute"/>.
    /// </summary>
    /// <remarks>
    /// Call it after <c>AddSecurity</c>: it replaces the default scheme the SDK sets. The selector reads the issuer of the
    /// bearer without validating it, only to choose; the chosen scheme validates everything. A token whose issuer is not
    /// one of <see cref="OperatorAuthenticationOptions.ValidIssuers"/>, and a request without token, go to the platform
    /// scheme exactly as before. With the section missing or disabled nothing is registered.
    /// </remarks>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <param name="configure">Optional changes to the operator JWT options, after the configured ones.</param>
    /// <returns>The same collection, for chaining.</returns>
    public static IServiceCollection AddOperatorAuthentication(this IServiceCollection services, IConfiguration configuration, Action<JwtBearerOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var options = configuration.GetSection(OperatorAuthenticationOptions.Section).Get<OperatorAuthenticationOptions>() ?? new OperatorAuthenticationOptions();

        if (!options.Enable)
        {
            return services;
        }

        services
            .AddAuthentication()
            .AddJwtBearer(OperatorAuthenticationOptions.Scheme, x =>
            {
                x.MapInboundClaims = false;
                x.Authority = options.Authority;
                x.RequireHttpsMetadata = options.RequireHttpsMetadata;
                x.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuers = options.ValidIssuers,
                    ValidateAudience = true,
                    ValidAudiences = options.ValidAudiences,
                    ValidateLifetime = true,
                    RequireSignedTokens = true,
                    ValidateIssuerSigningKey = true,
                    // The identity type is how the rest of the service recognizes this token (OperatorContext).
                    AuthenticationType = OperatorAuthenticationOptions.Scheme,
                    NameClaimType = options.UserIdClaim,
                    RoleClaimType = options.RoleClaim
                };

                configure?.Invoke(x);
            })
            .AddPolicyScheme(SelectorScheme, SelectorScheme, x => x.ForwardDefaultSelector = context => SelectScheme(context, options.ValidIssuers));

        services.Configure<AuthenticationOptions>(x => x.DefaultScheme = SelectorScheme);

        services.AddScoped<IAuthorizationHandler, OperatorBoundaryHandler>();

        services.Configure<AuthorizationOptions>(x => x.DefaultPolicy = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .AddRequirements(new OperatorBoundaryRequirement())
            .Build());

        return services;
    }

    /// <summary>
    /// Chooses the scheme for the bearer of the request by its issuer.
    /// </summary>
    /// <param name="context">The HTTP context of the request.</param>
    /// <param name="operatorIssuers">The issuers of the operator token.</param>
    /// <returns>The operator scheme for one of those issuers; the platform scheme otherwise.</returns>
    internal static string SelectScheme(HttpContext context, IReadOnlyCollection<string> operatorIssuers)
    {
        var header = context.Request.Headers.Authorization.ToString();

        if (!header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return JwtBearerDefaults.AuthenticationScheme;
        }

        var token = header["Bearer ".Length..].Trim();
        var handler = new JsonWebTokenHandler();

        if (!handler.CanReadToken(token))
        {
            return JwtBearerDefaults.AuthenticationScheme;
        }

        try
        {
            var issuer = handler.ReadJsonWebToken(token).Issuer;

            return operatorIssuers.Contains(issuer, StringComparer.Ordinal) ? OperatorAuthenticationOptions.Scheme : JwtBearerDefaults.AuthenticationScheme;
        }
        catch (ArgumentException)
        {
            // A token that cannot be read is left to the platform scheme, which answers 401 as it always did.
            return JwtBearerDefaults.AuthenticationScheme;
        }
    }
}
