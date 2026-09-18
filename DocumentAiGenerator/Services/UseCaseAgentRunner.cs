using System.Text.Json;
using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;

namespace DocumentAiGenerator.Services;

/// <summary>Maps between the UC agent JSON and the use-case editor DTOs.</summary>
public static class UcAgentMapping
{
    private static readonly JsonSerializerOptions _jsonCI = new() { PropertyNameCaseInsensitive = true };

    /// <summary>
    /// The agents read screen fields as {code, title, type, isMandatory, mandatoryType, notes, linkedMessages}
    /// and rules as {code, category, text}. Passing the editor DTOs unmapped sent them fieldCode/fieldTitle,
    /// which they ignore — the later agents then described fields they could not read.
    /// </summary>
    public static List<object>? ToAgentFields(IReadOnlyCollection<UcScreenFieldDto>? fields) =>
        fields is null || fields.Count == 0
            ? null
            : fields.Select(f => (object)new
            {
                code = f.FieldCode,
                title = f.FieldTitle,
                type = f.FieldType,
                isMandatory = f.IsMandatory,
                mandatoryType = f.MandatoryType,
                notes = f.Notes,
                linkedMessages = f.LinkedMessageCodes
            }).ToList();

    public static List<object>? ToAgentFields(IReadOnlyCollection<UcScreenFieldInputDto>? fields) =>
        fields is null || fields.Count == 0
            ? null
            : fields.Select(f => (object)new
            {
                code = f.FieldCode,
                title = f.FieldTitle,
                type = f.FieldType,
                isMandatory = f.IsMandatory,
                mandatoryType = f.MandatoryType,
                notes = f.Notes,
                linkedMessages = f.LinkedMessageCodes
            }).ToList();

    public static List<object>? ToAgentRules(IReadOnlyCollection<UcBusinessRuleDto>? rules) =>
        rules is null || rules.Count == 0
            ? null
            : rules.Select(r => (object)new { code = r.RuleCode, category = r.Category, text = r.RuleText }).ToList();

    public static List<object>? ToAgentRules(IReadOnlyCollection<UcBusinessRuleInputDto>? rules) =>
        rules is null || rules.Count == 0
            ? null
            : rules.Select(r => (object)new { code = r.RuleCode, category = r.Category, text = r.RuleText }).ToList();

    /// <summary>
    /// Map an agent answer onto the editor DTOs. Deserializing the agent JSON straight into the editor
    /// DTOs silently dropped every value whose name differs (text, title, type, linked codes), leaving
    /// rows that held nothing but a generated code.
    /// </summary>
    public static List<UcBusinessRuleInputDto>? ParseAgentRules(object? data) =>
        TryParseList<UcBusinessRuleAgentDto>(data, "businessRules")?
            .Select(r => new UcBusinessRuleInputDto
            {
                RuleCode = r.Code,
                Category = r.Category,
                RuleText = r.Text ?? string.Empty
            })
            .ToList();

    public static List<UcScreenFieldInputDto>? ParseAgentFields(object? data) =>
        TryParseList<UcScreenFieldAgentDto>(data, "screenFields")?
            .Select(f => new UcScreenFieldInputDto
            {
                FieldCode = f.Code,
                FieldTitle = f.Title ?? string.Empty,
                FieldType = string.IsNullOrWhiteSpace(f.Type) ? "Text" : f.Type,
                IsMandatory = f.IsMandatory,
                MandatoryType = string.IsNullOrWhiteSpace(f.MandatoryType)
                    ? (f.IsMandatory ? "Default" : "N/A")
                    : f.MandatoryType,
                Notes = f.Notes,
                LinkedMessageCodes = f.LinkedMessages
            })
            .ToList();

    public static List<UcSystemMessageInputDto>? ParseAgentMessages(object? data) =>
        TryParseList<UcSystemMessageAgentDto>(data, "systemMessages")?
            .Select(m => new UcSystemMessageInputDto
            {
                MessageCode = m.Code,
                TextAr = m.Text ?? string.Empty,
                MessageType = string.IsNullOrWhiteSpace(m.Type) ? "Info" : m.Type,
                Channel = string.IsNullOrWhiteSpace(m.Channel) ? "Screen" : m.Channel,
                LinkedFieldCodes = m.LinkedFields
            })
            .ToList();

    public static T? TryParseAs<T>(object? data) where T : class
    {
        if (data == null) return null;
        try { return JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(data), _jsonCI); }
        catch { return null; }
    }

    public static List<T>? TryParseList<T>(object? data, string? wrapperKey = null)
    {
        if (data == null) return null;
        try
        {
            var json = JsonSerializer.Serialize(data);
            if (json.TrimStart().StartsWith('['))
                return JsonSerializer.Deserialize<List<T>>(json, _jsonCI);
            if (wrapperKey != null)
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty(wrapperKey, out var arr))
                    return JsonSerializer.Deserialize<List<T>>(arr.GetRawText(), _jsonCI);
            }
        }
        catch { }
        return null;
    }
}

/// <summary>Runs the four use-case agents (main data, business rules, screen fields, system messages) for one use case.</summary>
public class UseCaseAgentRunner
{
    private readonly UseCaseRepository _ucRepo;
    private readonly N8nService _n8nService;

    public UseCaseAgentRunner(UseCaseRepository ucRepo, N8nService n8nService)
    {
        _ucRepo = ucRepo;
        _n8nService = n8nService;
    }

    // Same orchestration as AiAllAgents but reusable inside FinalizeReview.
    // We re-fetch the UC between agents because each agent persists into the same row.
    public async Task RunAllAsync(string sessionId, int ucId, string systemName)
    {
        static string? Nz(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

        var uc = await _ucRepo.GetUseCaseByIdAsync(ucId);
        if (uc == null) return;

        var mainDataResp = await _n8nService.CallUcMainDataAgentAsync(new UcMainDataAgentRequest
        {
            SystemName = systemName,
            UcTitle = uc.Title,
            UcDescription = Nz(uc.Description),
            UcRole = Nz(uc.Role),
            UcType = Nz(uc.UcType),
            UcInputs = Nz(uc.Inputs),
            UcOutputs = Nz(uc.Outputs),
            UcIntegrationPoints = Nz(uc.IntegrationPoints),
            UcReporting = Nz(uc.ReportingRequirements),
            UcNotes = Nz(uc.Notes)
        });
        if (mainDataResp.Success)
        {
            await _ucRepo.SaveAiEnhancedDataAsync(ucId, JsonSerializer.Serialize(mainDataResp.Data));
            var upd = UcAgentMapping.TryParseAs<UpdateUseCaseMainDataRequest>(mainDataResp.Data);
            if (upd != null) await _ucRepo.UpdateUseCaseMainDataAsync(ucId, upd);
        }

        uc = await _ucRepo.GetUseCaseByIdAsync(ucId) ?? uc;

        var brResp = await _n8nService.CallUcBusinessRulesAgentAsync(new UcBusinessRulesAgentRequest
        {
            SystemName = systemName,
            UcTitle = uc.Title,
            UcType = Nz(uc.UcType),
            UcRole = Nz(uc.Role),
            UcDescription = Nz(uc.Description),
            MainData = mainDataResp.Success ? mainDataResp.Data : null
        });
        List<UcBusinessRuleInputDto>? parsedRules = null;
        if (brResp.Success)
        {
            parsedRules = UcAgentMapping.ParseAgentRules(brResp.Data);
            if (parsedRules != null && parsedRules.Count > 0)
                await _ucRepo.BatchReplaceBusinessRulesAsync(ucId, parsedRules);
        }

        List<UcScreenFieldInputDto>? parsedFields = null;
        if (uc.UcType != "action-only")
        {
            var sfResp = await _n8nService.CallUcScreenFieldsAgentAsync(new UcScreenFieldsAgentRequest
            {
                SystemName = systemName,
                UcTitle = uc.Title,
                UcType = Nz(uc.UcType),
                UcRole = Nz(uc.Role),
                UcDescription = Nz(uc.Description),
                MainData = mainDataResp.Success ? mainDataResp.Data : null,
                BusinessRules = UcAgentMapping.ToAgentRules(parsedRules)
            });
            if (sfResp.Success)
            {
                parsedFields = UcAgentMapping.ParseAgentFields(sfResp.Data);
                if (parsedFields != null && parsedFields.Count > 0)
                    await _ucRepo.BatchReplaceScreenFieldsAsync(ucId, parsedFields);
            }
            uc = await _ucRepo.GetUseCaseByIdAsync(ucId) ?? uc;
        }

        var smResp = await _n8nService.CallUcSystemMessagesAgentAsync(new UcSystemMessagesAgentRequest
        {
            SystemName = systemName,
            UcTitle = uc.Title,
            UcType = Nz(uc.UcType),
            UcRole = Nz(uc.Role),
            MainData = mainDataResp.Success ? mainDataResp.Data : null,
            ScreenFields = uc.ScreenFields.Count > 0 ? UcAgentMapping.ToAgentFields(uc.ScreenFields) : UcAgentMapping.ToAgentFields(parsedFields),
            BusinessRules = uc.BusinessRules.Count > 0 ? UcAgentMapping.ToAgentRules(uc.BusinessRules) : UcAgentMapping.ToAgentRules(parsedRules)
        });
        if (smResp.Success)
        {
            var msgs = UcAgentMapping.ParseAgentMessages(smResp.Data);
            if (msgs != null && msgs.Count > 0)
                await _ucRepo.BatchReplaceSystemMessagesAsync(ucId, msgs);

            // Same as the other two call sites: the linked message codes ride back on the screen fields.
            var relinkedFields = UcAgentMapping.ParseAgentFields(smResp.Data);
            if (relinkedFields != null && relinkedFields.Any(f => !string.IsNullOrWhiteSpace(f.FieldTitle)))
                await _ucRepo.BatchReplaceScreenFieldsAsync(ucId, relinkedFields);
        }
    }
}
