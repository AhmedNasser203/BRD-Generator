// Models/DocumentModels.cs - Updated Document Models
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace DocumentAiGenerator.Services
{
    // Health Check
    public class DynamicDocumentsHealthCheck : IHealthCheck
    {
        private readonly IServiceProvider _serviceProvider;

        public DynamicDocumentsHealthCheck(IServiceProvider serviceProvider)
        {
            _serviceProvider = serviceProvider;
        }

        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            try
            {
                using var scope = _serviceProvider.CreateScope();
                var chatService = scope.ServiceProvider.GetRequiredService<ChatService>();
                var templates = await chatService.GetActiveTemplatesAsync();

                return HealthCheckResult.Healthy($"Document system healthy with {templates.Count} document types available");
            }
            catch (Exception ex)
            {
                return HealthCheckResult.Unhealthy("Document system unhealthy", ex);
            }
        }
    }
}