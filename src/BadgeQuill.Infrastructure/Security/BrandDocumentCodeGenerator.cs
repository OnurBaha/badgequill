using BadgeQuill.Application.Abstractions;
using BadgeQuill.Core.Abstractions;
using BadgeQuill.Core.Options;
using BadgeQuill.Core.Security;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Infrastructure.Security;

public sealed class BrandDocumentCodeGenerator(
    IOptions<BrandOptions> brandOptions,
    IDateTimeProvider dateTimeProvider) : IDocumentCodeGenerator
{
    public string GenerateDocumentCode(int? year = null)
    {
        return CrockfordCodeGenerator.Generate(
            brandOptions.Value.CodePrefix,
            year ?? dateTimeProvider.UtcNow.Year);
    }
}
