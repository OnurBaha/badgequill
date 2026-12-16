using BadgeQuill.Application.Common.Behaviors;
using BadgeQuill.Application.Features.Auth.Commands;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Exceptions;
using BadgeQuill.Domain.Enums;

namespace BadgeQuill.Tests.Auth;

public sealed class MediatRPipelineAndValidatorTests
{
    [Fact]
    public async Task AuthorizationBehavior_RejectsUnauthenticatedCaller_WithUnauthorized()
    {
        var behavior = new AuthorizationBehavior<SendCorporateEmailOtpCommand, object>(
            new TestTenantContext(null, null, null, false));

        await Assert.ThrowsAsync<UnauthorizedAppException>(() =>
            behavior.Handle(
                new SendCorporateEmailOtpCommand("info@kalibreakademi.com"),
                () => Task.FromResult<object>("ok"),
                CancellationToken.None));
    }

    [Fact]
    public async Task AuthorizationBehavior_RejectsWrongRole_AndMissingOrganizationContext_WithForbidden()
    {
        var orgId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();

        // Issuer attempting OrgAdmin-only command -> 403 Forbidden
        var issuerBehavior = new AuthorizationBehavior<SendCorporateEmailOtpCommand, object>(
            new TestTenantContext(orgId, userId, nameof(UserRole.Issuer), true));

        await Assert.ThrowsAsync<ForbiddenAppException>(() =>
            issuerBehavior.Handle(
                new SendCorporateEmailOtpCommand("info@kalibreakademi.com"),
                () => Task.FromResult<object>("ok"),
                CancellationToken.None));

        // OrgAdmin missing OrganizationId on RequireOrganizationContext=true -> 403 Forbidden
        var noOrgBehavior = new AuthorizationBehavior<SendCorporateEmailOtpCommand, object>(
            new TestTenantContext(null, userId, nameof(UserRole.OrgAdmin), true));

        await Assert.ThrowsAsync<ForbiddenAppException>(() =>
            noOrgBehavior.Handle(
                new SendCorporateEmailOtpCommand("info@kalibreakademi.com"),
                () => Task.FromResult<object>("ok"),
                CancellationToken.None));

        // OrgAdmin with valid OrganizationId -> allowed
        var validBehavior = new AuthorizationBehavior<SendCorporateEmailOtpCommand, object>(
            new TestTenantContext(orgId, userId, nameof(UserRole.OrgAdmin), true));

        var response = await validBehavior.Handle(
            new SendCorporateEmailOtpCommand("info@kalibreakademi.com"),
            () => Task.FromResult<object>("ok"),
            CancellationToken.None);

        Assert.Equal("ok", response);
    }

    [Fact]
    public async Task ValidationBehavior_RejectsWeakPassword_AndFreeEmailProviders()
    {
        var registerBehavior = new ValidationBehavior<RegisterOrganizationCommand, object>(
            [new RegisterOrganizationCommandValidator()]);

        var weakPasswordCommand = new RegisterOrganizationCommand(
            "Kalibre Akademi",
            "kalibre-akademi",
            "kalibreakademi.com",
            "Selin Kaya",
            "selin@kalibreakademi.com",
            "weak");

        var registerEx = await Assert.ThrowsAsync<ValidationAppException>(() =>
            registerBehavior.Handle(weakPasswordCommand, () => Task.FromResult<object>("ok"), CancellationToken.None));

        Assert.True(registerEx.Errors.ContainsKey("Password"));

        var otpBehavior = new ValidationBehavior<SendCorporateEmailOtpCommand, object>(
            [new SendCorporateEmailOtpCommandValidator()]);

        var gmailEx = await Assert.ThrowsAsync<ValidationAppException>(() =>
            otpBehavior.Handle(
                new SendCorporateEmailOtpCommand("founder@gmail.com"),
                () => Task.FromResult<object>("ok"),
                CancellationToken.None));

        Assert.True(gmailEx.Errors.ContainsKey("CorporateEmail"));
    }

    private sealed class TestTenantContext(
        Guid? organizationId,
        Guid? userId,
        string? role,
        bool isAuthenticated) : ITenantContext
    {
        public Guid? OrganizationId => organizationId;
        public Guid? UserId => userId;
        public string? Role => role;
        public bool IsPlatformAdmin => isAuthenticated && role == nameof(UserRole.PlatformAdmin);
        public bool IsAuthenticated => isAuthenticated;
    }
}
