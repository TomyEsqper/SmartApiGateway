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
    
    private const string RateLimitLuaScript = """
        local count = redis.call("INCR", KEYS[1])
        if count == 1 then
        redis.call("EXPIRE", KEYS[1], tonumber(ARGV[1]))
        end
        return count
    """;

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
        if (apiKeyValue.Length > 128 || apiKeyValue.Any(char.IsControl))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { error = "Invalid API Key format" });
            return;
        }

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

        if (apiKeyRecord.Plan is null)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new { error = "API Key is not associated with a plan" });
            return;
        }
        
        var maxRequestsPerMinute = apiKeyRecord.Plan.MaxRequestsPerMinute;
        var clientName = apiKeyRecord.ClientName?.Trim() ?? string.Empty;
        
        if (string.IsNullOrWhiteSpace(clientName)) { clientName = "Unknown Client";}

        var nowUtc = DateTime.UtcNow;
        var windowId = nowUtc.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);
        var redisKey = $"rate:{apiKeyValue}:{windowId}";
        
        long currentCount;

        try
        {
            var result = await _redisDb.ScriptEvaluateAsync(
                RateLimitLuaScript,
                new RedisKey[] { redisKey},
                new RedisValue[] {60});
            currentCount = (long)result;
        }
        catch (RedisException ex)
        {
            _logger.LogError(ex, "Error al consultar Redis para rate limit de {ApiKey}", apiKeyValue);
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsJsonAsync(new { error = "Rate limiter temporarily unavailable" });
            return;
        }

        var remaining = Math.Max(0, maxRequestsPerMinute - (int)currentCount);
        
        context.Response.OnStarting(() =>
        {
            context.Response.Headers["X-RateLimit-Limit"] =
                maxRequestsPerMinute.ToString(CultureInfo.InvariantCulture);
            context.Response.Headers["X-RateLimit-Remaining"] = 
                remaining.ToString(CultureInfo.InvariantCulture);
            context.Response.Headers["X-Client-Name"] = 
                clientName;
            return Task.CompletedTask;
        });

        if (currentCount > maxRequestsPerMinute)
        {
            var secondsRemaining = Math.Max(1, 60 - nowUtc.Second);
            
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.Response.Headers.RetryAfter = secondsRemaining.ToString(CultureInfo.InvariantCulture);

            _logger.LogWarning(
                "Rate limit excedido para {Client} ({Apikey}): {Count}/{Limit}",
                clientName,
                apiKeyValue,
                currentCount,
                maxRequestsPerMinute);

            await context.Response.WriteAsJsonAsync(new
            {
                error = "Rate limit exceeded",
                client = clientName,
                limitPerMinute = maxRequestsPerMinute,
                retryAfterSeconds = secondsRemaining
            });
            return;
        }
        
        context.Items["ClientName"] = clientName;
        await _next(context);
    }
}