using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;
using System.Text.Json;
using System.Text;

namespace DocumentAiGenerator.Services
{
    public interface IContextBuilderService
    {
        Task<List<ContextField>> BuildContextAsync(string sessionId, string currentFieldDisplayName, string currentSectionName);
        Task<string> BuildStructuredContextJsonAsync(string sessionId, string currentFieldCode, string currentFieldDisplayName, string currentSectionName);
    }

    public class ContextBuilderService : IContextBuilderService
    {
        private readonly GeneratedDocumentRepository _generatedDocumentRepository;
        private readonly PromptRepository _promptRepository;
        private readonly ILogger<ContextBuilderService> _logger;

        private const int MaxPayloadBytes = 50 * 1024; // 50 KB cap
        private const int CrossSectionTruncateLength = 200;

        public ContextBuilderService(
            GeneratedDocumentRepository generatedDocumentRepository,
            PromptRepository promptRepository,
            ILogger<ContextBuilderService> logger)
        {
            _generatedDocumentRepository = generatedDocumentRepository;
            _promptRepository = promptRepository;
            _logger = logger;
        }

        public async Task<List<ContextField>> BuildContextAsync(
            string sessionId,
            string currentFieldDisplayName,
            string currentSectionName)
        {
            try
            {
                var allFields = (await _generatedDocumentRepository.GetGeneratedFieldsAsync(sessionId)).ToList();

                var contextFields = new List<ContextField>();
                int totalBytes = 0;

                foreach (var field in allFields)
                {
                    // Skip the current field itself
                    if (field.DisplayName == currentFieldDisplayName) continue;

                    // Skip fields with no values
                    if (string.IsNullOrWhiteSpace(field.FieldValue) &&
                        string.IsNullOrWhiteSpace(field.AiEnhancedValue)) continue;

                    bool isSameSection = string.Equals(
                        field.SectionName, currentSectionName,
                        StringComparison.OrdinalIgnoreCase);

                    string fieldValue = field.FieldValue ?? string.Empty;
                    string aiValue = field.AiEnhancedValue ?? string.Empty;

                    // Compress cross-section fields to save payload space
                    if (!isSameSection)
                    {
                        fieldValue = Truncate(fieldValue, CrossSectionTruncateLength);
                        aiValue = Truncate(aiValue, CrossSectionTruncateLength);
                    }

                    var ctx = new ContextField
                    {
                        SectionName = field.SectionName ?? string.Empty,
                        FieldDisplayName = field.DisplayName,
                        FieldValue = fieldValue,
                        AiEnhancedValue = aiValue,
                        IsSameSection = isSameSection
                    };

                    var entryBytes = System.Text.Encoding.UTF8.GetByteCount(
                        JsonSerializer.Serialize(ctx));

                    if (totalBytes + entryBytes > MaxPayloadBytes)
                    {
                        _logger.LogDebug("Context payload cap reached at {Bytes} bytes for session {SessionId}",
                            totalBytes, sessionId);
                        break;
                    }

                    contextFields.Add(ctx);
                    totalBytes += entryBytes;
                }

                return contextFields;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to build context for session {SessionId}", sessionId);
                return new List<ContextField>();
            }
        }

        public async Task<string> BuildStructuredContextJsonAsync(
            string sessionId,
            string currentFieldCode,
            string currentFieldDisplayName,
            string currentSectionName)
        {
            try
            {
                var contextFields = await BuildContextAsync(sessionId, currentFieldDisplayName, currentSectionName);

                // Group by section
                var bySection = contextFields.GroupBy(f => f.SectionName)
                    .ToDictionary(g => g.Key, g => g.ToList());

                // Build structured JSON
                var structured = new
                {
                    completedSections = bySection.Select(s => new
                    {
                        sectionName = s.Key,
                        fieldCount = s.Value.Count,
                        fields = s.Value.Select(f => new
                        {
                            displayName = f.FieldDisplayName,
                            value = f.AiEnhancedValue ?? f.FieldValue,
                            isEnhanced = !string.IsNullOrEmpty(f.AiEnhancedValue)
                        }).ToList()
                    }).ToList(),
                    sameSectionFields = bySection.TryGetValue(currentSectionName, out var sameSec)
                        ? sameSec.Select(f => new
                        {
                            displayName = f.FieldDisplayName,
                            value = f.AiEnhancedValue ?? f.FieldValue
                        }).ToArray()
                        : Array.Empty<dynamic>(),
                    totalFieldsCompleted = contextFields.Count
                };

                return JsonSerializer.Serialize(structured, new JsonSerializerOptions
                {
                    WriteIndented = false,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to build structured context JSON for session {SessionId}", sessionId);
                return "{}";
            }
        }

        private static string Truncate(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= maxLength) return value;
            return value[..maxLength] + "…";
        }
    }
}
