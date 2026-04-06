using DocumentAiGenerator.Hubs;

namespace DocumentAiGenerator.Extensions
{
    // SignalR Configuration in Program.cs (إضافة هذا للكود الموجود)
    public static class SignalRExtensions
    {
        public static IServiceCollection AddSignalRSupport(this IServiceCollection services)
        {
            services.AddSignalR(options =>
            {
                options.EnableDetailedErrors = true;
                options.KeepAliveInterval = TimeSpan.FromSeconds(15);
                options.ClientTimeoutInterval = TimeSpan.FromSeconds(30);
                options.HandshakeTimeout = TimeSpan.FromSeconds(15);
            });

            return services;
        }

        public static WebApplication UseSignalRSupport(this WebApplication app)
        {
            app.MapHub<ChatHub>("/chatHub");
            return app;
        }
    }


}
