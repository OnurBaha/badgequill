namespace BadgeQuill.Core.Exceptions;

public abstract class AppException(string message, string errorCode, int statusCode) : Exception(message)
{
    public string ErrorCode { get; } = errorCode;
    public int StatusCode { get; } = statusCode;
}

public sealed class ValidationAppException : AppException
{
    public IReadOnlyDictionary<string, string[]> Errors { get; }

    public ValidationAppException(IDictionary<string, string[]> errors)
        : base("One or more validation errors occurred.", "validation_error", 400)
    {
        Errors = new Dictionary<string, string[]>(errors, StringComparer.Ordinal);
    }

    public ValidationAppException(string field, string errorMessage)
        : this(new Dictionary<string, string[]> { [field] = [errorMessage] })
    {
    }
}

public sealed class UnauthorizedAppException(string message = "Authentication is required.", string errorCode = "unauthorized")
    : AppException(message, errorCode, 401);

public sealed class ForbiddenAppException(string message = "You do not have permission to perform this action.", string errorCode = "forbidden")
    : AppException(message, errorCode, 403);

public sealed class NotFoundAppException(string message = "The requested resource was not found.", string errorCode = "not_found")
    : AppException(message, errorCode, 404);

public sealed class ConflictAppException(string message, string errorCode = "conflict")
    : AppException(message, errorCode, 409);

public sealed class BusinessRuleAppException(string message, string errorCode = "business_rule_violation")
    : AppException(message, errorCode, 422);
