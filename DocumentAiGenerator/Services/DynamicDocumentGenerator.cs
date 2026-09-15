// Services/DynamicDocumentGenerator.cs - Enhanced with Dynamic Fields Support
using System.Text;
using System.Text.Json;
using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;

namespace DocumentAiGenerator.Services
{
    public class DynamicDocumentGenerator
    {
        private readonly DynamicTemplateService _templateService;
        private readonly N8nService _n8nService;
        private readonly GeneratedDocumentRepository _generatedDocumentRepository;
        private readonly DynamicFieldsRepository _dynamicFieldsRepository;
        private readonly IContextBuilderService _contextBuilderService;
        private readonly AiLogRepository _aiLogRepository;
        private readonly AiQueueRepository _aiQueueRepository;
        private readonly PromptRepository _promptRepository;
        private readonly ILogger<DynamicDocumentGenerator> _logger;

        public DynamicDocumentGenerator(
            DynamicTemplateService templateService,
            N8nService n8nService,
            GeneratedDocumentRepository generatedDocumentRepository,
            DynamicFieldsRepository dynamicFieldsRepository,
            IContextBuilderService contextBuilderService,
            AiLogRepository aiLogRepository,
            AiQueueRepository aiQueueRepository,
            PromptRepository promptRepository,
            ILogger<DynamicDocumentGenerator> logger)
        {
            _templateService = templateService;
            _n8nService = n8nService;
            _generatedDocumentRepository = generatedDocumentRepository;
            _dynamicFieldsRepository = dynamicFieldsRepository;
            _contextBuilderService = contextBuilderService;
            _aiLogRepository = aiLogRepository;
            _aiQueueRepository = aiQueueRepository;
            _promptRepository = promptRepository;
            _logger = logger;
        }

        /// <summary>
        /// توليد محتوى الوثيقة مع دعم الحقول الديناميكية
        /// </summary>
        public async Task<string> GenerateDocumentAsync(Session session, Dictionary<string, object> collectedData)
        {
            try
            {
                _logger.LogInformation("Generating document for session {SessionId} with dynamic fields support", session.SessionId);

                var selectedSectionIds = JsonSerializer.Deserialize<List<int>>(session.SelectedSections);
                var documentBuilder = new StringBuilder();

                // إضافة عنوان الوثيقة
                documentBuilder.AppendLine($"# {session.ProjectName}");
                documentBuilder.AppendLine();
                documentBuilder.AppendLine($"**تاريخ الإنشاء:** {DateTime.Now:yyyy-MM-dd HH:mm}");
                documentBuilder.AppendLine();

                // معالجة كل قسم
                foreach (var sectionId in selectedSectionIds)
                {
                    var section = await _templateService.GetSectionWithFieldsAsync(sectionId);
                    if (section == null) continue;

                    documentBuilder.AppendLine($"## {section.DisplayName}");
                    documentBuilder.AppendLine();

                    if (!string.IsNullOrEmpty(section.Description))
                    {
                        documentBuilder.AppendLine($"*{section.Description}*");
                        documentBuilder.AppendLine();
                    }

                    // معالجة الحقول العادية والديناميكية
                    await ProcessSectionFieldsAsync(documentBuilder, section, collectedData, session.SessionId);

                    documentBuilder.AppendLine();
                }

                // إضافة تذييل الوثيقة
                AppendDocumentFooter(documentBuilder, session);

                var generatedContent = documentBuilder.ToString();
                _logger.LogInformation("Document generated successfully for session {SessionId}, content length: {Length}",
                    session.SessionId, generatedContent.Length);

                return generatedContent;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error generating document for session {SessionId}", session.SessionId);
                throw;
            }
        }

        /// <summary>
        /// معالجة حقول القسم (عادية وديناميكية)
        /// </summary>
        private async Task ProcessSectionFieldsAsync(StringBuilder documentBuilder, Section section,
            Dictionary<string, object> collectedData, string sessionId)
        {
            foreach (var field in section.Fields.OrderBy(f => f.SortOrder))
            {
                try
                {
                    // معالجة الحقل العادي
                    await ProcessRegularFieldAsync(documentBuilder, sessionId, field, collectedData);

                    // فحص وجود حقول ديناميكية
                    var dynamicFields = await _dynamicFieldsRepository.GetDynamicFieldsByParentAsync(field.FieldId);
                    if (dynamicFields.Any())
                    {
                        await ProcessDynamicFieldsAsync(documentBuilder, field, dynamicFields, sessionId);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error processing field {FieldId} in section {SectionId}",
                        field.FieldId, section.Id);
                }
            }
        }

        /// <summary>
        /// معالجة الحقل العادي
        /// </summary>
        private async Task ProcessRegularFieldAsync(StringBuilder documentBuilder, string sessionId, FieldDto field,
            Dictionary<string, object> collectedData)
        {
            if (!collectedData.ContainsKey(field.FieldCode))
                return;

            var fieldValue = collectedData[field.FieldCode]?.ToString() ?? "";
            if (string.IsNullOrWhiteSpace(fieldValue))
                return;

            // معالجة القيمة حسب نوع الحقل
            var processedValue = await ProcessFieldValueAsync(field, fieldValue, sessionId);

            // إضافة المحتوى للوثيقة
            if (!string.IsNullOrEmpty(field.ContentTemplate))
            {
                var templatedContent = field.ContentTemplate
                    .Replace("{displayName}", field.DisplayName)
                    .Replace("{value}", processedValue)
                    .Replace("{originalValue}", fieldValue);

                documentBuilder.AppendLine(templatedContent);
            }
            else
            {
                // تنسيق افتراضي حسب نوع الحقل
                AppendFieldContent(documentBuilder, field, processedValue);
            }

            documentBuilder.AppendLine();
        }
        /// <summary>
        /// إضافة محتوى الحقل للوثيقة حسب نوعه
        /// </summary>
        private void AppendFieldContent(StringBuilder documentBuilder, FieldDto field, string processedValue)
        {
            switch (field.FieldType)
            {
                case (int)FieldTypes.List:
                    AppendListContent(documentBuilder, field.DisplayName, processedValue);
                    break;

                case (int)FieldTypes.Textarea:
                    AppendTextareaContent(documentBuilder, field.DisplayName, processedValue);
                    break;

                default:
                    AppendDefaultContent(documentBuilder, field.DisplayName, processedValue);
                    break;
            }
        }
        /// <summary>
        /// معالجة الحقول الديناميكية
        /// </summary>
        private async Task ProcessDynamicFieldsAsync(StringBuilder documentBuilder, FieldDto parentField,
            List<FieldDto> dynamicFields, string sessionId)
        {
            try
            {
                _logger.LogInformation("Processing {Count} dynamic fields for parent field {FieldId}",
                    dynamicFields.Count, parentField.FieldId);

                documentBuilder.AppendLine($"### {parentField.DisplayName} - التفاصيل");
                documentBuilder.AppendLine();

                // الحصول على بيانات الحقول الديناميكية المولدة
                var generatedFields = await _generatedDocumentRepository.GetGeneratedFieldsAsync(sessionId);
                var dynamicGeneratedFields = generatedFields.Where(gf =>
                    dynamicFields.Any(df => df.FieldId == gf.FieldId)).ToList();

                if (!dynamicGeneratedFields.Any())
                {
                    documentBuilder.AppendLine("*لا توجد بيانات متاحة للحقول الديناميكية*");
                    documentBuilder.AppendLine();
                    return;
                }

                // تجميع البيانات حسب نوع العرض المطلوب
                await ProcessDynamicFieldsGroupedAsync(documentBuilder, parentField, dynamicGeneratedFields);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing dynamic fields for parent field {FieldId}", parentField.FieldId);
                documentBuilder.AppendLine("*خطأ في معالجة الحقول الديناميكية*");
                documentBuilder.AppendLine();
            }
        }

        /// <summary>
        /// معالجة الحقول الديناميكية المجمعة
        /// </summary>
        private async Task ProcessDynamicFieldsGroupedAsync(StringBuilder documentBuilder, FieldDto parentField,
            List<GeneratedDocumentFieldDto> dynamicGeneratedFields)
        {
            switch (parentField.FieldType)
            {
                case (int)FieldTypes.List:
                    ProcessDynamicFieldsAsList(documentBuilder, dynamicGeneratedFields);
                    break;

                case (int)FieldTypes.Textarea:
                    await ProcessDynamicFieldsAsDetailedSections(documentBuilder, dynamicGeneratedFields);
                    break;

                default:
                    ProcessDynamicFieldsAsTable(documentBuilder, dynamicGeneratedFields);
                    break;
            }
        }

        /// <summary>
        /// عرض الحقول الديناميكية كقائمة
        /// </summary>
        private void ProcessDynamicFieldsAsList(StringBuilder documentBuilder,
            List<GeneratedDocumentFieldDto> dynamicFields)
        {
            foreach (var field in dynamicFields.OrderBy(f => f.GeneratedFieldId))
            {
                var value = GetBestFieldValue(field);
                if (!string.IsNullOrWhiteSpace(value))
                {
                    documentBuilder.AppendLine($"- **{field.DisplayName}:** {value}");
                }
            }
        }

        /// <summary>
        /// عرض الحقول الديناميكية كأقسام مفصلة
        /// </summary>
        private async Task ProcessDynamicFieldsAsDetailedSections(StringBuilder documentBuilder,
            List<GeneratedDocumentFieldDto> dynamicFields)
        {
            foreach (var field in dynamicFields.OrderBy(f => f.GeneratedFieldId))
            {
                var value = GetBestFieldValue(field);
                if (!string.IsNullOrWhiteSpace(value))
                {
                    documentBuilder.AppendLine($"#### {field.DisplayName}");
                    documentBuilder.AppendLine();
                    documentBuilder.AppendLine(value);
                    documentBuilder.AppendLine();
                }
            }
        }

        /// <summary>
        /// عرض الحقول الديناميكية كجدول
        /// </summary>
        private void ProcessDynamicFieldsAsTable(StringBuilder documentBuilder,
            List<GeneratedDocumentFieldDto> dynamicFields)
        {
            if (!dynamicFields.Any()) return;

            // إنشاء جدول Markdown
            documentBuilder.AppendLine("| العنصر | التفاصيل |");
            documentBuilder.AppendLine("|--------|----------|");

            foreach (var field in dynamicFields.OrderBy(f => f.GeneratedFieldId))
            {
                var value = GetBestFieldValue(field);
                if (!string.IsNullOrWhiteSpace(value))
                {
                    // تنظيف القيمة لتكون مناسبة للجدول
                    var cleanValue = value.Replace("\n", " ").Replace("\r", "").Replace("|", "\\|");
                    if (cleanValue.Length > 100)
                    {
                        cleanValue = cleanValue.Substring(0, 97) + "...";
                    }

                    documentBuilder.AppendLine($"| {field.DisplayName} | {cleanValue} |");
                }
            }
        }

        /// <summary>
        /// الحصول على أفضل قيمة للحقل (محسنة بالذكاء الاصطناعي أو أصلية)
        /// </summary>
        private string GetBestFieldValue(GeneratedDocumentFieldDto field)
        {
            // إعطاء أولوية للقيمة المحسنة بالذكاء الاصطناعي
            if (!string.IsNullOrWhiteSpace(field.AiEnhancedValue))
            {
                return field.AiEnhancedValue;
            }

            return field.FieldValue ?? "";
        }

        /// <summary>
        /// معالجة قيمة الحقل بالذكاء الاصطناعي
        /// </summary>
        public async Task<string> ProcessFieldValueAsync(FieldDto field, string fieldValue, string sessionId)
        {
            try
            {
                // فحص إذا كان الحقل يتطلب معالجة بالذكاء الاصطناعي
                if (field.DataProcessingTypeId != (int)DataProcessingTypes.AI)
                {
                    return fieldValue;
                }

                // إنشاء prompt للمعالجة
                var prompt = CreateProcessingPrompt(field, fieldValue);

                GeneratedDocumentFieldDto generatedFieldDto = new GeneratedDocumentFieldDto {
                  SessionId = sessionId,
        FieldId = field.FieldId,
        FieldValue = fieldValue,
        DisplayName = field.DisplayName,
        Prompt = field.Prompt,
        ContentTemplate = field.ContentTemplate,
         DataProcessingTypeId = field.DataProcessingTypeId,

    };
                // إرسال للـ N8n للمعالجة
                var n8nResult = await _n8nService.ProcessDocumentFieldAsync(generatedFieldDto);

                if (!string.IsNullOrWhiteSpace(n8nResult.Output))
                {
                    _logger.LogInformation("Field {FieldCode} processed with AI successfully", field.FieldCode);
                    return n8nResult.Output;
                }

                return fieldValue;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing field {FieldCode} with AI", field.FieldCode);
                return fieldValue;
            }
        }

        /// <summary>
        /// معالجة حقل ديناميكي مع N8n
        /// </summary>
        public async Task<N8nFieldProcessingResult> ProcessFieldWithN8nAsync(
            GeneratedDocumentFieldDto field,
            string? sessionProjectName = null,
            string? documentType = null)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();

            if (string.IsNullOrWhiteSpace(field.FieldValue))
            {
                return new N8nFieldProcessingResult
                {
                    Success = true,
                    FieldCode = field.FieldId.ToString(),
                    OriginalValue = field.FieldValue ?? string.Empty,
                    EnhancedValue = field.FieldValue ?? string.Empty
                };
            }

            try
            {
                // Build previous-fields context (US1 — T015/T016)
                var context = await _contextBuilderService.BuildContextAsync(
                    field.SessionId,
                    field.DisplayName,
                    field.SectionName ?? string.Empty);

                // Load enhanced prompt if available (US4 — T020/T021)
                if (!string.IsNullOrWhiteSpace(field.FieldCode))
                {
                    try
                    {
                        var promptConfig = await _promptRepository.GetFieldPromptAsync(field.FieldCode);
                        if (promptConfig != null && !string.IsNullOrWhiteSpace(promptConfig.EnhancedPrompt))
                        {
                            field.Prompt = promptConfig.EnhancedPrompt;
                            _logger.LogDebug("Using enhanced prompt for field {FieldCode}", field.FieldCode);
                        }
                    }
                    catch (Exception promptEx)
                    {
                        _logger.LogWarning(promptEx, "Failed to load enhanced prompt for {FieldCode} — falling back to basic prompt", field.FieldCode);
                    }
                }

                // Call n8n with context (T017)
                var result = await _n8nService.ProcessDocumentFieldWithContextAsync(field, context, sessionProjectName, documentType);

                sw.Stop();

                // AI interaction logging (T023)
                _ = _aiLogRepository.InsertLogAsync(new Repositories.AiInteractionLog
                {
                    SessionId = int.TryParse(field.SessionId, out var sid) ? sid : 0,
                    FieldCode = field.FieldId.ToString(),
                    OperationType = "field_enhance",
                    ModelUsed = "n8n/routed",
                    PromptSent = field.Prompt ?? string.Empty,
                    ResponseReceived = result.EnhancedValue,
                    ProcessingTimeMs = (int)sw.ElapsedMilliseconds,
                    Success = result.Success,
                    ErrorMessage = result.ErrorMessage,
                    CreatedAt = DateTime.UtcNow
                });

                return result;
            }
            catch (Exception ex)
            {
                sw.Stop();
                _logger.LogError(ex, "Error processing field {FieldId} with AI — enqueueing for retry", field.GeneratedFieldId);

                // Graceful degradation: enqueue for background retry (T024)
                _ = _aiQueueRepository.EnqueueAsync(new Repositories.AiQueueItem
                {
                    SessionId = int.TryParse(field.SessionId, out var sid2) ? sid2 : 0,
                    FieldCode = field.FieldId.ToString(),
                    OriginalValue = field.FieldValue ?? string.Empty,
                    ProcessingTypeId = field.DataProcessingTypeId,
                    MaxRetries = 3
                });

                return new N8nFieldProcessingResult
                {
                    Success = false,
                    FieldCode = field.FieldId.ToString(),
                    OriginalValue = field.FieldValue ?? string.Empty,
                    EnhancedValue = field.FieldValue ?? string.Empty,
                    ErrorMessage = ex.Message
                };
            }
        }

        /// <summary>
        /// إنشاء prompt لمعالجة الحقل العادي
        /// </summary>
        private string CreateProcessingPrompt(FieldDto field, string fieldValue)
        {
            var promptBuilder = new StringBuilder();

            promptBuilder.AppendLine($"قم بتحسين وتطوير المحتوى التالي:");
            promptBuilder.AppendLine($"نوع الحقل: {field.DisplayName}");

            if (!string.IsNullOrEmpty(field.ProcessingInstructions))
            {
                promptBuilder.AppendLine($"تعليمات المعالجة: {field.ProcessingInstructions}");
            }

            promptBuilder.AppendLine($"المحتوى الأصلي: {fieldValue}");
            promptBuilder.AppendLine();
            promptBuilder.AppendLine("يرجى تحسين المحتوى وجعله أكثر وضوحاً ومهنية مع الحفاظ على المعنى الأصلي.");

            return promptBuilder.ToString();
        }



        /// <summary>
        /// إضافة محتوى القائمة
        /// </summary>
        private void AppendListContent(StringBuilder documentBuilder, string displayName, string value)
        {
            documentBuilder.AppendLine($"### {displayName}");
            documentBuilder.AppendLine();

            var items = value.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var item in items)
            {
                if (!string.IsNullOrWhiteSpace(item))
                {
                    documentBuilder.AppendLine($"- {item.Trim()}");
                }
            }
        }

        /// <summary>
        /// إضافة محتوى النص الطويل
        /// </summary>
        private void AppendTextareaContent(StringBuilder documentBuilder, string displayName, string value)
        {
            documentBuilder.AppendLine($"### {displayName}");
            documentBuilder.AppendLine();
            documentBuilder.AppendLine(value);
        }

        /// <summary>
        /// إضافة المحتوى الافتراضي
        /// </summary>
        private void AppendDefaultContent(StringBuilder documentBuilder, string displayName, string value)
        {
            documentBuilder.AppendLine($"**{displayName}:** {value}");
        }

        /// <summary>
        /// إضافة تذييل الوثيقة
        /// </summary>
        private void AppendDocumentFooter(StringBuilder documentBuilder, Session session)
        {
            documentBuilder.AppendLine("---");
            documentBuilder.AppendLine();
            documentBuilder.AppendLine("**معلومات الوثيقة:**");
            documentBuilder.AppendLine($"- تاريخ الإنشاء: {session.CreatedAt:yyyy-MM-dd HH:mm}");

            if (session.CompletedAt.HasValue)
            {
                documentBuilder.AppendLine($"- تاريخ الإكمال: {session.CompletedAt.Value:yyyy-MM-dd HH:mm}");
            }

            documentBuilder.AppendLine($"- رقم الجلسة: {session.SessionId}");
            documentBuilder.AppendLine();
            documentBuilder.AppendLine("*تم إنشاء هذه الوثيقة باستخدام مولد الوثائق الذكي*");
        }

        /// <summary>
        /// حفظ الوثيقة المولدة
        /// </summary>
        public async Task<Guid> SaveGeneratedDocumentAsync(Session session, string content, string format)
        {
            try
            {
                var sectionMapping = await CreateSectionMappingAsync(session);

                var documentId = await _generatedDocumentRepository.SaveDocumentAsync(
                    session.SessionId,
                    session.ProjectName,
                    content,
                    format,
                    sectionMapping
                );

                _logger.LogInformation("Generated document saved with ID {DocumentId} for session {SessionId}",
                    documentId, session.SessionId);

                return documentId;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving generated document for session {SessionId}", session.SessionId);
                throw;
            }
        }

        /// <summary>
        /// إنشاء خريطة الأقسام للوثيقة
        /// </summary>
        private async Task<string> CreateSectionMappingAsync(Session session)
        {
            try
            {
                var selectedSectionIds = JsonSerializer.Deserialize<List<int>>(session.SelectedSections);
                var sectionMapping = new List<object>();

                foreach (var sectionId in selectedSectionIds)
                {
                    var section = await _templateService.GetSectionWithFieldsAsync(sectionId);
                    if (section != null)
                    {
                        var sectionInfo = new
                        {
                            sectionId = section.Id,
                            sectionName = section.DisplayName,
                            sectionType = section.SectionType,
                            fieldsCount = section.Fields?.Count ?? 0,
                            dynamicFieldsCount = 0 // سيتم حسابه لاحقاً
                        };

                        sectionMapping.Add(sectionInfo);
                    }
                }

                return JsonSerializer.Serialize(sectionMapping, new JsonSerializerOptions { WriteIndented = true });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating section mapping for session {SessionId}", session.SessionId);
                return "{}";
            }
        }
    }
}