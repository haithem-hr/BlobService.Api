using BlobService.Api.Data;
using BlobService.Api.Middleware;
using BlobService.Api.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// --- Config ---
var auth = new AuthOptions();
builder.Configuration.GetSection("Auth").Bind(auth);

var backend = builder.Configuration.GetValue<string>("Storage:Backend")?.Trim().ToLowerInvariant()
              ?? "local";

var connectionString = builder.Configuration.GetConnectionString("Default")
                       ?? "Data Source=blobservice.db";

// --- Framework services ---
builder.Services.AddControllers();
builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
    p.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()));

builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlite(connectionString));

builder.Services.AddSingleton(auth);

// --- Storage backend wiring ---
switch (backend)
{
    case "local":
    {
        var opts = new LocalStorageOptions();
        builder.Configuration.GetSection("Storage:Local").Bind(opts);
        builder.Services.AddSingleton(opts);
        builder.Services.AddScoped<IBlobStorageService, LocalStorageService>();
        break;
    }
    case "database":
    {
        builder.Services.AddScoped<IBlobStorageService, DatabaseStorageService>();
        break;
    }
    case "s3":
    {
        var opts = new S3StorageOptions();
        builder.Configuration.GetSection("Storage:S3").Bind(opts);
        builder.Services.AddSingleton(opts);
        builder.Services.AddHttpClient<IBlobStorageService, S3StorageService>();
        break;
    }
    default:
        throw new InvalidOperationException($"Unknown Storage:Backend '{backend}'. Expected: local, database, s3.");
}

var app = builder.Build();

// Auto-create schema on startup. For a real deployment we'd use migrations.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
}

app.UseCors();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseMiddleware<AuthMiddleware>();

app.MapGet("/health", () => Results.Ok(new { status = "ok", backend }));
app.MapControllers();

app.Run();
