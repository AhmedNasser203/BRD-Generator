// Models/DocumentModels.cs - Updated Document Models
using System.Text.Json;
using DocumentAiGenerator.Models;

namespace DocumentAiGenerator.Middlewares
{
    // Exception Middleware
    public class DynamicDocumentsExceptionMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<DynamicDocumentsExceptionMiddleware> _logger;

        public DynamicDocumentsExceptionMiddleware(RequestDelegate next, ILogger<DynamicDocumentsExceptionMiddleware> logger)
        {
            _next = next;
            _logger = logger;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            try
            {
                await _next(context);
            }
            catch (ValidationException vex)
            {
                _logger.LogWarning(vex, "Validation error: {Message}", vex.Message);
                context.Response.StatusCode = 400;
                await context.Response.WriteAsync(JsonSerializer.Serialize(new { error = vex.Message }));
            }
            catch (UnauthorizedAccessException uaex)
            {
                _logger.LogWarning(uaex, "Unauthorized access: {Message}", uaex.Message);
                context.Response.StatusCode = 403;
                await context.Response.WriteAsync(JsonSerializer.Serialize(new { error = "غير مصرح بالوصول" }));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unhandled exception in document processing");
                context.Response.StatusCode = 500;
                await context.Response.WriteAsync(JsonSerializer.Serialize(new { error = "حدث خطأ في النظام" }));
            }
        }
    }
}