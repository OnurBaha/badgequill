using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using BadgeQuill.Core.Text;
using BadgeQuill.Core.Time;

namespace BadgeQuill.Core.Security;

public sealed record CanonicalDocumentInput(
    Guid OrganizationId,
    string DocumentCode,
    string Category,
    string Title,
    string RecipientName,
    string? RecipientEmail,
    DateTime? IssuedAtUtc,
    DateTime? ExpiresAtUtc,
    string? MetadataJson);

public sealed record CanonicalStatusInput(
    Guid DocumentId,
    Guid OrganizationId,
    string Status,
    DateTime? RevokedAtUtc,
    string? RevocationReason);

/// <summary>
/// Builds deterministic, injection-proof canonical JSON payloads for cryptographic signing
/// and live tamper verification:
/// - Structural JSON (eliminates delimiter-injection attacks)
/// - Recursively sorted object keys (Ordinal)
/// - Unicode NFC normalization on all text fields
/// - UTC timestamps truncated to microsecond precision (matching PostgreSQL timestamptz)
/// </summary>
public static class CanonicalPayloadBuilder
{
    private static readonly JsonSerializerOptions CanonicalJsonOptions = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string BuildContentPayload(CanonicalDocumentInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var metadataNode = ParseAndSortJson(input.MetadataJson);

        var root = new JsonObject
        {
            ["category"] = input.Category,
            ["documentCode"] = TextNormalizer.NormalizeUnicode(input.DocumentCode),
            ["expiresAtUtc"] = FormatUtc(input.ExpiresAtUtc),
            ["issuedAtUtc"] = FormatUtc(input.IssuedAtUtc),
            ["metadata"] = metadataNode,
            ["organizationId"] = input.OrganizationId.ToString("D"),
            ["recipientEmail"] = string.IsNullOrWhiteSpace(input.RecipientEmail)
                ? null
                : TextNormalizer.NormalizeEmail(input.RecipientEmail),
            ["recipientName"] = TextNormalizer.NormalizeUnicode(input.RecipientName),
            ["schemaVersion"] = "v1",
            ["title"] = TextNormalizer.NormalizeUnicode(input.Title)
        };

        return root.ToJsonString(CanonicalJsonOptions);
    }

    public static string BuildStatusPayload(CanonicalStatusInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var root = new JsonObject
        {
            ["documentId"] = input.DocumentId.ToString("D"),
            ["organizationId"] = input.OrganizationId.ToString("D"),
            ["revocationReason"] = string.IsNullOrWhiteSpace(input.RevocationReason)
                ? null
                : TextNormalizer.NormalizeUnicode(input.RevocationReason),
            ["revokedAtUtc"] = FormatUtc(input.RevokedAtUtc),
            ["schemaVersion"] = "status-v1",
            ["status"] = input.Status
        };

        return root.ToJsonString(CanonicalJsonOptions);
    }

    public static string NormalizeMetadataJson(string? rawJson)
    {
        var sorted = ParseAndSortJson(rawJson);
        return sorted.ToJsonString(CanonicalJsonOptions);
    }

    private static JsonNode ParseAndSortJson(string? rawJson)
    {
        if (string.IsNullOrWhiteSpace(rawJson))
        {
            return new JsonObject();
        }

        var parsed = JsonNode.Parse(rawJson);
        return parsed is null ? new JsonObject() : SortNode(parsed);
    }

    private static JsonNode SortNode(JsonNode node)
    {
        switch (node)
        {
            case JsonObject obj:
                var sortedObj = new JsonObject();
                foreach (var kvp in obj.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    var normalizedKey = TextNormalizer.NormalizeUnicode(kvp.Key);
                    sortedObj[normalizedKey] = kvp.Value is null ? null : SortNode(kvp.Value);
                }

                return sortedObj;

            case JsonArray arr:
                var sortedArr = new JsonArray();
                foreach (var item in arr)
                {
                    sortedArr.Add(item is null ? null : SortNode(item));
                }

                return sortedArr;

            case JsonValue val when val.TryGetValue<string>(out var str):
                return JsonValue.Create(TextNormalizer.NormalizeUnicode(str))!;

            default:
                return node.DeepClone();
        }
    }

    private static string? FormatUtc(DateTime? value)
    {
        if (!value.HasValue)
        {
            return null;
        }

        var truncated = DateTimePrecision.TruncateToMicroseconds(value.Value);
        return truncated.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture);
    }
}
