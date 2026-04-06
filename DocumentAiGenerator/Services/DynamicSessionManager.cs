// Services/DynamicSessionManager.cs - Enhanced with Dynamic Fields Support
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.Eventing.Reader;
using System.Text.Json;
using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;

namespace DocumentAiGenerator.Services
{
    public class DynamicSessionManager
    {
        private readonly ILogger<DynamicSessionManager> _logger;
        private readonly SessionRepository _sessionRepository;
        private readonly DynamicTemplateService _templateService;
        private readonly GeneratedDocumentService _generatedDocumentService;
        private readonly IDocumentCacheService _cacheService;
        private readonly DynamicFieldsRepository _dynamicFieldsRepository;
        private readonly WizardStateService _wizardStateService;

        public DynamicSessionManager(
            ILogger<DynamicSessionManager> logger,
            SessionRepository sessionRepository,
            DynamicTemplateService templateService,
            GeneratedDocumentService generatedDocumentService,
            IDocumentCacheService cacheService,
            DynamicFieldsRepository dynamicFieldsRepository,
            WizardStateService wizardStateService)
        {
            _logger = logger;
            _sessionRepository = sessionRepository;
            _templateService = templateService;
            _generatedDocumentService = generatedDocumentService;
            _cacheService = cacheService;
            _dynamicFieldsRepository = dynamicFieldsRepository;
            _wizardStateService = wizardStateService;
        }

        /// <summary>
        /// معالجة حقل في الجلسة مع دعم الحقول الديناميكية
        /// </summary>
        public async Task<SessionProgressDto> ProcessFieldAsync(string userId, ProcessFieldRequest request)
        {
            try
            {
                var session = await _sessionRepository.GetSessionAsync(request.SessionId, userId);
                if (session == null)
                {
                    throw new InvalidOperationException("Session not found");
                }
                FieldDto fieldDto = await _templateService.GetFieldAsync(request.FieldId, request.IsInDynamicFieldsMode);
                // التحقق من صحة بيانات الحقل
                var validationResult = await _templateService.ValidateFieldValueAsync(fieldDto, request.FieldValue, request.IsInDynamicFieldsMode);
                if (!validationResult.IsValid)
                {
                    throw new Models.ValidationException(validationResult.ErrorMessage);
                }

                if (fieldDto == null)
                {
                    throw new InvalidOperationException("Field not found");
                }

                // تحديث البيانات المجمعة
                var collectedData = await GetCollectedDataAsync(request.SessionId, userId);

                // حفظ البيانات الأولية للحقل
                await _generatedDocumentService.SaveFieldIntialDataAsync(request.FieldId, request.FieldValue.ToString(), fieldDto.SectionId);
                //[TODO]// to geet it from request.IsInDynamicFieldsMode 
                // فحص إذا كان هذا حقل ديناميكي
                var isDynamicField = await _dynamicFieldsRepository.IsFieldDynamicAsync(request.FieldId);
                if (session.CurrentFieldId != null)
                {
                    if (isDynamicField)
                    {
                        // معالجة الحقل الديناميكي
                        await ProcessDynamicFieldCompletionAsync(session, fieldDto, request.FieldValue.ToString());
                    }
                    else
                    {
                        // فحص إذا كان الحقل الرئيسي يحتوي على حقول ديناميكية
                        if (fieldDto.IncludeDynamicFields == true && !string.IsNullOrWhiteSpace(request.FieldValue.ToString()))
                        {
                            // إنشاء الحقول الديناميكية
                            await CreateDynamicFieldsAsync(session, fieldDto, request.FieldValue.ToString());

                            // الانتقال للحقل الديناميكي الأول
                            await MoveToFirstDynamicFieldAsync(session, fieldDto.FieldId);
                        }
                        else
                        {
                            // معالجة عادية - الانتقال للحقل التالي
                            await ProcessRegularFieldCompletionAsync(session);
                        }
                    }
                }
                else
                {
                    await ProcessRegularFieldCompletionAsync(session);
                }

                // تحديث الجلسة
                session.LastUpdated = DateTime.UtcNow;
                await _sessionRepository.UpdateSessionAsync(session);

                // إبطال ذاكرة التخزين المؤقت للتقدم
                await _cacheService.RemoveAsync($"session_progress_{request.SessionId}");

                return await GetSessionProgressAsync(session.SessionId, userId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing field {FieldId} for session {SessionId}",
                    request.FieldId, request.SessionId);
                throw;
            }
        }

        /// <summary>
        /// إنشاء الحقول الديناميكية من بيانات الحقل الرئيسي
        /// </summary>
        private async Task CreateDynamicFieldsAsync(Session session, FieldDto parentField, string fieldValue)
        {
            try
            {
                _logger.LogInformation("Creating dynamic fields for parent field {FieldId} in session {SessionId}",
                    parentField.FieldId, session.SessionId);

                // تقسيم البيانات على السطور وإزالة السطور الفارغة
                var lines = fieldValue.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
                                     .Select(line => line.Trim())
                                     .Where(line => !string.IsNullOrWhiteSpace(line))
                                     .ToList();

                if (!lines.Any())
                {
                    _logger.LogWarning("No valid lines found for dynamic field creation");
                    return;
                }

                // حذف أي حقول ديناميكية موجودة مسبقاً لهذا الحقل الرئيسي
                await _dynamicFieldsRepository.DeleteDynamicFieldsByParentAsync(parentField.FieldId);

                // إنشاء حقل ديناميكي لكل سطر
                var sortOrder = 1;
                var createdFields = new List<int>();

                foreach (var line in lines)
                {
                    var dynamicField = new FieldDto
                    {
                        ParentFieldId = parentField.FieldId,
                        FieldCode = $"{parentField.FieldCode}_dynamic_{sortOrder}",
                        DisplayName = line, // استخدام محتوى السطر كاسم العرض
                        FieldType = parentField.FieldType,
                        IsRequired = false, // الحقول الديناميكية عادة غير مطلوبة
                        SortOrder = sortOrder,
                        Prompt = parentField.Prompt,
                        PlaceholderText = $"أدخل تفاصيل {line}",
                        HelpText = parentField.HelpText,
                        DefaultValue = parentField.DefaultValue,
                        ValidationRules = parentField.ValidationRules,
                        FieldOptions = parentField.FieldOptions,
                        DataProcessingTypeId = parentField.DataProcessingTypeId,
                        ContentTemplate = parentField.ContentTemplate,
                        ProcessingInstructions = parentField.ProcessingInstructions,
                        MinLength = parentField.MinLength,
                        MaxLength = parentField.MaxLength,
                        IsConditional = false,
                        ConditionalLogic = null,
                        CreatedAt = DateTime.UtcNow,
                        CreatedBy = session.UserId
                    };

                    var createdFieldId = await _dynamicFieldsRepository.CreateDynamicFieldAsync(dynamicField);
                    createdFields.Add(createdFieldId);

                    _logger.LogInformation("Created dynamic field {FieldId} with display name '{DisplayName}'",
                        createdFieldId, line);

                    sortOrder++;
                }

                // تحديث إجمالي الخطوات في الجلسة
                session.TotalSteps += createdFields.Count;

                _logger.LogInformation("Successfully created {Count} dynamic fields for parent field {FieldId}",
                    createdFields.Count, parentField.FieldId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating dynamic fields for parent field {FieldId}", parentField.FieldId);
                throw;
            }
        }

        /// <summary>
        /// الانتقال للحقل الديناميكي الأول
        /// </summary>
        private async Task MoveToFirstDynamicFieldAsync(Session session, int parentFieldId)
        {
            try
            {
                var dynamicFields = await _dynamicFieldsRepository.GetDynamicFieldsByParentAsync(parentFieldId);
                var firstDynamicField = dynamicFields.OrderBy(f => f.SortOrder).FirstOrDefault();

                if (firstDynamicField != null)
                {
                    session.CurrentFieldId = firstDynamicField.FieldId;
                    session.CurrentFieldType = "dynamic"; // إضافة نوع الحقل للتمييز

                    _logger.LogInformation("Moved to first dynamic field {FieldId} for parent {ParentFieldId}",
                        firstDynamicField.FieldId, parentFieldId);
                }
                else
                {
                    _logger.LogWarning("No dynamic fields found for parent field {FieldId}", parentFieldId);
                    // الانتقال للحقل التالي العادي
                    await MoveToNextRegularFieldAsync(session);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error moving to first dynamic field for parent {ParentFieldId}", parentFieldId);
                throw;
            }
        }

        /// <summary>
        /// معالجة اكتمال حقل ديناميكي
        /// </summary>
        private async Task ProcessDynamicFieldCompletionAsync(Session session, FieldDto field, string fieldValue)
        {
            try
            {
                // زيادة عدد الخطوات المكتملة
                session.CompletedSteps++;
                //var isDynamic = (session.CurrentFieldType == "dynamic");
                var currentField = await _templateService.GetFieldAsync(session.CurrentFieldId.Value, true);

                if (currentField != null)
                {
                    var nextDynamicField = await _dynamicFieldsRepository.GetNextDynamicFieldAsync(
                        currentField.ParentFieldId, currentField.SortOrder);

                    if (nextDynamicField != null)
                    {
                        // الانتقال للحقل الديناميكي التالي
                        session.CurrentFieldId = nextDynamicField.FieldId;

                        _logger.LogInformation("Moved to next dynamic field {FieldId}", nextDynamicField.FieldId);
                    }
                    else
                    {
                        // انتهت الحقول الديناميكية، الانتقال للحقل الرئيسي التالي
                        await MoveToNextRegularFieldAsync(session);

                        _logger.LogInformation("Completed all dynamic fields for parent {ParentFieldId}, moving to next regular field",
                            currentField.ParentFieldId);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing dynamic field completion for field {FieldId}", field.FieldId);
                throw;
            }
        }

        /// <summary>
        /// معالجة اكتمال حقل عادي
        /// </summary>
        private async Task ProcessRegularFieldCompletionAsync(Session session)
        {
            session.CompletedSteps++;
            await MoveToNextRegularFieldAsync(session);
        }

        /// <summary>
        /// الانتقال للحقل العادي التالي
        /// </summary>
        private async Task MoveToNextRegularFieldAsync(Session session)
        {
            try
            {
                    var selectedSectionIds = JsonSerializer.Deserialize<List<int>>(session.SelectedSections);

                // الحصول على جميع الحقول العادية مرتبة (بدون الحقول الديناميكية)
                var allRegularFields = new List<FieldDto>();
                foreach (var sectionId in selectedSectionIds)
                {
                    var section = await _templateService.GetSectionWithFieldsAsync(sectionId);
                    if (section?.Fields != null)
                    {
                        allRegularFields.AddRange(section.Fields.OrderBy(f => f.SortOrder));
                    }
                }

                // البحث عن موضع الحقل الحالي
                var currentFieldIndex = -1;
                var isDynamic = (session.CurrentFieldType == "dynamic");
                var currentField = await _templateService.GetFieldAsync(session.CurrentFieldId.Value, isDynamic);
                if (currentField != null)
                {
                    currentFieldIndex = allRegularFields.FindIndex(f => f.FieldId == currentField.ParentFieldId);
                }


                //// إذا كان الحقل الحالي ديناميكي، نحتاج للعثور على الحقل الرئيسي
                //if (session.CurrentFieldType == "dynamic")
                //{
                //    var dynamicField = await _dynamicFieldsRepository.GetDynamicFieldAsync(session.CurrentFieldId.Value);
                //    if (dynamicField != null)
                //    {
                //        currentFieldIndex = allRegularFields.FindIndex(f => f.FieldId == dynamicField.ParentFieldId);
                //    }
                //}
                //else
                //{
                //    currentFieldIndex = allRegularFields.FindIndex(f => f.FieldId == session.CurrentFieldId);
                //}

                // الانتقال للحقل التالي
                if (currentFieldIndex >= 0 && currentFieldIndex < allRegularFields.Count - 1)
                {
                    var nextField = allRegularFields[currentFieldIndex + 1];
                    session.CurrentFieldId = nextField.FieldId;
                    session.CurrentSectionId = nextField.SectionId;
                    session.CurrentFieldType = "regular";

                    _logger.LogInformation("Moved to next regular field {FieldCode} in session {SessionId}",
                        nextField.FieldCode, session.SessionId);
                }
                else
                {
                    // لا توجد حقول أخرى - الجلسة مكتملة
                    session.CurrentFieldId = null;
                    session.CurrentSectionId = null;
                    session.CurrentFieldType = null;
                    session.Status = ProgressStatus.Completed;
                    session.CompletedAt = DateTime.UtcNow;

                    //  معالجة وتحسين محتوى الوثيقة بالذكاء الاصطناعي
                    //We will use generate document event
                    //var generatedAiEnhancedContent = await _generatedDocumentService.ProcessAndEnhanceDocumentFieldsAsync(session.SessionId);

                    _logger.LogInformation("Session {SessionId} completed - all fields processed", session.SessionId);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error moving to next regular field for session {SessionId}", session.SessionId);
                throw;
            }
        }

        /// <summary>
        /// الحصول على تقدم الجلسة مع دعم الحقول الديناميكية
        /// </summary>
        public async Task<SessionProgressDto> GetSessionProgressAsync(string sessionId, string userId)
        {
            try
            {
                // محاولة الحصول من الذاكرة المؤقتة أولاً
                var cacheKey = $"session_progress_{sessionId}";
                var cachedProgress = await _cacheService.GetAsync<SessionProgressDto>(cacheKey);
                if (cachedProgress != null)
                {
                    return cachedProgress;
                }

                var session = await _sessionRepository.GetSessionAsync(sessionId, userId);
                if (session == null)
                {
                    return null;
                }

                var progressDto = new SessionProgressDto
                {
                    SessionId = session.SessionId,
                    ProjectName = session.ProjectName,
                    Status = session.Status,
                    CompletedSteps = session.CompletedSteps,
                    TotalSteps = session.TotalSteps,
                    ProgressPercentage = session.TotalSteps > 0 ? (session.CompletedSteps * 100m) / session.TotalSteps : 0
                };

                // إضافة القالب الحالي
                if (session.CurrentSectionId.HasValue)
                {
                    var currentSection = await _templateService.GetSectionAsync(session.CurrentSectionId.Value);
                    if (currentSection != null)
                    {
                        progressDto.CurrentSection = new SectionDto
                        {
                            Id = currentSection.Id,
                            Code = currentSection.Code,
                            DisplayName = currentSection.DisplayName,
                            Description = currentSection.Description,
                            SectionType = currentSection.SectionType,
                            IsRequired = currentSection.IsRequired
                        };
                    }
                }

                // إضافة الحقل الحالي (عادي أو ديناميكي)
                if (session.CurrentFieldId.HasValue && session.CurrentFieldId.Value>0)
                {
                    var isDynamic = (session.CurrentFieldType == "dynamic") ;
                    var currentField = await _templateService.GetFieldAsync(session.CurrentFieldId.Value, isDynamic);
                    if (currentField != null)
                    {
                        progressDto.CurrentField = currentField;
                    }
                    //[TODO] [CHeck in debugger]
                    //if (session.CurrentFieldType == "dynamic")
                    //{
                    //    var currentDynamicField = await _templateService.GetFieldAsync(session.CurrentFieldId.Value, true);
                    //    if (currentDynamicField != null)
                    //    {
                    //        progressDto.CurrentField = await MapDynamicFieldToDto(currentDynamicField);
                    //    }
                    //}
                    //else
                    //{
                    //    var currentField = await _templateService.GetFieldAsync(session.CurrentFieldId.Value);
                    //    if (currentField != null)
                    //    {
                    //        progressDto.CurrentField = await MapFieldToDto(currentField);
                    //    }
                    //}
                }

                // إضافة البيانات المجمعة
                progressDto.CollectedData = await GetCollectedDataAsync(sessionId, userId);

                // حفظ في الذاكرة المؤقتة لمدة دقيقة واحدة
                await _cacheService.SetAsync(cacheKey, progressDto, TimeSpan.FromMinutes(1));

                return progressDto;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting session progress for session {SessionId}", sessionId);
                throw;
            }
        }




        // باقي الدوال الموجودة مسبقاً...

        /// <summary>
        /// بدء جلسة وثيقة جديدة
        /// </summary>
        public async Task<Session> StartSessionAsync(string sessionId, string userId, StartSessionRequest request)
        {
            try
            {
                _logger.LogInformation("Starting document session {SessionId} for user {UserId} with document type {TemplateId}",
                    sessionId, userId, request.TemplateId);

                // التحقق من صحة البيانات
                await ValidateSessionRequestAsync(request);

                // إنشاء الجلسة
                var session = new Session
                {
                    SessionId = sessionId,
                    UserId = userId,
                    TemplateId = request.TemplateId,
                    ProjectName = request.ProjectName,
                    Status = ProgressStatus.Started,
                    SelectedSections = JsonSerializer.Serialize(request.SelectedSectionIds),
                    CollectedData = "{}",
                    CreatedAt = DateTime.UtcNow,
                    LastUpdated = DateTime.UtcNow,
                    CurrentFieldType = "regular" // تحديد نوع الحقل الأولي
                };

                // حساب إجمالي الخطوات (الحقول العادية فقط في البداية)
                session.TotalSteps = await CalculateInitialTotalStepsAsync(request.SelectedSectionIds);

                // تحديد الحقل الأول
                await SetFirstFieldAsync(session, request.SelectedSectionIds);

                // حفظ الجلسة
                var createdSession = await _sessionRepository.CreateSessionAsync(session);

                // تحديث حالة الجلسة إلى "قيد التقدم"
                createdSession.Status = ProgressStatus.InProgress;
                await _sessionRepository.UpdateSessionAsync(createdSession);
                await _generatedDocumentService.SaveDocumentInitialDataAsync(createdSession.SessionId, createdSession.UserId, request);

                // Initialize wizard state for the selected sections
                var allSections = await _templateService.GetSectionsByTemplateAsync(request.TemplateId);
                var selectedSections = allSections
                    .Where(s => request.SelectedSectionIds.Contains(s.Id))
                    .ToList();
                await _wizardStateService.InitializeWizardStateAsync(createdSession.SessionId, selectedSections);

                _logger.LogInformation("Document session {SessionId} started successfully with {TotalSteps} initial steps",
                    sessionId, session.TotalSteps);

                return createdSession;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error starting session {SessionId} for user {UserId}", sessionId, userId);
                throw;
            }
        }

        /// <summary>
        /// حساب إجمالي الخطوات الأولية (الحقول العادية فقط)
        /// </summary>
        private async Task<int> CalculateInitialTotalStepsAsync(List<int> sectionIds)
        {
            var totalSteps = 0;

            foreach (var sectionId in sectionIds)
            {
                var fields = await _templateService.GetFieldsAsync(sectionId);
                totalSteps += fields.Count;
            }

            return totalSteps;
        }

        /// <summary>
        /// تحديد الحقل الأول
        /// </summary>
        private async Task SetFirstFieldAsync(Session session, List<int> sectionIds)
        {
            if (sectionIds.Any())
            {
                var firstSection = await _templateService.GetSectionWithFieldsAsync(sectionIds.First());
                if (firstSection?.Fields.Any() == true)
                {
                    var firstField = firstSection.Fields.OrderBy(f => f.SortOrder).First();
                    session.CurrentSectionId = firstSection.Id;
                    session.CurrentFieldId = firstField.FieldId;
                    session.CurrentFieldType = "regular";
                }
            }
        }

        // إضافة باقي الدوال المساعدة المطلوبة...

        /// <summary>
        /// التحقق من صحة طلب الجلسة
        /// </summary>
        private async Task ValidateSessionRequestAsync(StartSessionRequest request)
        {
            if (request.TemplateId <= 0)
            {
                throw new Models.ValidationException("نوع الوثيقة غير صحيح");
            }

            if (string.IsNullOrWhiteSpace(request.ProjectName))
            {
                throw new Models.ValidationException("اسم المشروع مطلوب");
            }

            if (request.ProjectName.Length > 300)
            {
                throw new Models.ValidationException("اسم المشروع طويل جداً");
            }

            if (request.SelectedSectionIds == null || !request.SelectedSectionIds.Any())
            {
                throw new Models.ValidationException("يجب اختيار قالب واحد على الأقل");
            }

            // التحقق من وجود نوع الوثيقة
            var template = await _templateService.GetTemplateAsync(request.TemplateId);
            if (template == null)
            {
                throw new Models.ValidationException("نوع الوثيقة غير موجود");
            }

            // التحقق من صحة القوالب
            foreach (var sectionId in request.SelectedSectionIds)
            {
                var section = await _templateService.GetSectionAsync(sectionId);
                if (section == null)
                {
                    throw new Models.ValidationException($"القالب {sectionId} غير موجود");
                }

                if (section.TemplateId != request.TemplateId)
                {
                    throw new Models.ValidationException($"القالب {sectionId} لا ينتمي لنوع الوثيقة المحدد");
                }
            }
        }

        /// <summary>
        /// الحصول على البيانات المجمعة
        /// </summary>
        public async Task<Dictionary<string, object>> GetCollectedDataAsync(string sessionId, string userId)
        {
            try
            {
                var session = await _sessionRepository.GetSessionAsync(sessionId, userId);
                if (session == null || string.IsNullOrEmpty(session.CollectedData))
                {
                    return new Dictionary<string, object>();
                }

                var collectedData = JsonSerializer.Deserialize<Dictionary<string, object>>(session.CollectedData) ??
                                    new Dictionary<string, object>();

                return collectedData;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting collected data for session {SessionId}", sessionId);
                throw;
            }
        }

        /// <summary>
        /// التحقق من اكتمال الجلسة
        /// </summary>
        public async Task<bool> IsSessionCompletedAsync(string sessionId, string userId)
        {
            try
            {
                var session = await _sessionRepository.GetSessionAsync(sessionId, userId);
                return session?.Status == ProgressStatus.Completed;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error checking if session {SessionId} is completed", sessionId);
                throw;
            }
        }

        /// <summary>
        /// تحويل الحقل إلى DTO
        /// </summary>
        private async Task<FieldDto> MapFieldToDto(FieldDto field)
        {
            var dto = new FieldDto
            {
                FieldId = field.FieldId,
                SectionId = field.SectionId,
                FieldCode = field.FieldCode,
                DisplayName = field.DisplayName,
                FieldType = field.FieldType,
                IsRequired = field.IsRequired,
                Prompt = field.Prompt,
                PlaceholderText = field.PlaceholderText,
                HelpText = field.HelpText,
                DefaultValue = field.DefaultValue,
                IsDynamic = false
            };

            // تحليل JSON
            if (!string.IsNullOrEmpty(field.ValidationRules))
            {
                try
                {
                    dto.ValidationRules = field.ValidationRules;
                }
                catch (JsonException ex)
                {
                    _logger.LogWarning(ex, "Error parsing validation rules for field {FieldId}", field.FieldId);
                }
            }

            if (!string.IsNullOrEmpty(field.FieldOptions))
            {
                try
                {
                    dto.FieldOptions = field.FieldOptions;
                }
                catch (JsonException ex)
                {
                    _logger.LogWarning(ex, "Error parsing field options for field {FieldId}", field.FieldId);
                }
            }

            return dto;
        }
    }
}