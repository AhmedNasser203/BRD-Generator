using Microsoft.AspNetCore.Authorization;
using System.Xml.Linq;
using Microsoft.AspNetCore.Mvc;
using DocumentAiGenerator.Services;
using DocumentAiGenerator.Repositories;
using DocumentAiGenerator.Models;

namespace DocumentAiGenerator.Controllers
{
    [ApiController]
    [Route("api/admin/sections")]
    [Authorize(Roles = "Admin")] // يجب أن يكون المستخدم مشرف
    public class TemplateManagementController : ControllerBase
    {
        private readonly DynamicTemplateService _templateService;
        private readonly TemplateRepository _templateRepository;
        private readonly ILogger<TemplateManagementController> _logger;

        public TemplateManagementController(
            DynamicTemplateService templateService,
            TemplateRepository templateRepository,
            ILogger<TemplateManagementController> logger)
        {
            _templateService = templateService;
            _templateRepository = templateRepository;
            _logger = logger;
        }

        // Document Types Management
        [HttpGet("document-types")]
        public async Task<ActionResult<List<TemplateDto>>> GetAllTemplates()
        {
            try
            {
                var templates = await _templateService.GetActiveTemplatesAsync();
                return Ok(templates);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving document types for admin");
                return StatusCode(500, new { error = "خطأ في جلب أنواع الوثائق" });
            }
        }

    

        // Sections Management
        [HttpGet("document-types/{templateId}/sections")]
        public async Task<ActionResult<List<SectionDto>>> GetSectionsForManagement(int templateId)
        {
            try
            {
                var sections = await _templateService.GetSectionsByTemplateAsync(templateId);
                return Ok(sections);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving sections for management");
                return StatusCode(500, new { error = "خطأ في جلب القوالب" });
            }
        }

        

       



        // Section Preview
        [HttpPost("sections/preview")]
        public async Task<ActionResult> PreviewSection([FromBody] PreviewSectionRequest request)
        {
            try
            {
                // يمكن إضافة منطق لمعاينة القالب مع بيانات تجريبية
                return Ok(new { message = "ميزة المعاينة قيد التطوير" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error previewing section");
                return StatusCode(500, new { error = "خطأ في معاينة القالب" });
            }
        }
    }

    public class PreviewSectionRequest
    {
        public int SectionId { get; set; }
        public Dictionary<string, object> SampleData { get; set; } = new();
    }
}

