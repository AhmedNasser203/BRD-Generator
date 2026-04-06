using System.Text;
using System.Text.Json;
using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;
using Microsoft.AspNetCore.SignalR;
using DocumentAiGenerator.Hubs;

namespace DocumentAiGenerator.Services;

/// <summary>
/// Orchestrates "Describe & Generate" — two-phase AI generation:
///   Phase 1: Brief → AI generates initial draft (all fields at once, powerful model)
///   Phase 2: Each field re-processed through BackgroundAiProcessor with its specific Prompt
///            (per-field expert prompts, model selected by complexity)
/// </summary>
public class BriefToDocumentService
{
    private readonly N8nService _n8nService;
    private readonly GeneratedDocumentRepository _documentRepository;
    private readonly DynamicTemplateService _templateService;
    private readonly DynamicFieldsRepository _dynamicFieldsRepository;
    private readonly BackgroundAiProcessor _backgroundAiProcessor;
    private readonly IHubContext<ChatHub> _hubContext;
    private readonly ILogger<BriefToDocumentService> _logger;
    private readonly TemplateRepository _templateRepository;

    public BriefToDocumentService(
        N8nService n8nService,
        GeneratedDocumentRepository documentRepository,
        DynamicTemplateService templateService,
        DynamicFieldsRepository dynamicFieldsRepository,
        BackgroundAiProcessor backgroundAiProcessor,
        IHubContext<ChatHub> hubContext,
        ILogger<BriefToDocumentService> logger,
        TemplateRepository templateRepository)
    {
        _n8nService = n8nService;
        _documentRepository = documentRepository;
        _templateService = templateService;
        _dynamicFieldsRepository = dynamicFieldsRepository;
        _backgroundAiProcessor = backgroundAiProcessor;
        _hubContext = hubContext;
        _logger = logger;
        _templateRepository = templateRepository;
    }

    /// <summary>
    /// Generate a complete BRD from a brief description.
    /// </summary>
    public async Task<BriefGenerationResult> GenerateFromBriefAsync(
        string sessionId, string connectionId, string brief, int templateId, List<int> selectedSectionIds, string userId = "")
    {
        var result = new BriefGenerationResult { SessionId = sessionId };

        try
            {
            // 1. Build the template structure payload for AI
            await NotifyProgress(connectionId, "building_template", "جارٍ تحليل هيكل القالب...", 5);
            var templatePayload = await BuildTemplateStructureAsync(templateId, selectedSectionIds);

            // Load template-level AI prompts from DB
            var template = await _templateRepository.GetTemplateAsync(templateId);
            var systemPrompt = template?.SystemPrompt;
            var briefPrompt = template?.BriefPrompt;

            // 2. Send brief + structure to n8n AI
            await NotifyProgress(connectionId, "calling_ai", "جارٍ إرسال الوصف للذكاء الاصطناعي...", 15);
            var aiResponse = await _n8nService.GenerateFromBriefAsync(brief, templatePayload, systemPrompt, briefPrompt);

            if (!aiResponse.Success || string.IsNullOrWhiteSpace(aiResponse.Output))
            {
                result.Success = false;
                result.Error = aiResponse.Error ?? "AI generation returned empty response";
                await NotifyProgress(connectionId, "error", result.Error, 0);
                return result;
            }

            // 3. Parse AI response into field values
            await NotifyProgress(connectionId, "parsing", "جارٍ تحليل استجابة الذكاء الاصطناعي...", 50);
            var fieldValues = ParseAiResponse(aiResponse.Output, templatePayload);

            if (fieldValues.Count == 0)
            {
                result.Success = false;
                result.Error = "Failed to parse AI response into field values";
                await NotifyProgress(connectionId, "error", result.Error, 0);
                return result;
            }

            // 4. Get the document ID for this session
            var document = await _documentRepository.GetDocumentBySessionIdAsync(sessionId);
            if (document == null)
            {
                result.Success = false;
                result.Error = $"No document found for session {sessionId}";
                return result;
            }

            // 5. Populate GeneratedFields for each section
            await NotifyProgress(connectionId, "populating", "جارٍ تعبئة حقول الوثيقة...", 60);
            int totalFields = 0;
            int populatedFields = 0;

            foreach (var sectionEntry in fieldValues)
            {
                var sectionId = sectionEntry.Key;
                var fields = sectionEntry.Value;
                totalFields += fields.Count;

                try
                {
                    var savedIds = await _documentRepository.SaveSectionFieldsAsync(
                        sessionId, sectionId, document.Id, fields);
                    populatedFields += savedIds.Count;

                    var sectionPayload = templatePayload.Sections
                        .FirstOrDefault(s => s.SectionId == sectionId);
                    var sectionName = sectionPayload?.Name ?? $"Section {sectionId}";

                    // 5b. Parse and save DynamicField procedure instances
                    if (sectionPayload != null)
                    {
                        foreach (var fieldPayload in sectionPayload.Fields.Where(
                            f => f.IncludeDynamicFields && f.DynamicFields.Count > 0))
                        {
                            if (savedIds.TryGetValue(fieldPayload.FieldId, out var parentGenFieldId)
                                && fields.TryGetValue(fieldPayload.FieldId, out var rawValue)
                                && !string.IsNullOrWhiteSpace(rawValue))
                            {
                                await ParseAndSaveDynamicProceduresAsync(
                                    document.Id, parentGenFieldId, sectionId,
                                    rawValue, fieldPayload.FieldId);
                            }
                        }
                    }

                    int progress = 60 + (int)(35.0 * populatedFields / Math.Max(totalFields, 1));
                    await NotifyProgress(connectionId, "populating",
                        $"تم تعبئة قسم: {sectionName} ({populatedFields}/{totalFields} حقل)", progress);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error populating fields for section {SectionId}", sectionId);
                }
            }

            // 6. Phase 2: Trigger per-field AI enhancement using existing prompts
            await NotifyProgress(connectionId, "enhancing",
                "جارٍ تحسين المحتوى بالذكاء الاصطناعي (المرحلة الثانية)...", 96);

            await TriggerPerFieldEnhancementAsync(sessionId, document.Id, selectedSectionIds, userId);

            // 7. Done
            result.Success = true;
            result.TotalFields = totalFields;
            result.PopulatedFields = populatedFields;
            await NotifyProgress(connectionId, "complete",
                $"تم إنشاء المسودة وبدأ التحسين بالذكاء الاصطناعي! ({populatedFields} حقل)", 100);

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating document from brief for session {SessionId}", sessionId);
            result.Success = false;
            result.Error = ex.Message;
            await NotifyProgress(connectionId, "error", $"خطأ: {ex.Message}", 0);
            return result;
        }
    }

    /// <summary>
    /// Generate from uploaded document text (same pipeline, richer input).
    /// </summary>
    public async Task<BriefGenerationResult> GenerateFromUploadedTextAsync(
        string sessionId, string connectionId, string extractedText, int templateId, List<int> selectedSectionIds, string userId = "")
    {
        // Wrap extracted text with instruction to extract structured data
        var enrichedBrief = $"المستند التالي هو وثيقة متطلبات أعمال موجودة. استخرج جميع البيانات المنظمة منها وأعد تنظيمها حسب هيكل القالب المطلوب.\n\n--- بداية المستند ---\n{extractedText}\n--- نهاية المستند ---";

        return await GenerateFromBriefAsync(sessionId, connectionId, enrichedBrief, templateId, selectedSectionIds, userId);
    }

    /// <summary>
    /// Phase 2: After brief generates initial field values, re-process each field
    /// through the existing BackgroundAiProcessor pipeline which uses per-field Prompts.
    /// This ensures domain-specific expert prompts are applied on top of the AI draft.
    /// </summary>
    private async Task TriggerPerFieldEnhancementAsync(
        string sessionId, Guid documentId, List<int> selectedSectionIds, string userId)
    {
        try
        {
            // Get the document title for context
            var document = await _documentRepository.GetDocumentBySessionIdAsync(sessionId);
            var projectName = document?.Title ?? sessionId;

            foreach (var sectionId in selectedSectionIds)
            {
                // Load the GeneratedFields for this section (now populated by Phase 1)
                var fields = await _documentRepository.GetSectionFieldsWithMetadataAsync(sessionId, sectionId);
                if (fields == null || fields.Count == 0) continue;

                // Fire-and-forget: BackgroundAiProcessor handles concurrency, retries, and SignalR notifications
                _backgroundAiProcessor.ProcessSectionFieldsAsync(
                    sessionId, sectionId, fields, userId, projectName, null);

                _logger.LogInformation(
                    "Phase 2: Triggered per-field AI enhancement for section {SectionId} ({FieldCount} fields)",
                    sectionId, fields.Count);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error triggering Phase 2 enhancement for session {SessionId}", sessionId);
            // Non-fatal: Phase 1 data is already saved, Phase 2 enhancement is optional improvement
        }
    }

    /// <summary>
    /// Build a structured description of the template for the AI prompt.
    /// </summary>
    private async Task<TemplateStructurePayload> BuildTemplateStructureAsync(int templateId, List<int> selectedSectionIds)
    {
        var payload = new TemplateStructurePayload();

        var sections = await _templateService.GetSectionsByTemplateAsync(templateId);
        var selectedSections = sections
            .Where(s => selectedSectionIds.Contains(s.Id))
            .ToList();

        foreach (var section in selectedSections)
        {
            var sectionPayload = new SectionStructure
            {
                SectionId = section.Id,
                Code = section.Code,
                Name = section.DisplayName
            };

            var fields = await _templateService.GetFieldsAsync(section.Id);
            foreach (var field in fields.OrderBy(f => f.SortOrder))
            {
                var fieldPayload = new FieldStructure
                {
                    FieldId = field.Id,
                    Code = field.FieldCode,
                    Name = field.DisplayName,
                    Type = ((FieldTypes)field.FieldType).ToString(),
                    FieldType = field.FieldType,
                    IsRequired = field.IsRequired,
                    HelpText = field.HelpText,
                    Prompt = field.Prompt,
                    IncludeDynamicFields = field.IncludeDynamicFields
                };

                // Parse columns from FieldOptions
                if (!string.IsNullOrEmpty(field.FieldOptions))
                {
                    try
                    {
                        var opts = JsonSerializer.Deserialize<JsonElement>(field.FieldOptions);
                        if (opts.TryGetProperty("columns", out var cols) && cols.ValueKind == JsonValueKind.Array)
                        {
                            fieldPayload.Columns = cols.EnumerateArray()
                                .Select(c => c.GetString() ?? "")
                                .Where(c => !string.IsNullOrEmpty(c))
                                .ToList();
                        }
                    }
                    catch { /* ignore parse errors */ }
                }

                // Load DynamicFields if applicable
                if (field.IncludeDynamicFields)
                {
                    var dynFields = await _dynamicFieldsRepository.GetDynamicFieldsByParentAsync(field.Id);
                    foreach (var df in dynFields.OrderBy(d => d.SortOrder))
                    {
                        var dfPayload = new DynamicFieldStructure
                        {
                            FieldId = df.Id,
                            Code = df.FieldCode,
                            Name = df.DisplayName,
                            Type = ((FieldTypes)df.FieldType).ToString(),
                            FieldType = df.FieldType
                        };

                        if (!string.IsNullOrEmpty(df.FieldOptions))
                        {
                            try
                            {
                                var opts = JsonSerializer.Deserialize<JsonElement>(df.FieldOptions);
                                if (opts.TryGetProperty("columns", out var cols) && cols.ValueKind == JsonValueKind.Array)
                                {
                                    dfPayload.Columns = cols.EnumerateArray()
                                        .Select(c => c.GetString() ?? "")
                                        .Where(c => !string.IsNullOrEmpty(c))
                                        .ToList();
                                }
                            }
                            catch { /* ignore */ }
                        }

                        fieldPayload.DynamicFields.Add(dfPayload);
                    }
                }

                sectionPayload.Fields.Add(fieldPayload);
            }

            payload.Sections.Add(sectionPayload);
        }

        return payload;
    }

    /// <summary>
    /// Parse AI JSON response into a section → field → value map.
    /// Handles multiple response formats:
    ///   1. Object:  { "sections": { "SECTION_CODE": { "FIELD_CODE": "value" } } }
    ///   2. Array:   { "sections": [{ "code": "SECTION_CODE", "FIELD_CODE": "value", ... }] }
    ///   3. Root object:  { "SECTION_CODE": { "FIELD_CODE": "value" } }
    /// </summary>
    private Dictionary<int, Dictionary<int, string>> ParseAiResponse(
        string aiOutput, TemplateStructurePayload templatePayload)
    {
        var result = new Dictionary<int, Dictionary<int, string>>();

        try
        {
            var json = ExtractJsonFromResponse(aiOutput);
            _logger.LogDebug("Parsing AI response ({Length} chars): {Preview}...",
                json.Length, json.Length > 200 ? json[..200] : json);

            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            JsonElement sectionsElement;
            if (root.TryGetProperty("sections", out sectionsElement))
            {
                // Has "sections" key
            }
            else
            {
                // Root itself is the sections container
                sectionsElement = root;
            }

            if (sectionsElement.ValueKind == JsonValueKind.Array)
            {
                // Array format: [{ "code": "SECTION_CODE", "FIELD_CODE": "value" }]
                // Build a lookup: section code → JsonElement
                var sectionByCode = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in sectionsElement.EnumerateArray())
                {
                    if (item.TryGetProperty("code", out var codeProp))
                    {
                        var code = codeProp.GetString() ?? "";
                        if (!string.IsNullOrEmpty(code))
                            sectionByCode[code] = item;
                    }
                }

                foreach (var sectionPayload in templatePayload.Sections)
                {
                    if (!sectionByCode.TryGetValue(sectionPayload.Code, out var sectionData))
                        continue;

                    var sectionFields = ExtractFieldsFromElement(sectionData, sectionPayload);
                    if (sectionFields.Count > 0)
                        result[sectionPayload.SectionId] = sectionFields;
                }
            }
            else if (sectionsElement.ValueKind == JsonValueKind.Object)
            {
                // Object format: { "SECTION_CODE": { "FIELD_CODE": "value" } }
                foreach (var sectionPayload in templatePayload.Sections)
                {
                    if (!sectionsElement.TryGetProperty(sectionPayload.Code, out var sectionData))
                        continue;

                    var sectionFields = ExtractFieldsFromElement(sectionData, sectionPayload);
                    if (sectionFields.Count > 0)
                        result[sectionPayload.SectionId] = sectionFields;
                }
            }

            _logger.LogInformation("Parsed AI response: {SectionCount} sections with field values", result.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error parsing AI response for brief generation");
        }

        return result;
    }

    /// <summary>
    /// Extract field values from a JSON element that represents a section's data.
    /// Handles both direct field properties and nested "fields" sub-objects/arrays.
    /// </summary>
    private Dictionary<int, string> ExtractFieldsFromElement(JsonElement sectionData, SectionStructure sectionPayload)
    {
        var sectionFields = new Dictionary<int, string>();

        // Try direct properties first: { "FIELD_CODE": "value" }
        foreach (var fieldPayload in sectionPayload.Fields)
        {
            if (sectionData.TryGetProperty(fieldPayload.Code, out var fieldValue))
            {
                var value = ExtractFieldValue(fieldValue, fieldPayload);
                if (!string.IsNullOrWhiteSpace(value))
                    sectionFields[fieldPayload.FieldId] = value;
            }
        }

        // Also try nested "fields" object/array: { "fields": { "FIELD_CODE": "value" } }
        if (sectionData.TryGetProperty("fields", out var fieldsEl))
        {
            if (fieldsEl.ValueKind == JsonValueKind.Object)
            {
                foreach (var fieldPayload in sectionPayload.Fields)
                {
                    if (sectionFields.ContainsKey(fieldPayload.FieldId)) continue;
                    if (fieldsEl.TryGetProperty(fieldPayload.Code, out var fieldValue))
                    {
                        var value = ExtractFieldValue(fieldValue, fieldPayload);
                        if (!string.IsNullOrWhiteSpace(value))
                            sectionFields[fieldPayload.FieldId] = value;
                    }
                }
            }
            else if (fieldsEl.ValueKind == JsonValueKind.Array)
            {
                // Array of { "code": "FIELD_CODE", "value": "..." }
                var fieldByCode = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in fieldsEl.EnumerateArray())
                {
                    if (item.TryGetProperty("code", out var fc))
                    {
                        var code = fc.GetString() ?? "";
                        if (!string.IsNullOrEmpty(code)) fieldByCode[code] = item;
                    }
                }
                foreach (var fieldPayload in sectionPayload.Fields)
                {
                    if (sectionFields.ContainsKey(fieldPayload.FieldId)) continue;
                    if (!fieldByCode.TryGetValue(fieldPayload.Code, out var item)) continue;
                    if (!item.TryGetProperty("value", out var fieldValue)) continue;
                    var value = ExtractFieldValue(fieldValue, fieldPayload);
                    if (!string.IsNullOrWhiteSpace(value))
                        sectionFields[fieldPayload.FieldId] = value;
                }
            }
        }

        return sectionFields;
    }

    /// <summary>
    /// Extract the value from a JSON element, serializing arrays/objects to JSON strings.
    /// </summary>
    private string ExtractFieldValue(JsonElement element, FieldStructure fieldPayload)
    {
        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString() ?? "",
            JsonValueKind.Array => element.GetRawText(),
            JsonValueKind.Object => element.GetRawText(),
            JsonValueKind.Number => element.ToString(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => ""
        };
    }

    /// <summary>
    /// Extract JSON from AI response that may be wrapped in markdown code blocks.
    /// </summary>
    private string ExtractJsonFromResponse(string response)
    {
        var trimmed = response.Trim();

        // Remove markdown code block wrapper
        if (trimmed.StartsWith("```json"))
            trimmed = trimmed[7..];
        else if (trimmed.StartsWith("```"))
            trimmed = trimmed[3..];

        if (trimmed.EndsWith("```"))
            trimmed = trimmed[..^3];

        trimmed = trimmed.Trim();

        // Find first { or [
        var startIdx = trimmed.IndexOfAny(['{', '[']);
        if (startIdx > 0)
            trimmed = trimmed[startIdx..];

        return trimmed;
    }

    /// <summary>
    /// Parse the Phase 1 AI value for a DynamicField parent (expected: JSON array of procedure objects)
    /// and persist each procedure's sub-fields as GeneratedField rows.
    /// parentFieldId is the Fields.Id of the parent field that IncludeDynamicFields.
    /// </summary>
    private async Task ParseAndSaveDynamicProceduresAsync(
        Guid documentId,
        int parentGeneratedFieldId,
        int sectionId,
        string rawValue,
        int parentFieldId)
    {
        try
        {
            // Parse the raw value as a JSON array of procedure objects
            string cleaned = rawValue.Trim();
            var fenceMatch = System.Text.RegularExpressions.Regex.Match(cleaned, @"```(?:json)?\s*([\s\S]*?)```");
            if (fenceMatch.Success) cleaned = fenceMatch.Groups[1].Value.Trim();

            int arrStart = cleaned.IndexOf('[');
            if (arrStart > 0) cleaned = cleaned[arrStart..];
            if (!cleaned.StartsWith('[')) return;

            using var doc = JsonDocument.Parse(cleaned);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return;

            var procedures = new List<Dictionary<string, string>>();
            foreach (var procedureEl in doc.RootElement.EnumerateArray())
            {
                if (procedureEl.ValueKind != JsonValueKind.Object) continue;
                var procedure = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var prop in procedureEl.EnumerateObject())
                {
                    string val = prop.Value.ValueKind == JsonValueKind.String
                        ? prop.Value.GetString() ?? ""
                        : prop.Value.GetRawText();
                    procedure[prop.Name] = val;
                }
                if (procedure.Count > 0) procedures.Add(procedure);
            }

            if (procedures.Count == 0) return;

            // Load DynamicField rows from DB using the parent Fields.Id
            var subFieldDtos = await _dynamicFieldsRepository.GetDynamicFieldsByParentAsync(parentFieldId);
            if (subFieldDtos.Count == 0) return;

            var genSectionId = await _documentRepository.GetGeneratedSectionIdAsync(documentId, sectionId);
            if (genSectionId == null) return;

            var saved = await _documentRepository.SaveDynamicProcedureInstancesAsync(
                documentId, parentGeneratedFieldId, sectionId, genSectionId.Value,
                subFieldDtos, procedures);

            if (saved > 0)
                _logger.LogInformation(
                    "Saved {Count} dynamic procedure sub-field values for parent GeneratedField {ParentId}",
                    saved, parentGeneratedFieldId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Non-fatal: failed to parse/save dynamic procedures for GeneratedField {ParentId}",
                parentGeneratedFieldId);
        }
    }

    private async Task NotifyProgress(string connectionId, string status, string message, int progress)
    {
        try
        {
            await _hubContext.Clients.Client(connectionId)
                .SendAsync("BriefGenerationProgress", new { status, message, progress });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send brief generation progress to {ConnectionId}", connectionId);
        }
    }
}

// ── Payload Models ──────────────────────────────────────────────────

public class TemplateStructurePayload
{
    public List<SectionStructure> Sections { get; set; } = new();
}

public class SectionStructure
{
    public int SectionId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public List<FieldStructure> Fields { get; set; } = new();
}

public class FieldStructure
{
    public int FieldId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Type { get; set; } = "";
    public int FieldType { get; set; }
    public bool IsRequired { get; set; }
    public string? HelpText { get; set; }
    public string? Prompt { get; set; }
    public bool IncludeDynamicFields { get; set; }
    public List<string> Columns { get; set; } = new();
    public List<DynamicFieldStructure> DynamicFields { get; set; } = new();
}

public class DynamicFieldStructure
{
    public int FieldId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Type { get; set; } = "";
    public int FieldType { get; set; }
    public string? Prompt { get; set; }
    public List<string> Columns { get; set; } = new();
}

public class BriefGenerationResult
{
    public string SessionId { get; set; } = "";
    public bool Success { get; set; }
    public string? Error { get; set; }
    public int TotalFields { get; set; }
    public int PopulatedFields { get; set; }
}
