using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;
using System.Text.Json;

namespace DocumentAiGenerator.Services
{
    public interface IVersioningService
    {
        Task<int> CreateVersionSnapshotAsync(string sessionId, string userId);
        Task<IEnumerable<DocumentVersionDto>> GetVersionHistoryAsync(string sessionId);
        Task<VersionDiffDto> CompareVersionsAsync(string sessionId, int fromVersion, int toVersion);
        Task<bool> RestoreFieldVersionAsync(string sessionId, string fieldCode, int versionNumber);
    }

    public class VersioningService : IVersioningService
    {
        private readonly VersionRepository _versionRepository;
        private readonly GeneratedDocumentRepository _documentRepository;
        private readonly ILogger<VersioningService> _logger;

        public VersioningService(
            VersionRepository versionRepository,
            GeneratedDocumentRepository documentRepository,
            ILogger<VersioningService> logger)
        {
            _versionRepository = versionRepository;
            _documentRepository = documentRepository;
            _logger = logger;
        }

        /// <summary>
        /// Snapshot all current field values, increment session version (T045).
        /// Returns the new version number.
        /// </summary>
        public async Task<int> CreateVersionSnapshotAsync(string sessionId, string userId)
        {
            try
            {
                var fields = (await _documentRepository.GetGeneratedFieldsAsync(sessionId)).ToList();

                // Build snapshot as JSON array of {fieldId, fieldCode, value, aiValue}
                var snapshot = fields.Select(f => new
                {
                    fieldId = f.FieldId,
                    fieldCode = f.FieldId.ToString(),
                    displayName = f.DisplayName,
                    sectionName = f.SectionName,
                    value = f.FieldValue,
                    aiValue = f.AiEnhancedValue
                });
                var snapshotJson = JsonSerializer.Serialize(snapshot);

                // Get current max version for this session
                if (!int.TryParse(sessionId, out var sessionIdInt))
                    throw new ArgumentException($"Invalid sessionId format: {sessionId}", nameof(sessionId));

                var existing = await _versionRepository.GetVersionsBySessionAsync(sessionIdInt);
                var nextVersion = (existing.Any() ? existing.Max(v => v.VersionNumber) : 0) + 1;

                await _versionRepository.CreateVersionAsync(new DocumentVersionDto
                {
                    SessionId = sessionId,
                    VersionNumber = nextVersion,
                    GeneratedDocumentId = Guid.Empty, // updated after doc generation
                    FieldSnapshot = snapshotJson,
                    CreatedByUserId = userId
                });

                _logger.LogInformation("Created version {Version} for session {SessionId}", nextVersion, sessionId);
                return nextVersion;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to create version snapshot for session {SessionId}", sessionId);
                throw;
            }
        }

        public async Task<IEnumerable<DocumentVersionDto>> GetVersionHistoryAsync(string sessionId)
        {
            if (!int.TryParse(sessionId, out var sid))
                return Enumerable.Empty<DocumentVersionDto>();

            return await _versionRepository.GetVersionsBySessionAsync(sid);
        }

        /// <summary>
        /// Compare two version snapshots and return field-level diff (T045).
        /// </summary>
        public async Task<VersionDiffDto> CompareVersionsAsync(string sessionId, int fromVersion, int toVersion)
        {
            if (!int.TryParse(sessionId, out var sid))
                return new VersionDiffDto { FromVersion = fromVersion, ToVersion = toVersion };

            var fromSnapshot = await _versionRepository.GetFieldSnapshotAsync(sid, fromVersion);
            var toSnapshot = await _versionRepository.GetFieldSnapshotAsync(sid, toVersion);

            if (fromSnapshot == null || toSnapshot == null)
                return new VersionDiffDto { FromVersion = fromVersion, ToVersion = toVersion };

            var fromFields = JsonSerializer.Deserialize<List<SnapshotField>>(fromSnapshot) ?? new();
            var toFields = JsonSerializer.Deserialize<List<SnapshotField>>(toSnapshot) ?? new();

            var changes = new List<FieldChangeDto>();

            var fromMap = fromFields.ToDictionary(f => f.fieldCode, f => f);
            var toMap = toFields.ToDictionary(f => f.fieldCode, f => f);

            foreach (var (code, toField) in toMap)
            {
                if (!fromMap.TryGetValue(code, out var fromField))
                {
                    changes.Add(new FieldChangeDto
                    {
                        FieldCode = code,
                        FieldDisplayName = toField.displayName ?? code,
                        SectionName = toField.sectionName ?? "",
                        OldValue = "",
                        NewValue = toField.aiValue ?? toField.value ?? "",
                        ChangeType = "added"
                    });
                }
                else
                {
                    var oldVal = fromField.aiValue ?? fromField.value ?? "";
                    var newVal = toField.aiValue ?? toField.value ?? "";
                    if (oldVal != newVal)
                    {
                        changes.Add(new FieldChangeDto
                        {
                            FieldCode = code,
                            FieldDisplayName = toField.displayName ?? code,
                            SectionName = toField.sectionName ?? "",
                            OldValue = oldVal,
                            NewValue = newVal,
                            ChangeType = "modified"
                        });
                    }
                }
            }

            foreach (var code in fromMap.Keys.Except(toMap.Keys))
            {
                changes.Add(new FieldChangeDto
                {
                    FieldCode = code,
                    FieldDisplayName = fromMap[code].displayName ?? code,
                    SectionName = fromMap[code].sectionName ?? "",
                    OldValue = fromMap[code].aiValue ?? fromMap[code].value ?? "",
                    NewValue = "",
                    ChangeType = "removed"
                });
            }

            return new VersionDiffDto
            {
                FromVersion = fromVersion,
                ToVersion = toVersion,
                Changes = changes
            };
        }

        public Task<bool> RestoreFieldVersionAsync(string sessionId, string fieldCode, int versionNumber)
        {
            // Restoration requires updating the GeneratedField record with the snapshot value.
            // This is a future enhancement — returns false for now until field-level restore is wired.
            _logger.LogWarning("RestoreFieldVersionAsync not yet fully implemented for session {SessionId}", sessionId);
            return Task.FromResult(false);
        }

        private class SnapshotField
        {
            public int fieldId { get; set; }
            public string? fieldCode { get; set; }
            public string? displayName { get; set; }
            public string? sectionName { get; set; }
            public string? value { get; set; }
            public string? aiValue { get; set; }
        }
    }
}
