using System.Globalization;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;

namespace SmartApiGateway;

public sealed class RateLimitMiddleware
{

    private readonly RequestDelegate _next;
    private readonly IDatabase _redisDb;
    private readonly IDbContextFactory<GatewayDbContext> _dbContextFactory;
    private readonly ILogger<RateLimitMiddleware> _logger;

    public RateLimitMiddleware(
        RequestDelegate next,
        IConnectionMultiplexer redis,
        IDbContextFactory<GatewayDbContext> dbContextFactory,
        ILogger<RateLimitMiddleware> logger)
    {
        _next = next;
        _redisDb = redis.GetDatabase();
        _dbContextFactory = dbContextFactory;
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

        var apiKeyValue = apiKeyValues.First()!.Trim();

        await using var db = await _dbContextFactory.CreateDbContextAsync();
        
        var apiKeyRecord = await db.ApiKeys
            .AsNoTracking()
            .Include(k => k.Plan)
            .FirstOrDefaultAsync(k => k.Key == apiKeyValue && k.IsActive);
        
        if (apiKeyRecord is null)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { error = "Invalid or inactive API Key" });
            return;
        }
        
        var MaxRequestsPerMinute = apiKeyRecord.Plan.MaxRequestsPerMinute;
        var clientName = apiKeyRecord.ClientName;

        var nowUtc = DateTime.UtcNow;
        var windowId = nowUtc.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);
        var redisKey = $"rate:{apiKeyValue}:{windowId}";

        var currentCount = await _redisDb.StringIncrementAsync(redisKey);
        if (currentCount == 1)
        {
            await _redisDb.KeyExpireAsync(redisKey, TimeSpan.FromSeconds(60));
        }

        var remaining = Math.Max(0, MaxRequestsPerMinute - (int)currentCount);
        
        context.Response.OnStarting(() =>
        {
            context.Response.Headers["X-RateLimit-Limit"] =
                MaxRequestsPerMinute.ToString(CultureInfo.InvariantCulture);
            context.Response.Headers["X-RateLimit-Remaining"] = 
                remaining.ToString(CultureInfo.InvariantCulture);
            return Task.CompletedTask;
        });

        if (currentCount > MaxRequestsPerMinute)
        {
            var secondsRemaining = Math.Max(1, 60 - nowUtc.Second);
            
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.Response.Headers.RetryAfter = secondsRemaining.ToString(CultureInfo.InvariantCulture);

            _logger.LogWarning(
                "Rate limit excedido para {Client} ({Apikey}): {Count}/{Limit}",
                clientName,
                apiKeyValue,
                currentCount,
                MaxRequestsPerMinute);

            await context.Response.WriteAsJsonAsync(new
            {
                error = "Rate limit exceeded",
                client = clientName,
                limitPerMinute = MaxRequestsPerMinute,
                retryAfterSeconds = secondsRemaining
            });
            return;
        }
        
        context.Items["ClientName"] = clientName;
        await _next(context);
    }
}