var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.MapGet("/api/users", () =>
{
    var users = new[]
    {
        new { Id = 1, Name = "Ana Gómez", Plan = "Enterprise" },
        new { Id = 2, Name = "Carlos Ruiz", Plan = "Pro" },
        new { Id = 3, Name = "Laura Díaz", Plan = "Free" }
    };

    return Results.Ok(users);
});

app.Run();