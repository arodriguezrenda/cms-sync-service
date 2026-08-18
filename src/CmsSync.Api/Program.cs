using CmsSync.Api.Authentication;
using CmsSync.Api.OpenApi;
using CmsSync.Core.Ingestion;
using CmsSync.Infrastructure.Ingestion;
using CmsSync.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = 1024 * 1024;
});

var connectionString = builder.Configuration.GetConnectionString("CmsDatabase")
    ?? throw new InvalidOperationException("Connection string 'CmsDatabase' is required.");

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.MaxDepth = 32;
        options.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
    });
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer<BasicAuthenticationDocumentTransformer>();
    options.AddOperationTransformer<BasicAuthenticationOperationTransformer>();
});

builder.Services.AddDbContextFactory<CmsWriteDbContext>(options =>
    options.UseSqlite(connectionString));
builder.Services.AddDbContext<CmsReadDbContext>(options =>
    options.UseSqlite(connectionString)
        .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ICmsEventValidator, CmsEventValidator>();
builder.Services.AddScoped<ICmsEventProcessor, CmsEventProcessor>();
builder.Services.AddCmsBasicAuthentication(builder.Configuration);

var app = builder.Build();

app.UseExceptionHandler();
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference(options =>
    {
        options.Title = "CMS Sync Service";
        options.HideClientButton = true;
    });
}

app.MapControllers();

if (builder.Configuration.GetValue("Database:ApplyMigrationsOnStartup", true))
{
    await using var scope = app.Services.CreateAsyncScope();
    var contextFactory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<CmsWriteDbContext>>();
    await using var context = await contextFactory.CreateDbContextAsync();
    await context.Database.MigrateAsync();
}

await app.RunAsync();

public partial class Program;
