using System;
using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Authentication.Cookies;
using DocumentAiGenerator.Services;
using DocumentAiGenerator.Repositories;
using DocumentAiGenerator.Middlewares;
using DocumentAiGenerator.Models;
using DocumentAiGenerator.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Caching.Memory;

// Register Syncfusion community license
Syncfusion.Licensing.SyncfusionLicenseProvider.RegisterLicense(
    new ConfigurationBuilder().AddJsonFile("appsettings.json").Build()["SyncfusionLicenseKey"] ?? string.Empty);

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------------------
// Add essential services to the DI container
// ---------------------------------------------------------------------------

builder.Services.AddControllersWithViews();
builder.Services.AddHttpClient();
builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache();

// ---------------------------------------------------------------------------
// Authentication configuration
// ---------------------------------------------------------------------------

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Auth/Login";
        options.LogoutPath = "/Auth/Logout";
        options.AccessDeniedPath = "/Auth/Login";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.Cookie.Name = "CSTDocumentGenerator";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    });

builder.Services.AddAuthorization();

// ---------------------------------------------------------------------------
// SSE (replaces SignalR)
// ---------------------------------------------------------------------------

builder.Services.AddSingleton<SseConnectionManager>();

// ---------------------------------------------------------------------------
// Configuration and DB Connection
// ---------------------------------------------------------------------------

var configuration = builder.Configuration;

// Syncfusion renders the PDF export. Without a registered key every page carries a trial-version watermark.
// Keep the key out of source control: user secrets or the Syncfusion__LicenseKey environment variable.
var syncfusionLicenseKey = configuration["Syncfusion:LicenseKey"];
if (!string.IsNullOrWhiteSpace(syncfusionLicenseKey))
    Syncfusion.Licensing.SyncfusionLicenseProvider.RegisterLicense(syncfusionLicenseKey);
var connectionString = configuration.GetConnectionString("DynamicDocumentsAssistant");

builder.Services.AddScoped<IDbConnection>(_ => new SqlConnection(connectionString));

// ---------------------------------------------------------------------------
// Configure N8N Settings via IOptions and inject HttpClient
// ---------------------------------------------------------------------------

builder.Services.Configure<N8nSettings>(configuration.GetSection("N8nSettings"));
builder.Services.Configure<DocxSettings>(configuration.GetSection("DocxSettings"));
builder.Services.Configure<QualitySettings>(configuration.GetSection("QualitySettings"));
builder.Services.AddScoped<N8nService>();

builder.Services.AddHttpClient<N8nService>((provider, client) =>
{
    var settings = provider.GetRequiredService<IOptions<N8nSettings>>().Value;

    if (!string.IsNullOrWhiteSpace(settings.BaseUrl))
    {
        client.BaseAddress = new Uri(settings.BaseUrl);
        client.Timeout = TimeSpan.FromMinutes(10);

        if (!string.IsNullOrWhiteSpace(settings.ApiKey))
        {
            client.DefaultRequestHeaders.Add("Authorization", $"Bearer {settings.ApiKey}");
        }
    }
});

// ---------------------------------------------------------------------------
// Caching & Document Services
// ---------------------------------------------------------------------------

builder.Services.AddScoped<IDocumentCacheService, DocumentCacheService>();
builder.Services.AddScoped<IEncryptionService, EncryptionService>();

// ---------------------------------------------------------------------------
// Logging Filters
// ---------------------------------------------------------------------------

builder.Logging.AddFilter("MultiAiAgentsApp.Services", LogLevel.Information);

// ---------------------------------------------------------------------------
// Repositories
// ---------------------------------------------------------------------------

builder.Services.AddScoped<UserRepository>(p =>
    new UserRepository(connectionString, p.GetRequiredService<ILogger<UserRepository>>()));

builder.Services.AddScoped<BookmarkRepository>(p =>
    new BookmarkRepository(connectionString, p.GetRequiredService<ILogger<BookmarkRepository>>()));

builder.Services.AddScoped<TemplateRepository>(p =>
    new TemplateRepository(connectionString, p.GetRequiredService<ILogger<TemplateRepository>>()));

builder.Services.AddScoped<SessionRepository>(p =>
    new SessionRepository(connectionString, p.GetRequiredService<ILogger<SessionRepository>>()));

builder.Services.AddScoped<GeneratedDocumentRepository>(p =>
    new GeneratedDocumentRepository(connectionString, p.GetRequiredService<ILogger<GeneratedDocumentRepository>>()));

builder.Services.AddScoped<DynamicFieldsRepository>(p =>
    new DynamicFieldsRepository(connectionString, p.GetRequiredService<ILogger<DynamicFieldsRepository>>()));

builder.Services.AddScoped<AiLogRepository>(p =>
    new AiLogRepository(connectionString, p.GetRequiredService<ILogger<AiLogRepository>>()));

builder.Services.AddScoped<AiQueueRepository>(p =>
    new AiQueueRepository(connectionString, p.GetRequiredService<ILogger<AiQueueRepository>>()));

builder.Services.AddScoped<VersionRepository>(p =>
    new VersionRepository(connectionString, p.GetRequiredService<ILogger<VersionRepository>>()));

builder.Services.AddScoped<QualityRepository>(p =>
    new QualityRepository(connectionString, p.GetRequiredService<ILogger<QualityRepository>>()));

// ---------------------------------------------------------------------------
// BRS Agent Revamp (004) - Process Repository
// ---------------------------------------------------------------------------

builder.Services.AddScoped<ProcessRepository>(p =>
    new ProcessRepository(connectionString, p.GetRequiredService<ILogger<ProcessRepository>>()));

// ---------------------------------------------------------------------------
// 005 - Use Case Repository
// ---------------------------------------------------------------------------

builder.Services.AddScoped<UseCaseRepository>(p =>
    new UseCaseRepository(connectionString, p.GetRequiredService<ILogger<UseCaseRepository>>()));

builder.Services.AddScoped<PromptRepository>(p =>
    new PromptRepository(connectionString, p.GetRequiredService<ILogger<PromptRepository>>()));

// ---------------------------------------------------------------------------
// AI Orchestration Service (004)
// ---------------------------------------------------------------------------

builder.Services.AddScoped<AiOrchestrationService>();
builder.Services.AddScoped<IAiOrchestrationService>(p => p.GetRequiredService<AiOrchestrationService>());

// ---------------------------------------------------------------------------
// Business Services
// ---------------------------------------------------------------------------

builder.Services.AddScoped<ChatService>();
builder.Services.AddScoped<DynamicTemplateService>();
builder.Services.AddScoped<DynamicSessionManager>();
builder.Services.AddScoped<IContextBuilderService, ContextBuilderService>();
builder.Services.AddScoped<IDocxGeneratorService, DocxGeneratorService>();
builder.Services.AddScoped<IVersioningService, VersioningService>();
builder.Services.AddScoped<DynamicDocumentGenerator>();
builder.Services.AddScoped<GeneratedDocumentService>();
builder.Services.AddScoped<IQualityAnalysisService, QualityAnalysisService>();
builder.Services.AddScoped<WizardStateService>();
builder.Services.AddScoped<BackgroundAiProcessor>();
builder.Services.AddScoped<IDocumentImportService, BrsImportService>();
builder.Services.AddScoped<BrsQualityAuditService>();
builder.Services.AddScoped<BrsExportService>();

// ---------------------------------------------------------------------------
// 006 - Conversational BRS builder (n8n gathering agent → section wizard)
// ---------------------------------------------------------------------------

builder.Services.Configure<ConversationAgentSettings>(configuration.GetSection("ConversationAgent"));
builder.Services.AddSingleton<ConversationSessionGate>();
builder.Services.AddScoped<ConversationRepository>(p =>
    new ConversationRepository(connectionString, p.GetRequiredService<ILogger<ConversationRepository>>()));
builder.Services.AddScoped<ConversationService>();
builder.Services.AddScoped<SectionBuildProcessor>();
builder.Services.AddScoped<UseCaseAgentRunner>();
builder.Services.AddSingleton<QualityReviewProcessor>();

// ---------------------------------------------------------------------------
// Health Check + Background Jobs
// ---------------------------------------------------------------------------

builder.Services.AddHostedService<SessionCleanupService>();
builder.Services.AddHostedService<TemplateInitializer>();

//builder.Services.AddHealthChecks()
//    .AddCheck<DynamicDocumentsHealthCheck>("dynamic_documents")
//    .AddCheck("database", () =>
//    {
//        try
//        {
//            using var connection = new SqlConnection(connectionString);
//            connection.Open();
//            return Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy();
//        }
//        catch (Exception ex)
//        {
//            return Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Unhealthy("Database connection failed", ex);
//        }
//    });

// ---------------------------------------------------------------------------
// CORS Policy
// ---------------------------------------------------------------------------

//builder.Services.AddCors(options =>
//{
//    options.AddDefaultPolicy(cors =>
//    {
//        cors.WithOrigins(
//                "http://localhost:3000",
//                "https://localhost:3001",
//                "http://localhost:5000",
//                "https://localhost:5001")
//            .AllowAnyMethod()
//            .AllowAnyHeader()
//            .AllowCredentials();
//    });
//});

// ---------------------------------------------------------------------------
// Build app
// ---------------------------------------------------------------------------

var app = builder.Build();

// ---------------------------------------------------------------------------
// Middlewares
// ---------------------------------------------------------------------------

//app.UseMiddleware<DynamicDocumentsExceptionMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseCors();

app.UseAuthentication();
app.UseAuthorization();

// ---------------------------------------------------------------------------
// Endpoints
// ---------------------------------------------------------------------------

app.MapControllerRoute("default", "{controller=Chat}/{action=Index}/{id?}");
app.MapControllerRoute("chat_session", "Chat/{sessionId}", new { controller = "Chat", action = "Index" });

//app.MapControllerRoute("documents", "Documents/{action=Index}/{id?}", new { controller = "Documents" });

//app.MapControllerRoute("admin", "Admin/{controller=Sections}/{action=Index}/{id?}");

app.MapGet("/", (HttpContext context) =>
{
    return context.User.Identity?.IsAuthenticated == true
        ? Results.Redirect("/Chat")
        : Results.Redirect("/Auth/Login");
});

// ---------------------------------------------------------------------------
// Health & Diagnostics
// ---------------------------------------------------------------------------

//app.MapHealthChecks("/health");

//app.MapGet("/health/ready", async (IServiceProvider services) =>
//{
//    var cache = services.GetRequiredService<IMemoryCache>();

//    if (!cache.TryGetValue("health_ready_status", out object result))
//    {
//        try
//        {
//            var config = services.GetRequiredService<IConfiguration>();
//            var connString = config.GetConnectionString("DynamicDocumentsAssistant");

//            using var connection = new SqlConnection(connString);
//            await connection.OpenAsync();

//            var n8nService = services.GetRequiredService<N8nService>();
//            var n8nReady = await n8nService.TestConnectionAsync();

//            result = new
//            {
//                status = "ready",
//                timestamp = DateTime.UtcNow,
//                database = "connected",
//                n8n = n8nReady ? "connected" : "disconnected"
//            };

//            cache.Set("health_ready_status", result, TimeSpan.FromSeconds(30));
//        }
//        catch (Exception ex)
//        {
//            result = new
//            {
//                status = "not ready",
//                timestamp = DateTime.UtcNow,
//                error = ex.Message
//            };
//        }
//    }

//    return Results.Ok(result);
//});

//app.MapGet("/version", () => Results.Ok(new
//{
//    application = "CST Document Generator",
//    version = "1.0.0",
//    environment = app.Environment.EnvironmentName,
//    timestamp = DateTime.UtcNow
//}));

// ---------------------------------------------------------------------------
// Optional Seeding (dev only)
// ---------------------------------------------------------------------------

//if (app.Environment.IsDevelopment())
//{
//    app.MapGet("/seed-document-types", async (IServiceProvider services) =>
//    {
//        try
//        {
//            var templateRepo = services.GetRequiredService<TemplateRepository>();
//            var existingTypes = await templateRepo.GetActiveTemplatesAsync();

//            if (!existingTypes.Any())
//            {
//                var types = new[]
//                {
//                    new Template { Code = "BRS", DisplayName = "وثيقة متطلبات الأعمال", Description = "وثيقة تحدد متطلبات المشروع", Icon = "fas fa-briefcase", Color = "#3b82f6", IsActive = true },
//                    new Template { Code = "SRS", DisplayName = "وثيقة المتطلبات التقنية", Description = "وثيقة المتطلبات التقنية للنظام", Icon = "fas fa-cogs", Color = "#059669", IsActive = true },
//                    new Template { Code = "API", DisplayName = "وثيقة API", Description = "وثيقة توضح واجهات البرمجة", Icon = "fas fa-code", Color = "#dc2626", IsActive = true }
//                };

//                foreach (var t in types)
//                    await templateRepo.CreateTemplateAsync(t);

//                return Results.Ok(new { message = "Document types seeded successfully", count = types.Length });
//            }

//            return Results.Ok(new { message = "Document types already exist", count = existingTypes.Count });
//        }
//        catch (Exception ex)
//        {
//            return Results.Problem($"Seeding error: {ex.Message}");
//        }
//    });
//}

// ---------------------------------------------------------------------------
// Run the app
// ---------------------------------------------------------------------------

//Console.WriteLine($"✅ Starting CST Document Generator in {app.Environment.EnvironmentName}...");
//Console.WriteLine($"🔗 Database: {connectionString?.Split(';')[0]}");

app.Run();
