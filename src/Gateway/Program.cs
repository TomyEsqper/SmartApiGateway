using Microsoft.EntityFrameworkCore;
using SmartApiGateway;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

var redisConnectionString = builder.Configuration.GetConnectionString("Redis") ?? "localhost:6379";
var postgresConnectionString = builder.Configuration.GetConnectionString("Postgres")
                               ?? throw new InvalidOperationException("Missing ConnectionStings:Postgres");

builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
    ConnectionMultiplexer.Connect(redisConnectionString));

builder.Services.AddDbContextFactory<GatewayDbContext>(options =>
    options.UseNpgsql(postgresConnectionString));

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();

app.UseMiddleware<RateLimitMiddleware>();

app.MapReverseProxy();

app.Run();
        