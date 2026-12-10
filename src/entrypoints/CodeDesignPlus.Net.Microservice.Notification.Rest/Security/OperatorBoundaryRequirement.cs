namespace CodeDesignPlus.Net.Microservice.Notification.Rest.Security;

/// <summary>
/// Keeps the operator token inside the actions marked with <see cref="AllowOperatorsAttribute"/>.
/// </summary>
/// <remarks>
/// It is part of the default policy, so it runs on every action. A platform token always passes it and keeps the rules
/// it had before.
/// </remarks>
public sealed class OperatorBoundaryRequirement : IAuthorizationRequirement;

/// <summary>
/// Handles <see cref="OperatorBoundaryRequirement"/>.
/// </summary>
/// <remarks>
/// An operator passes only on a marked action, with a user identifier, with at least one of the configured application
/// roles and with one of the required scopes. Anything else is 403, never a silent fallback to the platform rules.
/// </remarks>
/// <param name="operatorContext">The operator data of the current request.</param>
public sealed class OperatorBoundaryHandler(IOperatorContext operatorContext) : AuthorizationHandler<OperatorBoundaryRequirement>
{
    /// <summary>
    /// Succeeds for a platform token, and for an operator token that meets every condition.
    /// </summary>
    /// <param name="context">The authorization context.</param>
    /// <param name="requirement">The requirement.</param>
    /// <returns>A completed task.</returns>
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, OperatorBoundaryRequirement requirement)
    {
        if (!operatorContext.IsOperator)
        {
            context.Succeed(requirement);

            return Task.CompletedTask;
        }

        var allowsOperators = (context.Resource as HttpContext)?.GetEndpoint()?.Metadata.GetMetadata<AllowOperatorsAttribute>() is not null;

        if (allowsOperators && operatorContext.UserId != Guid.Empty && operatorContext.Roles.Count > 0 && operatorContext.HasRequiredScope)
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
