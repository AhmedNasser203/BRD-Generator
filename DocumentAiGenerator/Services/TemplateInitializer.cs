using DocumentAiGenerator.Models;
using Microsoft.Extensions.Options;
using Syncfusion.DocIO;
using Syncfusion.DocIO.DLS;

namespace DocumentAiGenerator.Services;

/// <summary>
/// Generates the BRS DOCX template file at startup if it doesn't exist (T034).
/// The template provides: cover page with placeholders, revision history, TOC,
/// pre-styled headings, professional table styles, RTL formatting, and headers/footers.
/// </summary>
public class TemplateInitializer : IHostedService
{
    private readonly IWebHostEnvironment _environment;
    private readonly DocxSettings _settings;
    private readonly ILogger<TemplateInitializer> _logger;

    public TemplateInitializer(
        IWebHostEnvironment environment,
        IOptions<DocxSettings> settings,
        ILogger<TemplateInitializer> logger)
    {
        _environment = environment;
        _settings = settings.Value;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        var templatePath = Path.Combine(_environment.ContentRootPath, _settings.TemplatePath);

        if (File.Exists(templatePath))
        {
            _logger.LogInformation("BRS template already exists at {Path}", templatePath);
            return Task.CompletedTask;
        }

        _logger.LogInformation("Generating BRS template at {Path}", templatePath);

        // Ensure directory exists
        var dir = Path.GetDirectoryName(templatePath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        using var document = CreateBrsTemplate();
        using var stream = File.Create(templatePath);
        document.Save(stream, FormatType.Docx);

        _logger.LogInformation("BRS template generated successfully");
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private static WordDocument CreateBrsTemplate()
    {
        var document = new WordDocument();

        // ═══════════════════════════════════════════════════
        // COVER PAGE SECTION
        // ═══════════════════════════════════════════════════
        var coverSection = document.AddSection() as WSection;
        coverSection!.PageSetup.PageSize = new Syncfusion.Drawing.SizeF(595.2f, 841.9f); // A4
        coverSection.PageSetup.Margins.All = 72f; // 1 inch

        // Spacer
        AddSpacerParagraphs(coverSection, 6);

        // Title
        var titlePara = coverSection.AddParagraph() as WParagraph;
        titlePara!.ParagraphFormat.HorizontalAlignment = HorizontalAlignment.Center;
        titlePara.ParagraphFormat.Bidi = true;
        var titleRun = titlePara.AppendText("{{ProjectName}}");
        titleRun.CharacterFormat.FontSize = 28f;
        titleRun.CharacterFormat.Bold = true;
        titleRun.CharacterFormat.FontName = "Cairo";
        titleRun.CharacterFormat.TextColor = Syncfusion.Drawing.Color.FromArgb(33, 37, 41);

        // Subtitle
        var subtitlePara = coverSection.AddParagraph() as WParagraph;
        subtitlePara!.ParagraphFormat.HorizontalAlignment = HorizontalAlignment.Center;
        subtitlePara.ParagraphFormat.Bidi = true;
        subtitlePara.ParagraphFormat.BeforeSpacing = 12f;
        var subtitleRun = subtitlePara.AppendText("وثيقة متطلبات الأعمال (BRS)");
        subtitleRun.CharacterFormat.FontSize = 18f;
        subtitleRun.CharacterFormat.FontName = "Cairo";
        subtitleRun.CharacterFormat.TextColor = Syncfusion.Drawing.Color.FromArgb(108, 117, 125);

        // Divider line
        var dividerPara = coverSection.AddParagraph() as WParagraph;
        dividerPara!.ParagraphFormat.HorizontalAlignment = HorizontalAlignment.Center;
        dividerPara.ParagraphFormat.BeforeSpacing = 24f;
        dividerPara.ParagraphFormat.AfterSpacing = 24f;
        dividerPara.ParagraphFormat.Borders.Bottom.BorderType = Syncfusion.DocIO.DLS.BorderStyle.Single;
        dividerPara.ParagraphFormat.Borders.Bottom.LineWidth = 1.5f;
        dividerPara.ParagraphFormat.Borders.Bottom.Color = Syncfusion.Drawing.Color.FromArgb(13, 110, 253);

        // Metadata table
        var metaTable = coverSection.AddTable() as WTable;
        metaTable!.ResetCells(3, 2);
        metaTable.TableFormat.Bidi = true;
        metaTable.TableFormat.Borders.BorderType = Syncfusion.DocIO.DLS.BorderStyle.None;
        metaTable.TableFormat.HorizontalAlignment = RowAlignment.Center;

        SetMetaCell(metaTable.Rows[0].Cells[0], "التاريخ:");
        SetMetaCell(metaTable.Rows[0].Cells[1], "{{Date}}");
        SetMetaCell(metaTable.Rows[1].Cells[0], "الإصدار:");
        SetMetaCell(metaTable.Rows[1].Cells[1], "{{Version}}");
        SetMetaCell(metaTable.Rows[2].Cells[0], "الحالة:");
        SetMetaCell(metaTable.Rows[2].Cells[1], "مسودة");

        // ═══════════════════════════════════════════════════
        // REVISION HISTORY PAGE
        // ═══════════════════════════════════════════════════
        var revSection = document.AddSection() as WSection;
        revSection!.PageSetup.PageSize = new Syncfusion.Drawing.SizeF(595.2f, 841.9f);
        revSection.PageSetup.Margins.All = 72f;

        var revHeading = revSection.AddParagraph() as WParagraph;
        revHeading!.ApplyStyle(BuiltinStyle.Heading1);
        revHeading.ParagraphFormat.Bidi = true;
        revHeading.AppendText("سجل التعديلات");

        var revTable = revSection.AddTable() as WTable;
        revTable!.ResetCells(2, 4);
        revTable.TableFormat.Bidi = true;
        ApplyBrsTableStyle(revTable);

        SetHeaderCell(revTable.Rows[0].Cells[0], "الإصدار");
        SetHeaderCell(revTable.Rows[0].Cells[1], "التاريخ");
        SetHeaderCell(revTable.Rows[0].Cells[2], "التعديلات");
        SetHeaderCell(revTable.Rows[0].Cells[3], "المعدّل");

        SetBodyCell(revTable.Rows[1].Cells[0], "1.0");
        SetBodyCell(revTable.Rows[1].Cells[1], "{{Date}}");
        SetBodyCell(revTable.Rows[1].Cells[2], "الإصدار الأولي");
        SetBodyCell(revTable.Rows[1].Cells[3], "محلل الأعمال");

        // ═══════════════════════════════════════════════════
        // TABLE OF CONTENTS SECTION
        // ═══════════════════════════════════════════════════
        var tocSection = document.AddSection() as WSection;
        tocSection!.PageSetup.PageSize = new Syncfusion.Drawing.SizeF(595.2f, 841.9f);
        tocSection.PageSetup.Margins.All = 72f;

        var tocHeading = tocSection.AddParagraph() as WParagraph;
        tocHeading!.ApplyStyle(BuiltinStyle.Heading1);
        tocHeading.ParagraphFormat.Bidi = true;
        tocHeading.AppendText("فهرس المحتويات");

        var tocField = tocSection.AddParagraph() as WParagraph;
        tocField!.AppendTOC(1, 3);

        // ═══════════════════════════════════════════════════
        // BODY SECTION (content will be injected here)
        // ═══════════════════════════════════════════════════
        var bodySection = document.AddSection() as WSection;
        bodySection!.PageSetup.PageSize = new Syncfusion.Drawing.SizeF(595.2f, 841.9f);
        bodySection.PageSetup.Margins.All = 72f;

        // Customize built-in heading styles for Arabic
        ConfigureHeadingStyle(document, BuiltinStyle.Heading1, 16f, true);
        ConfigureHeadingStyle(document, BuiltinStyle.Heading2, 14f, true);
        ConfigureHeadingStyle(document, BuiltinStyle.Heading3, 12f, false);

        // ═══════════════════════════════════════════════════
        // HEADERS AND FOOTERS
        // ═══════════════════════════════════════════════════

        // Apply to body section (will propagate)
        AddBrsHeaderFooter(bodySection);
        AddBrsHeaderFooter(revSection);
        AddBrsHeaderFooter(tocSection);

        return document;
    }

    private static void ConfigureHeadingStyle(WordDocument document, BuiltinStyle style, float fontSize, bool bold)
    {
        var wStyle = document.Styles.FindByName(style.ToString());
        if (wStyle is WParagraphStyle pStyle)
        {
            pStyle.CharacterFormat.FontName = "Cairo";
            pStyle.CharacterFormat.FontNameBidi = "Cairo";
            pStyle.CharacterFormat.FontSize = fontSize;
            pStyle.CharacterFormat.FontSizeBidi = fontSize;
            pStyle.CharacterFormat.Bold = bold;
            pStyle.CharacterFormat.TextColor = Syncfusion.Drawing.Color.FromArgb(33, 37, 41);
            pStyle.ParagraphFormat.BeforeSpacing = 12f;
            pStyle.ParagraphFormat.AfterSpacing = 6f;
        }
    }

    private static void AddBrsHeaderFooter(WSection section)
    {
        // Header
        var header = section.HeadersFooters.Header;
        var headerPara = header.AddParagraph() as WParagraph;
        if (headerPara != null)
        {
            headerPara.ParagraphFormat.Bidi = true;
            headerPara.ParagraphFormat.HorizontalAlignment = HorizontalAlignment.Center;
            headerPara.ParagraphFormat.Borders.Bottom.BorderType = Syncfusion.DocIO.DLS.BorderStyle.Single;
            headerPara.ParagraphFormat.Borders.Bottom.LineWidth = 0.5f;
            headerPara.ParagraphFormat.Borders.Bottom.Space = 4f;
            var run = headerPara.AppendText("وثيقة متطلبات الأعمال (BRS) — {{ProjectName}}");
            run.CharacterFormat.FontName = "Cairo";
            run.CharacterFormat.FontSize = 9f;
            run.CharacterFormat.TextColor = Syncfusion.Drawing.Color.FromArgb(108, 117, 125);
        }

        // Footer with page numbers
        var footer = section.HeadersFooters.Footer;
        var footerPara = footer.AddParagraph() as WParagraph;
        if (footerPara != null)
        {
            footerPara.ParagraphFormat.Bidi = true;
            footerPara.ParagraphFormat.HorizontalAlignment = HorizontalAlignment.Center;
            footerPara.ParagraphFormat.Borders.Top.BorderType = Syncfusion.DocIO.DLS.BorderStyle.Single;
            footerPara.ParagraphFormat.Borders.Top.LineWidth = 0.5f;
            footerPara.ParagraphFormat.Borders.Top.Space = 4f;
            var pageRun = footerPara.AppendText("صفحة ");
            pageRun.CharacterFormat.FontName = "Cairo";
            pageRun.CharacterFormat.FontSize = 9f;
            footerPara.AppendField("PAGE", FieldType.FieldPage);
            var ofRun = footerPara.AppendText(" من ");
            ofRun.CharacterFormat.FontName = "Cairo";
            ofRun.CharacterFormat.FontSize = 9f;
            footerPara.AppendField("NUMPAGES", FieldType.FieldNumPages);
        }
    }

    private static void ApplyBrsTableStyle(WTable table)
    {
        table.TableFormat.Borders.BorderType = Syncfusion.DocIO.DLS.BorderStyle.Single;
        table.TableFormat.Borders.LineWidth = 0.5f;
        table.TableFormat.Borders.Color = Syncfusion.Drawing.Color.FromArgb(206, 212, 218);
        table.TableFormat.IsAutoResized = true;
        table.TableFormat.Paddings.All = 4f;
    }

    private static void SetHeaderCell(WTableCell cell, string text)
    {
        cell.CellFormat.BackColor = Syncfusion.Drawing.Color.FromArgb(13, 110, 253);
        cell.CellFormat.Paddings.All = 6f;
        var para = cell.AddParagraph() as WParagraph;
        para!.ParagraphFormat.Bidi = true;
        para.ParagraphFormat.HorizontalAlignment = HorizontalAlignment.Center;
        var run = para.AppendText(text);
        run.CharacterFormat.Bold = true;
        run.CharacterFormat.FontName = "Cairo";
        run.CharacterFormat.FontSize = 10f;
        run.CharacterFormat.TextColor = Syncfusion.Drawing.Color.White;
    }

    private static void SetBodyCell(WTableCell cell, string text)
    {
        cell.CellFormat.Paddings.All = 4f;
        var para = cell.AddParagraph() as WParagraph;
        para!.ParagraphFormat.Bidi = true;
        para.ParagraphFormat.HorizontalAlignment = HorizontalAlignment.Center;
        var run = para.AppendText(text);
        run.CharacterFormat.FontName = "Cairo";
        run.CharacterFormat.FontSize = 10f;
    }

    private static void SetMetaCell(WTableCell cell, string text)
    {
        cell.CellFormat.Paddings.All = 6f;
        cell.Width = 150f;
        var para = cell.AddParagraph() as WParagraph;
        para!.ParagraphFormat.Bidi = true;
        para.ParagraphFormat.HorizontalAlignment = HorizontalAlignment.Center;
        var run = para.AppendText(text);
        run.CharacterFormat.FontName = "Cairo";
        run.CharacterFormat.FontSize = 12f;
    }

    private static void AddSpacerParagraphs(WSection section, int count)
    {
        for (int i = 0; i < count; i++)
        {
            var para = section.AddParagraph() as WParagraph;
            para!.AppendText(" ");
        }
    }
}
