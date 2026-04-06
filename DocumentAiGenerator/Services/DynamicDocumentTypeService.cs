using System.Text.Json;
using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;
using static System.Collections.Specialized.BitVector32;

namespace DocumentAiGenerator.Services
{
    public class DynamicTemplateService
    {
        private readonly ILogger<DynamicTemplateService> _logger;
        private readonly TemplateRepository _templateRepository;
        private readonly DynamicFieldsRepository _dynamicFieldsRepository; 

        public DynamicTemplateService(
            ILogger<DynamicTemplateService> logger,
            TemplateRepository templateRepository,
            DynamicFieldsRepository dynamicFieldsRepository
            )
        {
            _logger = logger;
            _templateRepository = templateRepository;
            _dynamicFieldsRepository = dynamicFieldsRepository;
        }

        // Document Types
        public async Task<List<TemplateDto>> GetActiveTemplatesAsync()
        {
            try
            {
                return await _templateRepository.GetActiveTemplatesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving active document types");
                throw;
            }
        }

        public async Task<Template> GetTemplateAsync(int id)
        {
            try
            {
                return await _templateRepository.GetTemplateAsync(id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving document type {TemplateId}", id);
                throw;
            }
        }

        // Sections
        public async Task<List<SectionDto>> GetSectionsByTemplateAsync(int templateId)
        {
            try
            {
                return await _templateRepository.GetSectionsByTemplateAsync(templateId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving sections for document type {TemplateId}", templateId);
                throw;
            }
        }

        public async Task<Models.Section> GetSectionAsync(int id)
        {
            try
            {
                return await _templateRepository.GetSectionAsync(id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving section {SectionId}", id);
                throw;
            }
        }

        public async Task<Models.Section> GetSectionWithFieldsAsync(int id)
        {
            try
            {
                return await _templateRepository.GetSectionWithFieldsAsync(id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving section with fields {SectionId}", id);
                throw;
            }
        }

        // Fields
        public async Task<List<FieldDto>> GetFieldsAsync(int sectionId)
        {
            try
            {
                return await _templateRepository.GetFieldsAsync(sectionId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving fields for section {SectionId}", sectionId);
                throw;
            }
        }

        public async Task<FieldDto> GetFieldAsync(int fieldId, bool isDynamic) {

            try
            {
                return await _templateRepository.GetFieldAsync(fieldId, isDynamic);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving section field {FieldId}", fieldId);
                throw;
            }
        }
        // Validation
        public async Task<ValidationResult> ValidateFieldValueAsync(FieldDto fieldDto, object value, bool isInDynamicFieldsMode)
        {
            try
            {
                
                if (fieldDto == null)
                {
                    return new ValidationResult { IsValid = false, ErrorMessage = "Field not found" };
                }

                return ValidateFieldValue(fieldDto, value);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error validating field value for field {FieldId}", fieldDto.ParentFieldId);
                throw;
            }
        }

        private ValidationResult ValidateFieldValue(FieldDto fieldDto, object value)
        {
            var result = new ValidationResult { IsValid = true };

            // Check required fields
            if (fieldDto.IsRequired && (value == null || string.IsNullOrWhiteSpace(value.ToString())))
            {
                result.IsValid = false;
                result.ErrorMessage = "هذا الحقل مطلوب";
                return result;
            }

            // Parse validation rules
            if (!string.IsNullOrEmpty(fieldDto.ValidationRules))
            {
                try
                {
                    var rules = JsonSerializer.Deserialize<Dictionary<string, object>>(fieldDto.ValidationRules);
                    result = ValidateAgainstRules(fieldDto, value, rules);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Error parsing validation rules for field {FieldId}", fieldDto.FieldId);
                }
            }

            return result;
        }

        private ValidationResult ValidateAgainstRules(FieldDto field, object value, Dictionary<string, object> rules)
        {
            var result = new ValidationResult { IsValid = true };
            var stringValue = value?.ToString() ?? string.Empty;

            foreach (var rule in rules)
            {
                switch (rule.Key.ToLower())
                {
                    case "minlength":
                        if (int.TryParse(rule.Value.ToString(), out int minLength) && stringValue.Length < minLength)
                        {
                            result.IsValid = false;
                            result.ErrorMessage = $"يجب أن يحتوي النص على {minLength} أحرف على الأقل";
                            return result;
                        }
                        break;

                    case "maxlength":
                        if (int.TryParse(rule.Value.ToString(), out int maxLength) && stringValue.Length > maxLength)
                        {
                            result.IsValid = false;
                            result.ErrorMessage = $"يجب أن لا يزيد النص عن {maxLength} حرف";
                            return result;
                        }
                        break;

                    case "pattern":
                        if (!System.Text.RegularExpressions.Regex.IsMatch(stringValue, rule.Value.ToString()))
                        {
                            result.IsValid = false;
                            result.ErrorMessage = "تنسيق البيانات غير صحيح";
                            return result;
                        }
                        break;

                    case "minitems":
                        if ((FieldTypes)field.FieldType == FieldTypes.List && value is string listValue)
                        {
                            var items = listValue.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                            if (int.TryParse(rule.Value.ToString(), out int minItems) && items.Length < minItems)
                            {
                                result.IsValid = false;
                                result.ErrorMessage = $"يجب إدخال {minItems} عناصر على الأقل";
                                return result;
                            }
                        }
                        break;

                    case "maxitems":
                        if ((FieldTypes)field.FieldType == FieldTypes.List && value is string listValue2)
                        {
                            var items = listValue2.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                            if (int.TryParse(rule.Value.ToString(), out int maxItems) && items.Length > maxItems)
                            {
                                result.IsValid = false;
                                result.ErrorMessage = $"يجب أن لا يزيد عدد العناصر عن {maxItems}";
                                return result;
                            }
                        }
                        break;
                }
            }

            return result;
        }

      

        

       
    }

    public class ValidationResult
    {
        public bool IsValid { get; set; }
        public string ErrorMessage { get; set; } = string.Empty;
    }
}
