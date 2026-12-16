using System.Text.Json;
using BadgeQuill.Core.Exceptions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BadgeQuill.WebAPI.Middleware;

/// <summary>
/// Translates application, validation, concurrency, and database errors into consistent
/// RFC 7807 ProblemDetails JSON without leaking stack traces or internal schema details.
/// </summary>
public sealed class ExceptionHandlingMiddleware(
    RequestDelegate next,
    ILogger<ExceptionHandlingMiddleware> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex)
        {
            await HandleExceptionAsync(context, ex);
        }
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        if (context.Response.HasStarted)
        {
            logger.LogWarning(exception, "Response already started before handling exception.");
            throw exception;
        }

        ProblemDetails problem;

        switch (exception)
        {
            case ValidationAppException validationEx:
                problem = new ValidationProblemDetails(
                    validationEx.Errors.ToDictionary(kvp => kvp.Key, kvp => kvp.Value, StringComparer.Ordinal))
                {
                    Status = validationEx.StatusCode,
                    Title = "Validation Failed",
                    Detail = validationEx.Message,
                    Type = "https://httpstatuses.com/400",
                    Instance = context.Request.Path
                };
                problem.Extensions["code"] = validationEx.ErrorCode;
                break;

            case AppException appEx:
                problem = new ProblemDetails
                {
                    Status = appEx.StatusCode,
                    Title = GetTitleForStatus(appEx.StatusCode),
                    Detail = appEx.Message,
                    Type = $"https://httpstatuses.com/{appEx.StatusCode}",
                    Instance = context.Request.Path
                };
                problem.Extensions["code"] = appEx.ErrorCode;
                break;

            case DbUpdateConcurrencyException concurrencyEx:
                logger.LogWarning(concurrencyEx, "Optimistic concurrency conflict on {Path}", context.Request.Path);
                problem = new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = "Concurrency Conflict",
                    Detail = "The record was modified by another operation. Please reload and try again.",
                    Type = "https://httpstatuses.com/409",
                    Instance = context.Request.Path
                };
                problem.Extensions["code"] = "concurrency_conflict";
                break;

            case DbUpdateException dbEx when dbEx.InnerException is PostgresException pgEx &&
                                             pgEx.SqlState == PostgresErrorCodes.UniqueViolation:
                logger.LogWarning(dbEx, "Unique constraint violation on {Path}", context.Request.Path);
                problem = new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = "Conflict",
                    Detail = "A conflicting record already exists.",
                    Type = "https://httpstatuses.com/409",
                    Instance = context.Request.Path
                };
                problem.Extensions["code"] = "unique_constraint_violation";
                break;

            default:
                logger.LogError(exception, "Unhandled exception on {Method} {Path}", context.Request.Method, context.Request.Path);
                problem = new ProblemDetails
                {
                    Status = StatusCodes.Status500InternalServerError,
                    Title = "Internal Server Error",
                    Detail = "An unexpected error occurred while processing your request.",
                    Type = "https://httpstatuses.com/500",
                    Instance = context.Request.Path
                };
                problem.Extensions["code"] = "internal_server_error";
                break;
        }

        problem.Extensions["traceId"] = context.TraceIdentifier;

        context.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/problem+json";

        await context.Response.WriteAsync(JsonSerializer.Serialize(problem, problem.GetType(), JsonOptions));
    }

    private static string GetTitleForStatus(int statusCode) => statusCode switch
    {
        400 => "Bad Request",
        401 => "Unauthorized",
        403 => "Forbidden",
        404 => "Not Found",
        409 => "Conflict",
        422 => "Unprocessable Entity",
        _ => "Error"
    };
}
