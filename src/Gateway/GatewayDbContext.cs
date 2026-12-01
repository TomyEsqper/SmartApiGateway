using Microsoft.EntityFrameworkCore;

namespace SmartApiGateway;

public sealed class Plan
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int MaxRequestsPerMinute { get; set; }
    public List<ApiKey> ApiKeys { get; set; } = [];
}

public sealed class ApiKey
{
    public int Id { get; set; }
    public string Key { get; set; } = string.Empty;
    public string ClientName { get; set; } = string.Empty;
    public int PlanId { get; set; }
    public Plan Plan { get; set; } = null;
    public bool IsActive { get; set; }
}

public sealed class GatewayDbContext (DbContextOptions<GatewayDbContext> options) : DbContext(options)
{
    public DbSet<Plan> Plans => Set<Plan>();
    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Mapeo explicito a nombres en snake_case de PostgreSQL
        modelBuilder.Entity<Plan>(entity =>
        {
            entity.ToTable("plans");
            entity.HasKey(p => p.Id);
            entity.Property(p => p.Id).HasColumnName("id");
            entity.Property(p => p.Name).HasColumnName("name");
            entity.Property(p => p.MaxRequestsPerMinute).HasColumnName("max_requests_per_minute");
        });
        
        modelBuilder.Entity<ApiKey>(entity =>
        {
            entity.ToTable("api_keys");
            entity.HasKey(k => k.Id);
            entity.Property(k => k.Id).HasColumnName("id");
            entity.Property(k => k.Key).HasColumnName("api_key");
            entity.Property(k => k.ClientName).HasColumnName("client_name");
            entity.Property(k => k.PlanId).HasColumnName("plan_id");
            entity.Property(k => k.IsActive).HasColumnName("is_active");
            
            entity.HasOne(k => k.Plan)
                .WithMany(p => p.ApiKeys)
                .HasForeignKey(k => k.PlanId);
        });
    }
}