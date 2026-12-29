using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using SaludPass.Domain.Exceptions;

namespace SaludPass.Api.Middleware;

/// <summary>
/// Manejo centralizado de errores en formato ProblemDetails (RFC 7807) sin filtrar stack traces.
/// </summary>
public class GlobalExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;

    public GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (DomainException ex)
        {
            await WriteProblemAsync(context, ex.StatusCode, ex.ErrorCode, ex.Message);
        }
        catch (Exception ex)
        {
            var correlationId = context.Items[CorrelationIdMiddleware.HeaderName]?.ToString();
            _logger.LogError(ex, "Error no controlado. CorrelationId={CorrelationId}", correlationId);
            await WriteProblemAsync(
                context,
                StatusCodes.Status500InternalServerError,
                "INTERNAL_SERVER_ERROR",
                "Ocurrió un error interno procesando la solicitud.");
        }
    }

    private static async Task WriteProblemAsync(HttpContext context, int statusCode, string errorCode, string detail)
    {
        if (context.Response.HasStarted)
            return;

        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/problem+json";

        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = errorCode,
            Detail = detail,
            Instance = context.Request.Path
        };
        problem.Extensions["errorCode"] = errorCode;
        problem.Extensions["correlationId"] = context.Items[CorrelationIdMiddleware.HeaderName]?.ToString();

        await context.Response.WriteAsync(JsonSerializer.Serialize(problem));
    }
}
