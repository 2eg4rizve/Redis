using System.Net;
using System.Text.Json;
using StackExchange.Redis;

namespace ProductCatalogApi.Helpers;

public sealed class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try { await next(context); }
        catch (RedisConnectionException exception)
        {
            logger.LogError(exception, "Redis is unavailable.");
            await WriteErrorAsync(context, HttpStatusCode.ServiceUnavailable, "Redis is unavailable. Start Redis and retry.");
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Unhandled request error.");
            await WriteErrorAsync(context, HttpStatusCode.InternalServerError, "An unexpected server error occurred.");
        }
    }

    private static async Task WriteErrorAsync(HttpContext context, HttpStatusCode status, string message)
    {
        context.Response.StatusCode = (int)status;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(JsonSerializer.Serialize(new { error = message }));
    }
}
