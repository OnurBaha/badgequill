using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Common.Security;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Core.Text;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace BadgeQuill.Application.Features.Organizations.Team;

public sealed record TeamMemberDto(
    Guid Id,
    string FullName,
    string Email,
    string Role,
    bool IsActive,
    DateTime? LastLoginAtUtc,
    DateTime CreatedAtUtc);

public sealed record GetTeamMembersQuery : IRequest<IReadOnlyList<TeamMemberDto>>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class GetTeamMembersQueryHandler(IApplicationDbContext dbContext)
    : IRequestHandler<GetTeamMembersQuery, IReadOnlyList<TeamMemberDto>>
{
    public async Task<IReadOnlyList<TeamMemberDto>> Handle(GetTeamMembersQuery request, CancellationToken cancellationToken)
    {
        return await dbContext.Users
            .AsNoTracking()
            .OrderBy(u => u.Role)
            .ThenBy(u => u.FullName)
            .Select(u => new TeamMemberDto(u.Id, u.FullName, u.Email, u.Role.ToString(), u.IsActive, u.LastLoginAtUtc, u.CreatedAtUtc))
            .ToListAsync(cancellationToken);
    }
}

public sealed record CreateTeamMemberCommand(
    string FullName,
    string Email,
    string TemporaryPassword,
    UserRole Role) : IRequest<TeamMemberDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class CreateTeamMemberCommandValidator : AbstractValidator<CreateTeamMemberCommand>
{
    public CreateTeamMemberCommandValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MinimumLength(2).MaximumLength(200);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(320);
        RuleFor(x => x.TemporaryPassword)
            .NotEmpty()
            .MinimumLength(10)
            .MaximumLength(128)
            .Matches("[A-Z]").WithMessage("Password must contain at least one uppercase letter.")
            .Matches("[a-z]").WithMessage("Password must contain at least one lowercase letter.")
            .Matches("[0-9]").WithMessage("Password must contain at least one digit.")
            .Matches("[^a-zA-Z0-9]").WithMessage("Password must contain at least one special character.");

        RuleFor(x => x.Role)
            .Must(r => r is UserRole.OrgAdmin or UserRole.Approver or UserRole.Issuer)
            .WithMessage("Organization team members can only be assigned OrgAdmin, Approver, or Issuer roles.");
    }
}

public sealed class CreateTeamMemberCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IPasswordHasher passwordHasher)
    : IRequestHandler<CreateTeamMemberCommand, TeamMemberDto>
{
    public async Task<TeamMemberDto> Handle(CreateTeamMemberCommand request, CancellationToken cancellationToken)
    {
        var orgId = tenantContext.OrganizationId!.Value;
        var normalizedEmail = TextNormalizer.NormalizeEmail(request.Email);

        var emailExists = await dbContext.Users
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .AsNoTracking()
            .AnyAsync(u => u.NormalizedEmail == normalizedEmail, cancellationToken);

        if (emailExists)
        {
            throw new ConflictAppException("A user with this email already exists.", "email_already_exists");
        }

        var hashed = passwordHasher.HashPassword(request.TemporaryPassword);
        var member = new User
        {
            OrganizationId = orgId,
            FullName = TextNormalizer.NormalizeUnicode(request.FullName),
            Email = request.Email,
            NormalizedEmail = normalizedEmail,
            PasswordHash = hashed.Hash,
            PasswordSalt = hashed.Salt,
            PasswordIterations = hashed.Iterations,
            Role = request.Role,
            IsActive = true
        };

        dbContext.Users.Add(member);
        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = orgId,
            UserId = tenantContext.UserId,
            Action = "TeamMemberCreated",
            EntityType = nameof(User),
            EntityId = member.Id.ToString(),
            DetailsJson = $$"""{"role":"{{member.Role}}"}"""
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        return new TeamMemberDto(member.Id, member.FullName, member.Email, member.Role.ToString(), member.IsActive, member.LastLoginAtUtc, member.CreatedAtUtc);
    }
}

public sealed record UpdateTeamMemberCommand(Guid UserId, UserRole Role, bool IsActive)
    : IRequest<TeamMemberDto>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class UpdateTeamMemberCommandValidator : AbstractValidator<UpdateTeamMemberCommand>
{
    public UpdateTeamMemberCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Role)
            .Must(r => r is UserRole.OrgAdmin or UserRole.Approver or UserRole.Issuer)
            .WithMessage("Allowed organization roles are OrgAdmin, Approver, and Issuer.");
    }
}

public sealed class UpdateTeamMemberCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext)
    : IRequestHandler<UpdateTeamMemberCommand, TeamMemberDto>
{
    public async Task<TeamMemberDto> Handle(UpdateTeamMemberCommand request, CancellationToken cancellationToken)
    {
        var member = await dbContext.Users
            .FirstOrDefaultAsync(u => u.Id == request.UserId, cancellationToken)
            ?? throw new NotFoundAppException("Team member not found.");

        // Prevent demoting or deactivating the last active OrgAdmin in the tenant
        if (member.Role == UserRole.OrgAdmin && (request.Role != UserRole.OrgAdmin || !request.IsActive))
        {
            var otherActiveAdmins = await dbContext.Users
                .AsNoTracking()
                .CountAsync(u => u.Id != member.Id && u.Role == UserRole.OrgAdmin && u.IsActive, cancellationToken);

            if (otherActiveAdmins == 0)
            {
                throw new BusinessRuleAppException(
                    "Cannot demote or deactivate the last active organization administrator.",
                    "last_org_admin_protected");
            }
        }

        member.Role = request.Role;
        member.IsActive = request.IsActive;

        dbContext.AuditLogs.Add(new AuditLog
        {
            OrganizationId = tenantContext.OrganizationId,
            UserId = tenantContext.UserId,
            Action = "TeamMemberUpdated",
            EntityType = nameof(User),
            EntityId = member.Id.ToString(),
            DetailsJson = $$"""{"role":"{{member.Role}}","isActive":{{(member.IsActive ? "true" : "false")}}}"""
        });

        await dbContext.SaveChangesAsync(cancellationToken);

        return new TeamMemberDto(member.Id, member.FullName, member.Email, member.Role.ToString(), member.IsActive, member.LastLoginAtUtc, member.CreatedAtUtc);
    }
}

public sealed record DeleteTeamMemberCommand(Guid UserId) : IRequest<Unit>, IAuthorizedRequest
{
    public IReadOnlyCollection<UserRole> AllowedRoles => [UserRole.OrgAdmin];
    public bool RequireOrganizationContext => true;
}

public sealed class DeleteTeamMemberCommandHandler(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IDateTimeProvider dateTimeProvider)
    : IRequestHandler<DeleteTeamMemberCommand, Unit>
{
    public async Task<Unit> Handle(DeleteTeamMemberCommand request, CancellationToken cancellationToken)
    {
        if (request.UserId == tenantContext.UserId)
        {
            throw new BusinessRuleAppException("You cannot delete your own active account.", "self_delete_forbidden");
        }

        var member = await dbContext.Users
            .FirstOrDefaultAsync(u => u.Id == request.UserId, cancellationToken)
            ?? throw new NotFoundAppException("Team member not found.");

        if (member.Role == UserRole.OrgAdmin)
        {
            var otherActiveAdmins = await dbContext.Users
                .AsNoTracking()
                .CountAsync(u => u.Id != member.Id && u.Role == UserRole.OrgAdmin && u.IsActive, cancellationToken);

            if (otherActiveAdmins == 0)
            {
                throw new BusinessRuleAppException(
                    "Cannot delete the last active organization administrator.",
                    "last_org_admin_protected");
            }
        }

        member.IsActive = false;
        member.DeletedAtUtc = dateTimeProvider.UtcNowMicrosecondPrecision;

        await dbContext.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}
