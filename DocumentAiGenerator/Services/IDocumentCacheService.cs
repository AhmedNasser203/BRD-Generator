// Models/DocumentModels.cs - Updated Document Models
namespace DocumentAiGenerator.Services;

// Cache and Service Interfaces
public interface IDocumentCacheService
{
    Task<T> GetAsync<T>(string key) where T : class;
    Task SetAsync<T>(string key, T value, TimeSpan? expiration = null) where T : class;
    Task RemoveAsync(string key);
    Task ClearAsync();
}
