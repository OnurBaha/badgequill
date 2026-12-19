using System.Net;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Application.Features.Integrations;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Constants;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Security;
using BadgeQuill.Core.Time;
using BadgeQuill.Domain.Entities;
using BadgeQuill.Domain.Enums;
using BadgeQuill.Infrastructure.Security;
using BadgeQuill.Infrastructure.Webhooks;
using BadgeQuill.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Tests.Webhooks;

public sealed class SsrfAndWebhookDispatcherTests
{
    private static readonly IOptions<CryptoOptions> CryptoOpts = Options.Create(new CryptoOptions
    {
        ActiveHmacKeyId = "bq-hmac-v1",
        DocumentHmacKey = "UnitTest_WebhookSuite_DocumentHmacKey_32Bytes!",
        MasterEncryptionKeyBase64 = Convert.ToBase64String(Enumerable.Range(20, 32).Select(i => (byte)i).ToArray())
    });

    private static readonly IOptions<SecurityOptions> SecurityOpts = Options.Create(new SecurityOptions
    {
        IpLogPepper = "UnitTest_WebhookSuite_Pepper_2026!"
    });

    [Theory]
    [InlineData("http://example.com/hook", false)]                 // Non-HTTPS rejected
    [InlineData("https://localhost/hook", false)]                  // Localhost rejected
    [InlineData("https://127.0.0.1/hook", false)]                  // Loopback rejected
    [InlineData("https://10.0.0.5/hook", false)]                   // RFC 1918 private
    [InlineData("https://172.16.0.10/hook", false)]                // RFC 1918 private
    [InlineData("https://192.168.1.50/hook", false)]               // RFC 1918 private
    [InlineData("https://169.254.169.254/latest/meta-data", false)]// Cloud IMDS metadata
    [InlineData("https://100.64.0.1/hook", false)]                 // CGNAT
    [InlineData("https://[::1]/hook", false)]                      // IPv6 loopback
    [InlineData("https://[::ffff:127.0.0.1]/hook", false)]         // IPv4-mapped loopback
    [InlineData("https://[fc00::1]/hook", false)]                  // IPv6 ULA private
    [InlineData("https://metadata.google.internal/compute", false)]// GCP metadata hostname
    [InlineData("https://service.local/hook", false)]              // .local hostname
    [InlineData("https://user:pass@93.184.216.34/hook", false)]    // Embedded credentials
    [InlineData("https://93.184.216.34/webhooks/badgequill", true)]// Valid public HTTPS IP
    public void SsrfUrlGuard_BlocksPrivateLoopbackMetadataAndInsecureUrls(string url, bool expectedValid)
    {
        var result = SsrfUrlGuard.ValidateStaticUri(url, allowInsecureHttp: false);
        Assert.Equal(expectedValid, result.IsValid);
    }

    [Fact]
    public async Task WebhookOutbox_EncryptsSecret_SignsOutboundRequest_AndHandlesRetryAndDeadLetter()
    {
        var clock = new MutableClock(new DateTime(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc));
        var tenant = new MutableTenantContext();
        var protector = new AesGcmSecretProtector(CryptoOpts);
        var ipHash = new HmacIpHashService(SecurityOpts);

        var opts = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"webhooks-{Guid.NewGuid():N}")
            .Options;

        await using var db = new ApplicationDbContext(opts, tenant, clock);

        var org = new Organization { Name = "Kalibre Akademi", Slug = "kalibre-akademi" };
        var admin = new User
        {
            OrganizationId = org.Id,
            FullName = "Admin",
            Email = "admin@ka.com",
            PasswordHash = [1],
            PasswordSalt = [1],
            PasswordIterations = 210_000,
            Role = UserRole.OrgAdmin
        };
        db.Organizations.Add(org);
        db.Users.Add(admin);
        await db.SaveChangesAsync();

        tenant.Set(org.Id, admin.Id, nameof(UserRole.OrgAdmin));

        // 1. Create webhook endpoint -> secret encrypted at rest (never stored plaintext!)
        var allowAllValidator = new StubUrlValidator(allow: true);
        var createHandler = new CreateWebhookEndpointCommandHandler(db, tenant, allowAllValidator, protector, ipHash);
        var created = await createHandler.Handle(
            new CreateWebhookEndpointCommand(
                "https://hooks.partner.example/badgequill",
                [WebhookEventTypes.DocumentIssued, WebhookEventTypes.DocumentRevoked]),
            CancellationToken.None);

        Assert.StartsWith("whsec_", created.SigningSecret);

        var persistedEndpoint = await db.WebhookEndpoints.AsNoTracking().FirstAsync(e => e.Id == created.Endpoint.Id);
        Assert.StartsWith("v1:", persistedEndpoint.SigningSecretEncrypted);
        Assert.DoesNotContain(created.SigningSecret, persistedEndpoint.SigningSecretEncrypted);

        // 2. Enqueue subscribed event -> outbox row created; unsubscribed event ignored
        var enqueuer = new WebhookEventEnqueuer(db, clock);
        await enqueuer.EnqueueEventAsync(org.Id, WebhookEventTypes.DocumentVerified, new { code = "IGNORED" });
        await enqueuer.EnqueueEventAsync(org.Id, WebhookEventTypes.DocumentIssued, new { code = "BQ-2026-HOOK0001" });
        await db.SaveChangesAsync();

        var deliveries = await db.WebhookDeliveries.AsNoTracking().ToListAsync();
        Assert.Single(deliveries);
        Assert.Equal(WebhookDeliveryStatus.Pending, deliveries[0].Status);

        // 3. Dispatch with 200 OK -> receiver validates X-Signature-256 using one-time signing secret!
        var recordingHandler = new RecordingHttpHandler(HttpStatusCode.OK);
        var webhookOpts = Options.Create(new WebhookOptions { MaxDeliveryAttempts = 3, BatchSize = 10 });
        var dispatcher = new WebhookDispatcherProcessor(
            db,
            new StubHttpClientFactory(recordingHandler),
            allowAllValidator,
            protector,
            clock,
            webhookOpts,
            NullLogger<WebhookDispatcherProcessor>.Instance);

        var dispatchedCount = await dispatcher.DispatchPendingDeliveriesAsync();
        Assert.Equal(1, dispatchedCount);
        Assert.Single(recordingHandler.CapturedRequests);

        var captured = recordingHandler.CapturedRequests[0];
        Assert.Equal(WebhookEventTypes.DocumentIssued, captured.EventHeader);
        var expectedSignature = WebhookDispatcherProcessor.ComputeWebhookSignature(
            long.Parse(captured.TimestampHeader!),
            captured.Body,
            created.SigningSecret);
        Assert.Equal(expectedSignature, captured.SignatureHeader);

        var deliveredRow = await db.WebhookDeliveries.AsNoTracking().FirstAsync(d => d.Id == deliveries[0].Id);
        Assert.Equal(WebhookDeliveryStatus.Delivered, deliveredRow.Status);
        Assert.Equal(200, deliveredRow.ResponseStatusCode);

        // 4. Retry exponential backoff -> DeadLetter after 3 consecutive 500 errors
        await enqueuer.EnqueueEventAsync(org.Id, WebhookEventTypes.DocumentRevoked, new { code = "BQ-2026-FAIL0001" });
        await db.SaveChangesAsync();

        var failingDispatcher = new WebhookDispatcherProcessor(
            db,
            new StubHttpClientFactory(new RecordingHttpHandler(HttpStatusCode.InternalServerError)),
            allowAllValidator,
            protector,
            clock,
            webhookOpts,
            NullLogger<WebhookDispatcherProcessor>.Instance);

        // Attempt 1 -> Retrying (+30s)
        Assert.Equal(1, await failingDispatcher.DispatchPendingDeliveriesAsync());
        var failedRow = await db.WebhookDeliveries.AsNoTracking().FirstAsync(d => d.EventType == WebhookEventTypes.DocumentRevoked);
        Assert.Equal(WebhookDeliveryStatus.Retrying, failedRow.Status);
        Assert.Equal(1, failedRow.AttemptCount);
        Assert.Equal(clock.UtcNow.AddSeconds(30), failedRow.NextRetryAtUtc);

        // Attempt 2 -> Retrying (+2m)
        clock.AdvanceMinutes(1);
        Assert.Equal(1, await failingDispatcher.DispatchPendingDeliveriesAsync());
        failedRow = await db.WebhookDeliveries.AsNoTracking().FirstAsync(d => d.Id == failedRow.Id);
        Assert.Equal(WebhookDeliveryStatus.Retrying, failedRow.Status);
        Assert.Equal(2, failedRow.AttemptCount);

        // Attempt 3 -> DeadLetter
        clock.AdvanceMinutes(5);
        Assert.Equal(1, await failingDispatcher.DispatchPendingDeliveriesAsync());
        failedRow = await db.WebhookDeliveries.AsNoTracking().FirstAsync(d => d.Id == failedRow.Id);
        Assert.Equal(WebhookDeliveryStatus.DeadLetter, failedRow.Status);
        Assert.Null(failedRow.NextRetryAtUtc);

        // 5. DNS Rebinding Defense: URL validator rejects at delivery time -> immediate DeadLetter, ZERO HTTP call!
        await enqueuer.EnqueueEventAsync(org.Id, WebhookEventTypes.DocumentIssued, new { code = "BQ-2026-SSRF0001" });
        await db.SaveChangesAsync();

        var ssrfRecording = new RecordingHttpHandler(HttpStatusCode.OK);
        var rebindingBlockedDispatcher = new WebhookDispatcherProcessor(
            db,
            new StubHttpClientFactory(ssrfRecording),
            new StubUrlValidator(allow: false),
            protector,
            clock,
            webhookOpts,
            NullLogger<WebhookDispatcherProcessor>.Instance);

        Assert.Equal(1, await rebindingBlockedDispatcher.DispatchPendingDeliveriesAsync());
        Assert.Empty(ssrfRecording.CapturedRequests);
        var blockedRow = await db.WebhookDeliveries.AsNoTracking().FirstAsync(d => d.PayloadJson.Contains("BQ-2026-SSRF0001"));
        Assert.Equal(WebhookDeliveryStatus.DeadLetter, blockedRow.Status);
        Assert.Contains("SSRF", blockedRow.LastError);
    }

    private sealed class StubUrlValidator(bool allow) : IWebhookUrlValidator
    {
        public Task<WebhookUrlCheckResult> ValidateAsync(string url, CancellationToken cancellationToken = default)
            => Task.FromResult(allow
                ? new WebhookUrlCheckResult(true, null)
                : new WebhookUrlCheckResult(false, "Resolved IP is in restricted range 169.254.0.0/16."));
    }

    private sealed record CapturedWebhookRequest(string? EventHeader, string? TimestampHeader, string? SignatureHeader, string Body);

    private sealed class RecordingHttpHandler(HttpStatusCode responseStatus) : HttpMessageHandler
    {
        public List<CapturedWebhookRequest> CapturedRequests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is not null ? await request.Content.ReadAsStringAsync(cancellationToken) : string.Empty;
            request.Headers.TryGetValues("X-BadgeQuill-Event", out var ev);
            request.Headers.TryGetValues("X-BadgeQuill-Timestamp", out var ts);
            request.Headers.TryGetValues("X-Signature-256", out var sig);

            CapturedRequests.Add(new CapturedWebhookRequest(
                ev?.FirstOrDefault(),
                ts?.FirstOrDefault(),
                sig?.FirstOrDefault(),
                body));

            return new HttpResponseMessage(responseStatus);
        }
    }

    private sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class MutableTenantContext : ITenantContext
    {
        public Guid? OrganizationId { get; private set; }
        public Guid? UserId { get; private set; }
        public string? Role { get; private set; }
        public bool IsPlatformAdmin => IsAuthenticated && Role == nameof(UserRole.PlatformAdmin);
        public bool IsAuthenticated { get; private set; }

        public void Set(Guid? organizationId, Guid userId, string role)
        {
            OrganizationId = organizationId;
            UserId = userId;
            Role = role;
            IsAuthenticated = true;
        }
    }

    private sealed class MutableClock(DateTime initialUtc) : IDateTimeProvider
    {
        private DateTime _now = initialUtc;
        public DateTime UtcNow => _now;
        public DateTime UtcNowMicrosecondPrecision => DateTimePrecision.TruncateToMicroseconds(_now);
        public void AdvanceMinutes(int minutes) => _now = _now.AddMinutes(minutes);
    }
}
