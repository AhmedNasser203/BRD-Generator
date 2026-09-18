using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;
using System.Text;
using System.Text.Json;

namespace DocumentAiGenerator.Services
{
    public class GeneratedDocumentService
    {
        private readonly GeneratedDocumentRepository _repository;
        private readonly DynamicDocumentGenerator _dynamicDocumentGenerator;
        private readonly ILogger<GeneratedDocumentService> _logger;

        public GeneratedDocumentService(GeneratedDocumentRepository repository, DynamicDocumentGenerator dynamicDocumentGenerator, ILogger<GeneratedDocumentService> logger)
        {
            _repository = repository;
            _dynamicDocumentGenerator = dynamicDocumentGenerator;
            _logger = logger;
        }


        public async Task<Guid> SaveDocumentInitialDataAsync(string sessionId, string userId, StartSessionRequest request) {

            return await _repository.SaveDocumentInitialDataAsync(sessionId, userId, request);
        }
        public async Task<int> SaveFieldIntialDataAsync(int fieldId, string fieldValue, int sectionId) { 

            return await _repository.SaveFieldIntialDataAsync(fieldId, fieldValue, sectionId);

        }
        public async Task<GeneratedDocument> GetDocumentBySessionIdAsync(string sessionId)
        { 
            return await _repository.GetDocumentBySessionIdAsync(sessionId);

        }
        /// <summary>
        /// Processes all fields for a session, enhances them with AI, and updates the document content
        /// </summary>
        /// <param name="sessionId">The session ID to process</param>
        /// <param name="session">Session data for ProcessFieldValueAsync</param>
        /// <returns>True if processing was successful</returns>
        public async Task<bool> ProcessAndEnhanceDocumentFieldsAsync(string sessionId)
        {
            if (string.IsNullOrWhiteSpace(sessionId))
                throw new ArgumentException("Session ID cannot be null or empty", nameof(sessionId));

            try
            {
                _logger.LogInformation("Starting field processing for session: {SessionId}", sessionId);

                // Step 1: Get all fields for the session
                var fields = await _repository.GetGeneratedFieldsAsync(sessionId);
                if (!fields.Any())
                {
                    _logger.LogWarning("No fields found for session: {SessionId}", sessionId);
                    return false;
                }

                _logger.LogInformation("Found {FieldCount} fields to process for session: {SessionId}", fields.Count(), sessionId);

                // Step 2: Process each field and update with AI enhanced value
                var enhancedFields = new List<GeneratedDocumentFieldDto>();
                var successfulUpdates = 0;

                foreach (var field in fields)
                {
                    try
                    {
                        _logger.LogDebug("Processing field {FieldId} - {DisplayName}", field.GeneratedFieldId, field.DisplayName);

                        // GeneratedDocuments_GetGeneratedFields does not return SessionId; without it the context
                        // builder threw for every field and the AI rewrote each value with no document context.
                        if (string.IsNullOrWhiteSpace(field.SessionId)) field.SessionId = sessionId;

                        // Call ProcessFieldValueAsync to get AI enhanced value
                        var processingResult = await _dynamicDocumentGenerator.ProcessFieldWithN8nAsync(field);
                        var aiEnhancedValue = processingResult.EnhancedValue;

                        if (!string.IsNullOrWhiteSpace(aiEnhancedValue))
                        {
                            // Update the field with AI enhanced value
                            var updateSuccess = await _repository.UpdateGeneratedFieldAiEnhancedValueAsync(
                                field.GeneratedFieldId,
                                aiEnhancedValue
                            );

                            if (updateSuccess)
                            {
                                // Update the field object for content generation
                                field.AiEnhancedValue = aiEnhancedValue;
                                enhancedFields.Add(field);
                                successfulUpdates++;
                                _logger.LogDebug("Successfully updated field {FieldId} with AI enhanced value", field.GeneratedFieldId);
                            }
                            else
                            {
                                _logger.LogWarning("Failed to update field {FieldId} in database", field.GeneratedFieldId);
                            }
                        }
                        else
                        {
                            _logger.LogWarning("ProcessFieldValueAsync returned empty value for field {FieldId}", field.GeneratedFieldId);
                            // Still add to enhanced fields with original value
                            enhancedFields.Add(field);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error processing field {FieldId} - {DisplayName}", field.GeneratedFieldId, field.DisplayName);
                        // Continue with other fields even if one fails
                        enhancedFields.Add(field);
                    }
                }

                _logger.LogInformation("Successfully processed {SuccessCount} out of {TotalCount} fields", successfulUpdates, fields.Count());

                // Step 3: Generate document content from all enhanced fields
                var documentContent = GenerateDocumentContent(enhancedFields);

                // Step 4: Update the document content
                if (!string.IsNullOrWhiteSpace(documentContent))
                {
                    // Get the document ID from the first field (assuming all fields belong to the same document)
                    var documentId = enhancedFields.First().GeneratedDocumentsId;

                    var contentUpdateSuccess = await _repository.UpdateGeneratedDocumentContentAndVersionAsync(
                        documentId,
                        documentContent
                    );

                    if (contentUpdateSuccess)
                    {
                        _logger.LogInformation("Successfully updated document content for document {DocumentId}", documentId);
                        return true;
                    }
                    else
                    {
                        _logger.LogError("Failed to update document content for document {DocumentId}", documentId);
                        return false;
                    }
                }
                else
                {
                    _logger.LogWarning("Generated document content was empty for session {SessionId}", sessionId);
                    return false;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing document fields for session: {SessionId}", sessionId);
                throw;
            }
        }

        /// <summary>
        /// Rebuilds the stored document content from the field values as they are (drafted, enhanced or edited by the
        /// analyst). Unlike <see cref="ProcessAndEnhanceDocumentFieldsAsync"/> it calls no AI and changes no field.
        /// </summary>
        public async Task<bool> BuildDocumentContentAsync(string sessionId)
        {
            if (string.IsNullOrWhiteSpace(sessionId))
                throw new ArgumentException("Session ID cannot be null or empty", nameof(sessionId));

            var fields = (await _repository.GetGeneratedFieldsAsync(sessionId))
                .Where(f => !string.IsNullOrWhiteSpace(f.AiEnhancedValue) || !string.IsNullOrWhiteSpace(f.FieldValue))
                .ToList();
            if (fields.Count == 0)
            {
                _logger.LogWarning("No filled fields to build document content for session: {SessionId}", sessionId);
                return false;
            }

            var content = GenerateDocumentContent(fields);
            return !string.IsNullOrWhiteSpace(content)
                   && await _repository.UpdateGeneratedDocumentContentAndVersionAsync(fields[0].GeneratedDocumentsId, content);
        }

        /// <summary>
        /// Generates the final document content from all enhanced fields
        /// </summary>
        /// <param name="enhancedFields">List of fields with AI enhanced values</param>
        /// <returns>Generated document content</returns>
        private string GenerateDocumentContent(List<GeneratedDocumentFieldDto> enhancedFields)
        {
            if (!enhancedFields.Any())
                return string.Empty;

            var contentBuilder = new StringBuilder();

            // Group fields by document if there are multiple documents
            var documentGroups = enhancedFields.GroupBy(f => f.GeneratedDocumentsId);

            foreach (var documentGroup in documentGroups)
            {
                _logger.LogDebug("Generating content for document {DocumentId} with {FieldCount} fields",
                    documentGroup.Key, documentGroup.Count());

                // Option 1: Simple concatenation with field names
                foreach (var field in documentGroup.OrderBy(f => f.GeneratedFieldId))
                {
                    var valueToUse = !string.IsNullOrWhiteSpace(field.AiEnhancedValue)
                        ? field.AiEnhancedValue
                        : field.FieldValue;

                    contentBuilder.AppendLine($"**{field.DisplayName}:**");
                    contentBuilder.AppendLine(valueToUse);
                    contentBuilder.AppendLine();
                }

                // Option 2: Alternative - JSON format
                // var jsonContent = JsonSerializer.Serialize(documentGroup.ToDictionary(
                //     f => f.DisplayName,
                //     f => !string.IsNullOrWhiteSpace(f.AiEnhancedValue) ? f.AiEnhancedValue : f.FieldValue
                // ), new JsonSerializerOptions { WriteIndented = true });
                // contentBuilder.AppendLine(jsonContent);

                // Option 3: Alternative - Template-based approach
                // if (!string.IsNullOrWhiteSpace(field.ContentTemplate))
                // {
                //     var templatedContent = field.ContentTemplate.Replace("{value}", valueToUse);
                //     contentBuilder.AppendLine(templatedContent);
                // }
            }

            return contentBuilder.ToString().Trim();
        }

        /// <summary>
        /// Alternative method to generate structured document content
        /// </summary>
        /// <param name="enhancedFields">List of fields with AI enhanced values</param>
        /// <returns>Generated document content in structured format</returns>
        private string GenerateStructuredDocumentContent(List<GeneratedDocumentFieldDto> enhancedFields)
        {
            if (!enhancedFields.Any())
                return string.Empty;

            var contentBuilder = new StringBuilder();

            // Add document header
            contentBuilder.AppendLine("=".PadRight(50, '='));
            contentBuilder.AppendLine("GENERATED DOCUMENT");
            contentBuilder.AppendLine("=".PadRight(50, '='));
            contentBuilder.AppendLine();

            // Group and sort fields
            var orderedFields = enhancedFields.OrderBy(f => f.DisplayName);

            foreach (var field in orderedFields)
            {
                var valueToUse = !string.IsNullOrWhiteSpace(field.AiEnhancedValue)
                    ? field.AiEnhancedValue
                    : field.FieldValue;

                contentBuilder.AppendLine($"## {field.DisplayName}");
                contentBuilder.AppendLine();
                contentBuilder.AppendLine(valueToUse);
                contentBuilder.AppendLine();
                contentBuilder.AppendLine("-".PadRight(30, '-'));
                contentBuilder.AppendLine();
            }

            return contentBuilder.ToString();
        }

        

        /// <summary>
        /// Alternative batch processing method for better performance
        /// </summary>
        public async Task<bool> ProcessAndEnhanceDocumentFieldsBatchAsync(string sessionId)
        {
            if (string.IsNullOrWhiteSpace(sessionId))
                throw new ArgumentException("Session ID cannot be null or empty", nameof(sessionId));

            try
            {
                _logger.LogInformation("Starting batch field processing for session: {SessionId}", sessionId);

                // Get all fields
                var fields = await _repository.GetGeneratedFieldsAsync(sessionId);
                if (!fields.Any())
                {
                    _logger.LogWarning("No fields found for session: {SessionId}", sessionId);
                    return false;
                }

                // Process all fields concurrently (be careful with rate limits)
                var tasks = fields.Select(async field =>
                {
                    try
                    {
                        var result = await _dynamicDocumentGenerator.ProcessFieldWithN8nAsync(field);
                        return new { Field = field, EnhancedValue = result.EnhancedValue };
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error processing field {FieldId}", field.GeneratedFieldId);
                        return new { Field = field, EnhancedValue = field.FieldValue };
                    }
                });

                var results = await Task.WhenAll(tasks);

                // Update all fields
                var updateTasks = results.Where(r => !string.IsNullOrWhiteSpace(r.EnhancedValue))
                    .Select(r => _repository.UpdateGeneratedFieldAiEnhancedValueAsync(r.Field.GeneratedFieldId, r.EnhancedValue));

                await Task.WhenAll(updateTasks);

                // Generate and update document content
                var enhancedFields = results.Select(r =>
                {
                    r.Field.AiEnhancedValue = r.EnhancedValue;
                    return r.Field;
                }).ToList();

                var documentContent = GenerateDocumentContent(enhancedFields);
                var documentId = enhancedFields.First().GeneratedDocumentsId;

                return await _repository.UpdateGeneratedDocumentContentAndVersionAsync(documentId, documentContent);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in batch processing for session: {SessionId}", sessionId);
                throw;
            }
        }

        // ── Wizard: Live Preview Assembly (T018) ─────────────────────────────

        /// <summary>
        /// Assemble a preview document from all saved GeneratedFields for a session.
        /// Uses AiEnhancedValue when available (status=2), raw FieldValue otherwise.
        /// Fields with AiProcessingStatus=1 get a <!-- processing:fieldId --> placeholder.
        /// </summary>
        public async Task<PreviewDocumentDto> GetPreviewDocumentAsync(string sessionId)
        {
            var allFields = (await _repository.GetAllFieldsForPreviewAsync(sessionId)).ToList();

            var sb = new System.Text.StringBuilder();
            string? lastSection = null;
            int totalFields = 0;
            int processedFields = 0;
            var pendingFieldIds = new List<int>();

            foreach (var row in allFields)
            {
                totalFields++;
                string sectionName = (string?)row.SectionName ?? string.Empty;
                string displayName = (string?)row.DisplayName ?? string.Empty;
                int aiStatus = (int)(row.AiProcessingStatus ?? 0);
                string rawValue = (string?)row.FieldValue ?? string.Empty;
                string? aiValue = (string?)row.AiEnhancedValue;
                if (!string.IsNullOrEmpty(aiValue))
                    aiValue = Repositories.GeneratedDocumentRepository.SanitizeEnhancedValue(aiValue);
                int fieldId = (int)row.FieldId;
                int generatedFieldId = (int)row.GeneratedFieldId;

                if (sectionName != lastSection)
                {
                    sb.AppendLine().AppendLine($"## {sectionName}").AppendLine();
                    lastSection = sectionName;
                }

                sb.Append($"**{displayName}:** ");

                if (aiStatus == 2 && !string.IsNullOrWhiteSpace(aiValue))
                {
                    sb.AppendLine(aiValue);
                    processedFields++;
                }
                else if (aiStatus == 1)
                {
                    sb.AppendLine($"<!-- processing:{generatedFieldId} -->");
                    pendingFieldIds.Add(generatedFieldId);
                }
                else
                {
                    var formatted = FormatStructuredValue(rawValue);
                    sb.AppendLine(string.IsNullOrWhiteSpace(formatted) ? "—" : formatted);
                    if (!string.IsNullOrWhiteSpace(rawValue)) processedFields++;
                }
            }

            return new PreviewDocumentDto
            {
                SessionId = sessionId,
                Content = sb.ToString(),
                TotalFields = totalFields,
                ProcessedFields = processedFields,
                PendingFieldIds = pendingFieldIds
            };
        }

        /// <summary>
        /// Convert JSON-structured field values (lists, tables, dynamic card instances) into readable markdown.
        /// Falls back to returning the raw value if it's not valid JSON.
        /// </summary>
        private static string FormatStructuredValue(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return value;
            var trimmed = value.Trim();
            if (!trimmed.StartsWith('[')) return value;

            try
            {
                using var doc = JsonDocument.Parse(trimmed);
                var arr = doc.RootElement;
                if (arr.ValueKind != JsonValueKind.Array || arr.GetArrayLength() == 0) return value;

                var first = arr[0];

                // Simple string array → bullet list
                if (first.ValueKind == JsonValueKind.String)
                {
                    return FormatStringArray(arr);
                }

                // Array of objects
                if (first.ValueKind == JsonValueKind.Object)
                {
                    // Detect procedure instances (has nested JSON string values)
                    if (HasNestedJsonStringValues(first))
                    {
                        return FormatProcedureInstances(arr);
                    }

                    // Flat table
                    return FormatObjectTable(arr);
                }
            }
            catch (JsonException)
            {
                // Not valid JSON — return as-is
            }

            return value;
        }

        private static bool HasNestedJsonStringValues(JsonElement obj)
        {
            foreach (var prop in obj.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.String) continue;
                var val = prop.Value.GetString()?.Trim() ?? "";
                if (!val.StartsWith('[') && !val.StartsWith('{')) continue;
                try { JsonDocument.Parse(val); return true; }
                catch { /* not JSON */ }
            }
            return false;
        }

        private static string FormatStringArray(JsonElement arr)
        {
            var sb = new StringBuilder();
            sb.AppendLine();
            foreach (var item in arr.EnumerateArray())
            {
                var text = item.GetString()?.Trim();
                if (!string.IsNullOrWhiteSpace(text))
                    sb.AppendLine($"- {text}");
            }
            return sb.ToString();
        }

        private static string FormatObjectTable(JsonElement arr)
        {
            var first = arr[0];
            var columns = new List<string>();
            foreach (var prop in first.EnumerateObject())
                columns.Add(prop.Name);
            if (columns.Count == 0) return arr.ToString();

            var sb = new StringBuilder();
            sb.AppendLine();
            sb.AppendLine("| " + string.Join(" | ", columns) + " |");
            sb.AppendLine("| " + string.Join(" | ", columns.Select(_ => "---")) + " |");
            foreach (var row in arr.EnumerateArray())
            {
                var cells = columns.Select(col =>
                {
                    if (!row.TryGetProperty(col, out var cell)) return "";
                    if (cell.ValueKind == JsonValueKind.String) return cell.GetString() ?? "";
                    return cell.ToString();
                });
                sb.AppendLine("| " + string.Join(" | ", cells) + " |");
            }
            return sb.ToString();
        }

        private static string FormatProcedureInstances(JsonElement arr)
        {
            var sb = new StringBuilder();
            int index = 0;
            foreach (var instance in arr.EnumerateArray())
            {
                index++;
                if (instance.ValueKind != JsonValueKind.Object) continue;

                // Find title (first short scalar string)
                string title = $"إجراء {index}";
                foreach (var prop in instance.EnumerateObject())
                {
                    if (prop.Value.ValueKind != JsonValueKind.String) continue;
                    var val = prop.Value.GetString()?.Trim() ?? "";
                    if (!string.IsNullOrEmpty(val) && !val.StartsWith('[') && !val.StartsWith('{'))
                    {
                        title = val;
                        break;
                    }
                }

                sb.AppendLine();
                sb.AppendLine($"### إجراء العمل: {title}");
                sb.AppendLine();

                foreach (var prop in instance.EnumerateObject())
                {
                    var propName = prop.Name;
                    var propVal = prop.Value.ValueKind == JsonValueKind.String
                        ? prop.Value.GetString() ?? ""
                        : prop.Value.ToString();

                    if (string.IsNullOrWhiteSpace(propVal)) continue;

                    sb.AppendLine($"#### {propName}");
                    sb.AppendLine();

                    var trimmedVal = propVal.Trim();
                    if (trimmedVal.StartsWith('['))
                    {
                        try
                        {
                            using var subDoc = JsonDocument.Parse(trimmedVal);
                            var subArr = subDoc.RootElement;
                            if (subArr.ValueKind == JsonValueKind.Array && subArr.GetArrayLength() > 0)
                            {
                                var subFirst = subArr[0];
                                if (subFirst.ValueKind == JsonValueKind.String)
                                    sb.Append(FormatStringArray(subArr));
                                else if (subFirst.ValueKind == JsonValueKind.Object)
                                    sb.Append(FormatObjectTable(subArr));
                                else
                                    sb.AppendLine(propVal);
                                continue;
                            }
                        }
                        catch { /* not JSON */ }
                    }

                    sb.AppendLine(propVal);
                }
            }
            return sb.ToString();
        }
    }
}