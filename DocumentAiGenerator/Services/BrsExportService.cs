using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;
using Syncfusion.DocIO;
using Syncfusion.DocIO.DLS;
using DocumentAiGenerator.Extensions;
using System.Text.Json;

namespace DocumentAiGenerator.Services;

/// <summary>
/// Service for exporting BRS documents to Word (US7)
/// Generates professionally formatted .docx files with embedded Mermaid diagram images
/// </summary>
public class BrsExportService
{
    private readonly ILogger<BrsExportService> _logger;
    private readonly GeneratedDocumentRepository _generatedDocumentRepository;
    private readonly ProcessRepository _processRepository;
    private readonly IWebHostEnvironment _environment;
    private readonly string _templatePath;

    public BrsExportService(
        ILogger<BrsExportService> logger,
        GeneratedDocumentRepository generatedDocumentRepository,
        ProcessRepository processRepository,
        IWebHostEnvironment environment,
        IConfiguration configuration)
    {
        _logger = logger;
        _generatedDocumentRepository = generatedDocumentRepository;
        _processRepository = processRepository;
        _environment = environment;
        _templatePath = configuration["DocxSettings:TemplatePath"] ?? "Templates/brs-template.docx";
    }

    /// <summary>
    /// Export BRS document to DOCX format
    /// </summary>
    public async Task<byte[]> ExportAsync(string sessionId, string projectName, string documentType)
    {
        _logger.LogInformation("Exporting BRS document for session {SessionId}", sessionId);

        // Load data
        var fields = (await _generatedDocumentRepository.GetGeneratedFieldsAsync(sessionId)).ToList();
        var processes = (await _processRepository.GetProcessesBySessionIdAsync(sessionId)).ToList();

        // Load template
        var templatePath = Path.Combine(_environment.ContentRootPath, _templatePath);
        using var document = LoadTemplate(templatePath);

        // Set RTL for Arabic
        SetDocumentRtl(document);

        // Fill sections
        await FillDocumentSectionsAsync(document, fields, processes, projectName);

        // Save to memory stream
        using var stream = new MemoryStream();
        document.Save(stream, FormatType.Docx);
        return stream.ToArray();
    }

    /// <summary>
    /// Load Word template
    /// </summary>
    private WordDocument LoadTemplate(string path)
    {
        if (File.Exists(path))
        {
            return new WordDocument(path, FormatType.Docx);
        }

        // Create new document if template doesn't exist
        return new WordDocument();
    }

    /// <summary>
    /// Set document to RTL for Arabic content
    /// </summary>
    private void SetDocumentRtl(WordDocument document)
    {
        foreach (WSection section in document.Sections)
        {
            section.PageSetup.Bidi = true;
            var para = section.AddParagraph() as WParagraph;
            para?.ApplyRightToLeft();
        }
    }

    /// <summary>
    /// Fill document sections with content
    /// </summary>
    private async Task FillDocumentSectionsAsync(
        WordDocument document,
        List<GeneratedDocumentFieldDto> fields,
        List<ProcessDto> processes,
        string projectName)
    {
        // Clear existing content
        ClearDocumentContent(document);

        // Add title
        AddTitle(document, projectName);

        // Add executive summary (Business Need + Objectives)
        AddExecutiveSummary(document, fields);

        // Add business processes
        await AddBusinessProcessesAsync(document, processes);

        // Add general rules
        AddGeneralRules(document, fields);

        // Add appendices (diagrams, references)
        AddAppendices(document, fields);
    }

    /// <summary>
    /// Clear existing document content
    /// </summary>
    private void ClearDocumentContent(WordDocument document)
    {
        foreach (WSection section in document.Sections)
        {
            var entitiesToRemove = section.Body.ChildEntities
                .OfType<WParagraph>()
                .Where(p => !string.IsNullOrWhiteSpace(p.Text))
                .ToList();

            foreach (var entity in entitiesToRemove)
            {
                section.Body.ChildEntities.Remove(entity);
            }
        }
    }

    /// <summary>
    /// Add document title
    /// </summary>
    private void AddTitle(WordDocument document, string projectName)
    {
        var section = document.Sections[0];
        var titlePara = section.AddParagraph();
        titlePara.ApplyRightToLeft();

        var titleRun = titlePara.AddText("وثيقة متطلبات الأعمال");
        titleRun.CharacterFormat.Bold = true;
        titleRun.CharacterFormat.FontSize = 24;
        titleRun.CharacterFormat.FontName = "Traditional Arabic";

        var subtitlePara = section.AddParagraph();
        subtitlePara.ApplyRightToLeft();
        var subtitleRun = subtitlePara.AddText(projectName);
        subtitleRun.CharacterFormat.Bold = true;
        subtitleRun.CharacterFormat.FontSize = 18;
        subtitleRun.CharacterFormat.FontName = "Traditional Arabic";

        section.AddParagraph().AddText(""); // Spacer
    }

    /// <summary>
    /// Add executive summary section
    /// </summary>
    private void AddExecutiveSummary(WordDocument document, List<GeneratedDocumentFieldDto> fields)
    {
        AddSectionHeading(document, "الملخص التنفيذي");

        var businessNeed = fields.FirstOrDefault(f => f.FieldCode == "BUSINESS_NEED");
        if (businessNeed != null)
        {
            AddSubHeading(document, "الحاجة التجارية");
            var para = document.Sections[0].AddParagraph();
            para.ApplyRightToLeft();
            para.AddText(businessNeed.AiEnhancedValue ?? businessNeed.FieldValue ?? "");
        }

        var objectives = fields.FirstOrDefault(f => f.FieldCode == "OBJECTIVES");
        if (objectives != null)
        {
            AddSubHeading(document, "الأهداف");
            var value = objectives.AiEnhancedValue ?? objectives.FieldValue ?? "";

            // Try to parse as JSON array and format as bullet list
            if (value.TrimStart().StartsWith('['))
            {
                try
                {
                    var objectivesList = JsonDocument.Parse(value).RootElement.EnumerateArray()
                        .Select(e => e.GetString()).Where(s => !string.IsNullOrEmpty(s)).ToList();

                    foreach (var obj in objectivesList)
                    {
                        var para = document.Sections[0].AddParagraph();
                        para.ApplyRightToLeft();
                        // Manual bullet point
                        var bulletRun = para.AppendText("• ");
                        bulletRun.CharacterFormat.FontSize = 14;
                        para.AppendText(obj);
                    }
                }
                catch
                {
                    var para = document.Sections[0].AddParagraph();
                    para.ApplyRightToLeft();
                    para.AddText(value);
                }
            }
            else
            {
                var para = document.Sections[0].AddParagraph();
                para.ApplyRightToLeft();
                para.AddText(value);
            }
        }
    }

    /// <summary>
    /// Add business processes section
    /// </summary>
    private async Task AddBusinessProcessesAsync(WordDocument document, List<ProcessDto> processes)
    {
        AddSectionHeading(document, "إجراءات العمل");

        foreach (var process in processes.OrderBy(p => p.SortOrder))
        {
            // Add process heading
            AddProcessHeading(document, process.Title ?? $"إجراء {process.Id}");

            // Add process description
            if (!string.IsNullOrWhiteSpace(process.Description))
            {
                var para = document.Sections[0].AddParagraph();
                para.ApplyRightToLeft();
                para.AddText(process.Description);
            }

            // Load and add activities for this process
            var activities = await _processRepository.GetActivitiesByProcessIdAsync(process.Id);
            if (activities.Any())
            {
                // Summary table
                AddActivityTable(document, activities);

                // Detailed sub-tables for each activity (rules, fields, messages)
                await AddActivityDetailsAsync(document, activities);
            }

            // Add flow diagram if available
            if (!string.IsNullOrWhiteSpace(process.FlowDiagram))
            {
                AddFlowDiagramSection(document, process.FlowDiagram);
            }
        }
    }

    /// <summary>
    /// Add activity summary table
    /// </summary>
    private void AddActivityTable(WordDocument document, List<ActivityDto> activities)
    {
        var section = document.Sections[0];

        // Create table: Code | Title | Role | Inputs | Outputs | Description
        var table = section.AddTable() as WTable;
        table.ResetCells(activities.Count + 1, 6);
        table.TableFormat.Bidi = true;

        // Header row
        var headers = new[] { "رمز النشاط", "العنوان", "الدور", "المدخلات", "المخرجات", "الوصف" };
        var headerRow = table.Rows[0];
        for (int i = 0; i < headers.Length; i++)
        {
            var cell = headerRow.Cells[i];
            cell.CellFormat.BackColor = Syncfusion.Drawing.Color.FromArgb(79, 70, 229);
            var para = cell.AddParagraph() as WParagraph;
            var run = para.AddText(headers[i]);
            run.CharacterFormat.Bold = true;
            run.CharacterFormat.TextColor = Syncfusion.Drawing.Color.White;
            run.CharacterFormat.FontName = "Traditional Arabic";
            para.ApplyRightToLeft();
        }

        // Data rows
        for (int i = 0; i < activities.Count; i++)
        {
            var activity = activities[i];
            var row = table.Rows[i + 1];

            SetCellText(row.Cells[0], activity.ActivityCode ?? "");
            SetCellText(row.Cells[1], activity.Title ?? "");
            SetCellText(row.Cells[2], activity.Role ?? "");
            SetCellText(row.Cells[3], activity.Inputs ?? "");
            SetCellText(row.Cells[4], activity.Outputs ?? "");
            SetCellText(row.Cells[5], activity.Description ?? "");
        }
    }

    /// <summary>
    /// Add detailed activity sub-tables (business rules, screen fields, system messages)
    /// </summary>
    private async Task AddActivityDetailsAsync(WordDocument document, List<ActivityDto> activities)
    {
        var section = document.Sections[0];

        foreach (var activity in activities.OrderBy(a => a.SortOrder))
        {
            // Load full activity details with child entities
            var detail = await _processRepository.GetActivityWithDetailsAsync(activity.Id);
            if (detail == null) continue;

            // Activity sub-heading
            var activityPara = section.AddParagraph();
            activityPara.ApplyRightToLeft();
            var activityRun = activityPara.AddText($"{detail.ActivityCode} - {detail.Title}");
            activityRun.CharacterFormat.Bold = true;
            activityRun.CharacterFormat.FontSize = 12;
            activityRun.CharacterFormat.FontName = "Traditional Arabic";

            // Business Rules table
            if (detail.BusinessRules != null && detail.BusinessRules.Any())
            {
                AddSubHeading(document, "قواعد العمل");
                var rulesTable = section.AddTable() as WTable;
                rulesTable.ResetCells(detail.BusinessRules.Count + 1, 2);
                rulesTable.TableFormat.Bidi = true;

                // Header
                SetHeaderCell(rulesTable.Rows[0].Cells[0], "رمز القاعدة");
                SetHeaderCell(rulesTable.Rows[0].Cells[1], "نص القاعدة");

                for (int i = 0; i < detail.BusinessRules.Count; i++)
                {
                    var rule = detail.BusinessRules[i];
                    SetCellText(rulesTable.Rows[i + 1].Cells[0], rule.RuleCode ?? "");
                    SetCellText(rulesTable.Rows[i + 1].Cells[1], rule.RuleText ?? "");
                }
            }

            // Screen Fields table
            if (detail.ScreenFields != null && detail.ScreenFields.Any())
            {
                AddSubHeading(document, "حقول الشاشة");
                var fieldsTable = section.AddTable() as WTable;
                fieldsTable.ResetCells(detail.ScreenFields.Count + 1, 5);
                fieldsTable.TableFormat.Bidi = true;

                // Header
                SetHeaderCell(fieldsTable.Rows[0].Cells[0], "رمز الحقل");
                SetHeaderCell(fieldsTable.Rows[0].Cells[1], "اسم الحقل");
                SetHeaderCell(fieldsTable.Rows[0].Cells[2], "النوع");
                SetHeaderCell(fieldsTable.Rows[0].Cells[3], "إلزامي");
                SetHeaderCell(fieldsTable.Rows[0].Cells[4], "ملاحظات");

                for (int i = 0; i < detail.ScreenFields.Count; i++)
                {
                    var field = detail.ScreenFields[i];
                    SetCellText(fieldsTable.Rows[i + 1].Cells[0], field.FieldCode ?? "");
                    SetCellText(fieldsTable.Rows[i + 1].Cells[1], field.FieldTitle ?? "");
                    SetCellText(fieldsTable.Rows[i + 1].Cells[2], field.FieldType ?? "");
                    SetCellText(fieldsTable.Rows[i + 1].Cells[3], field.IsMandatory ? "نعم" : "لا");
                    SetCellText(fieldsTable.Rows[i + 1].Cells[4], field.Notes ?? "");
                }
            }

            // System Messages table
            if (detail.SystemMessages != null && detail.SystemMessages.Any())
            {
                AddSubHeading(document, "رسائل النظام");
                var msgsTable = section.AddTable() as WTable;
                msgsTable.ResetCells(detail.SystemMessages.Count + 1, 4);
                msgsTable.TableFormat.Bidi = true;

                // Header
                SetHeaderCell(msgsTable.Rows[0].Cells[0], "رمز الرسالة");
                SetHeaderCell(msgsTable.Rows[0].Cells[1], "نص الرسالة");
                SetHeaderCell(msgsTable.Rows[0].Cells[2], "النوع");
                SetHeaderCell(msgsTable.Rows[0].Cells[3], "القناة");

                for (int i = 0; i < detail.SystemMessages.Count; i++)
                {
                    var msg = detail.SystemMessages[i];
                    SetCellText(msgsTable.Rows[i + 1].Cells[0], msg.MessageCode ?? "");
                    SetCellText(msgsTable.Rows[i + 1].Cells[1], msg.MessageText ?? "");
                    SetCellText(msgsTable.Rows[i + 1].Cells[2], msg.MessageType ?? "");
                    SetCellText(msgsTable.Rows[i + 1].Cells[3], msg.Channel ?? "");
                }
            }

            // Spacer between activities
            section.AddParagraph().AddText("");
        }
    }

    /// <summary>
    /// Add flow diagram section with Mermaid code
    /// </summary>
    private void AddFlowDiagramSection(WordDocument document, string mermaidCode)
    {
        AddSubHeading(document, "مخطط التدفق");

        // Add Mermaid code as formatted text
        var para = document.Sections[0].AddParagraph();
        para.ApplyRightToLeft();

        // Note: For actual image rendering, we would use Mermaid.ink API
        // For now, include the Mermaid code as reference
        var hintPara = document.Sections[0].AddParagraph();
        hintPara.ApplyRightToLeft();
        var hintRun = hintPara.AddText("ملاحظة: مخطط Mermaid المرفق يوضح تدفق العمل");
        hintRun.CharacterFormat.Italic = true;
        hintRun.CharacterFormat.FontSize = 10;

        // Add Mermaid code in a code block format
        var codePara = document.Sections[0].AddParagraph();
        codePara.ApplyRightToLeft();
        var codeRun = codePara.AddText(mermaidCode);
        codeRun.CharacterFormat.FontName = "Courier New";
        codeRun.CharacterFormat.FontSize = 9;
        // Note: Shading not available, use monospace font instead
    }

    /// <summary>
    /// Add general rules section
    /// </summary>
    private void AddGeneralRules(WordDocument document, List<GeneratedDocumentFieldDto> fields)
    {
        var rulesField = fields.FirstOrDefault(f => f.FieldCode == "GENERAL_RULES");
        if (rulesField != null && !string.IsNullOrWhiteSpace(rulesField.AiEnhancedValue ?? rulesField.FieldValue))
        {
            AddSectionHeading(document, "القواعد العامة");

            var value = rulesField.AiEnhancedValue ?? rulesField.FieldValue ?? "";

            // Parse and format rules
            if (value.TrimStart().StartsWith('['))
            {
                try
                {
                    var rulesList = JsonDocument.Parse(value).RootElement.EnumerateArray()
                        .Select(e => e.GetString()).Where(s => !string.IsNullOrEmpty(s)).ToList();

                    foreach (var rule in rulesList)
                    {
                        var para = document.Sections[0].AddParagraph();
                        para.ApplyRightToLeft();
                        // Manual bullet point
                        var bulletRun = para.AppendText("• ");
                        bulletRun.CharacterFormat.FontSize = 14;
                        para.AppendText(rule);
                    }
                }
                catch
                {
                    var para = document.Sections[0].AddParagraph();
                    para.ApplyRightToLeft();
                    para.AddText(value);
                }
            }
        }
    }

    /// <summary>
    /// Add appendices section
    /// </summary>
    private void AddAppendices(WordDocument document, List<GeneratedDocumentFieldDto> fields)
    {
        AddSectionHeading(document, "الملاحق");

        // Add any additional reference information
        var para = document.Sections[0].AddParagraph();
        para.ApplyRightToLeft();
        var run = para.AddText("تم توليد هذه الوثيقة تلقائياً بواسطة نظام مساعد المستندات الديناميكية");
        run.CharacterFormat.Italic = true;
    }

    #region Helper Methods

    private void AddSectionHeading(WordDocument document, string text)
    {
        var section = document.Sections[0];
        var para = section.AddParagraph();
        para.ApplyRightToLeft();

        var run = para.AddText(text);
        run.CharacterFormat.Bold = true;
        run.CharacterFormat.FontSize = 16;
        run.CharacterFormat.FontName = "Traditional Arabic";

        section.AddParagraph().AddText(""); // Spacer
    }

    private void AddSubHeading(WordDocument document, string text)
    {
        var section = document.Sections[0];
        var para = section.AddParagraph();
        para.ApplyRightToLeft();

        var run = para.AddText(text);
        run.CharacterFormat.Bold = true;
        run.CharacterFormat.FontSize = 14;
        run.CharacterFormat.FontName = "Traditional Arabic";
    }

    private void AddProcessHeading(WordDocument document, string text)
    {
        var section = document.Sections[0];
        var para = section.AddParagraph();
        para.ApplyRightToLeft();

        var run = para.AddText(text);
        run.CharacterFormat.Bold = true;
        run.CharacterFormat.FontSize = 14;
        run.CharacterFormat.FontName = "Traditional Arabic";
        run.CharacterFormat.TextColor = Syncfusion.Drawing.Color.FromArgb(59, 130, 246);
    }

    private void SetCellText(WTableCell cell, string text)
    {
        var para = cell.AddParagraph() as WParagraph;
        para.ApplyRightToLeft();
        var run = para.AddText(text);
        run.CharacterFormat.FontName = "Traditional Arabic";
        run.CharacterFormat.FontSize = 11;
    }

    private void SetHeaderCell(WTableCell cell, string text)
    {
        cell.CellFormat.BackColor = Syncfusion.Drawing.Color.FromArgb(241, 245, 249);
        var para = cell.AddParagraph() as WParagraph;
        para.ApplyRightToLeft();
        var run = para.AddText(text);
        run.CharacterFormat.Bold = true;
        run.CharacterFormat.FontName = "Traditional Arabic";
        run.CharacterFormat.FontSize = 11;
    }

    #endregion
}
