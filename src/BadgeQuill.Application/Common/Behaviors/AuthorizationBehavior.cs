using BadgeQuill.Application.Common.Security;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Domain.Enums;
using MediatR;

namespace BadgeQuill.Application.Common.Behaviors;

public sealed class AuthorizationBehavior<TRequest, TResponse>(ITenantContext tenantContext)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        if (request is not IAuthorizedRequest authorizedRequest)
        {
            return await next();
        }

        if (!tenantContext.IsAuthenticated || !tenantContext.UserId.HasValue)
        {
            throw new UnauthorizedAppException("Valid authentication credentials are required.");
        }

        if (!Enum.TryParse<UserRole>(tenantContext.Role, ignoreCase: true, out var currentRole) ||
            !authorizedRequest.AllowedRoles.Contains(currentRole))
        {
            throw new ForbiddenAppException("Your role is not authorized to perform this action.");
        }

        if (authorizedRequest.RequireOrganizationContext && !tenantContext.OrganizationId.HasValue)
        {
            throw new ForbiddenAppException("An active organization context is required for this action.");
        }

        return await next();
    }
}
