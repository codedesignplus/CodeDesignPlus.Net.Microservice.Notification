namespace CodeDesignPlus.Net.Microservice.Notification.Rest.Security;

/// <summary>
/// Marks the actions that also accept the operator token (section <c>OperatorAuthentication</c>).
/// </summary>
/// <remarks>
/// Every other action rejects that token with 403: it carries no tenant and none of the platform roles, so an inbox or
/// a read mark would belong to nobody.
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class AllowOperatorsAttribute : Attribute;
