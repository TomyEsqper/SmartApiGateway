using System.Globalization;
using StackExchange.Redis;

namespace SmartApiGateway;

public sealed class RateLimitMiddleware
{
    private record ClientPlan(string ClientName, int MaxRequestsPerMinute);

    private static readonly Dictionary<string, ClientPlan> ApiKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["free-key-123"] = new("Demo Free Client", 5),
        ["pro-key-456"] = new("Demo Pro Client", 20),
        ["enterprise-key-789"] = new("Demo Enterprise Client", 100)
    };

    private readonly RequestDelegate _next;
    private readonly IDatabase _redisDb;
    private readonly ILogger<RateLimitMiddleware> _logger;

    public RateLimitMiddleware(
        RequestDelegate next,
        IConnectionMultiplexer redis,
        ILogger<RateLimitMiddleware> logger)
    {
        _next = next;
        _redisDb = redis.GetDatabase();
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Headers.TryGetValue("X-Api-Key", out var apiKeyValues) ||
            string.IsNullOrWhiteSpace(apiKeyValues.FirstOrDefault()))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { error = "Missing X-Api-Key header" });
            return;
        }

        var apiKey = apiKeyValues.First()!.Trim();
        if (!ApiKeys.TryGetValue(apiKey, out var plan))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { error = "Invalid API Key" });
            return;
        }

        var nowUtc = DateTime.UtcNow;
        var windowId = nowUtc.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);
        var redisKey = $"rate:{apiKey}:{windowId}";

        var currentCount = await _redisDb.StringIncrementAsync(redisKey);
        if (currentCount == 1)
        {
            await _redisDb.KeyExpireAsync(redisKey, TimeSpan.FromSeconds(60));
        }

        var remaining = Math.Max(0, plan.MaxRequestsPerMinute - (int)currentCount);
        
        context.Response.OnStarting(() =>
        {
            context.Response.Headers["X-RateLimit-Limit"] =
                plan.MaxRequestsPerMinute.ToString(CultureInfo.InvariantCulture);
            context.Response.Headers["X-RateLimit-Remaining"] = 
                remaining.ToString(CultureInfo.InvariantCulture);
            return Task.CompletedTask;
        });

        if (currentCount > plan.MaxRequestsPerMinute)
        {
            var secondsRemaining = Math.Max(1,60 - nowUtc.Second);
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.Response.Headers.RetryAfter = secondsRemaining.ToString(CultureInfo.InvariantCulture);

            _logger.LogWarning(
                "Rate limit excedido para {Client} ({Apikey}): {Count}/{Limit}",
                plan.ClientName,
                apiKey,
                currentCount,
                plan.MaxRequestsPerMinute);

            await context.Response.WriteAsJsonAsync(new
            {
                error = "Rate limit exceeded",
                client = plan.ClientName,
                limitPerMinute = plan.MaxRequestsPerMinute,
                retryAfterSeconds = secondsRemaining
            });
            return;
        }
        
        context.Items["ClientName"] = plan.ClientName;
        await _next(context);
    }
}