var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.MapGet("/api/products", () =>
    {
        var products = new[]
        {
            new
            {
                Id = 1,
                Name = "Mechanical Keyboard",
                Price = 2500000
            },
            new
            {
                Id = 2,
                Name = "Gaming Mouse",
                Price = 150000
            },
            new
            {
                Id = 3,
                Name = "Monitor 27",
                Price = 950000
            }
        };
        
        return Results.Ok(products);
    });

app.Run();
