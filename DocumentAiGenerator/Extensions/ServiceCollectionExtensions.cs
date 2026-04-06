using System.Data;
using DocumentAiGenerator.Services;
using Microsoft.Data.SqlClient;

namespace DocumentAiGenerator.Extensions
{
    public static class ServiceCollectionExtensions
    {
        public static IServiceCollection AddChatServices(this IServiceCollection services, IConfiguration configuration)
        {
            // Database connection
            services.AddScoped<IDbConnection>(provider =>
            {
                var connectionString = configuration.GetConnectionString("AssistantChat");
                return new SqlConnection(connectionString);
            });

            // HTTP clients
            services.AddHttpClient("N8nClient", client =>
            {
                var baseUrl = configuration["N8nSettings:BaseUrl"];
                if (!string.IsNullOrEmpty(baseUrl))
                {
                    client.BaseAddress = new Uri(baseUrl);
                }
                client.Timeout = TimeSpan.FromSeconds(30);
            });

            // Services
            services.AddScoped<ChatService>();

            return services;
        }
    }


}
