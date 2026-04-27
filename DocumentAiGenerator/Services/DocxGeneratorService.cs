using System.Text.Json;
using System.Text.RegularExpressions;
using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.Extensions.Options;

namespace DocumentAiGenerator.Services
{
    public class DocxGeneratorService : IDocxGeneratorService
    {
        private readonly GeneratedDocumentRepository _documentRepository;
        private readonly ProcessRepository _processRepository;
        private readonly UseCaseRepository _useCaseRepository;
        private readonly IWebHostEnvironment _environment;
        private readonly DocxSettings _settings;
        private readonly ILogger<DocxGeneratorService> _logger;

        // Arabic-friendly fonts — match reference BRS (Segoe UI for headings, Arial for body/tables)
        private const string ArabicFont = "Arial";
        private const string HeadingFont = "Segoe UI";
        private const string MonoFont = "Courier New";

        // Colours extracted from the reference BRS document
        private const string ColorHeading1    = "222A35";  // dark navy  (reference Heading1)
        private const string ColorHeading2    = "C69214";  // gold/amber (reference Heading2)
        private const string ColorHeader      = "4472C4";  // blue       (reference LightList-Accent11 table header)
        private const string ColorHeaderText  = "FFFFFF";  // white text on header rows
        private const string ColorBorder      = "CBD5E1";  // slate-300 borders
        private const string ColorSubheadBg   = "F1F5F9";  // slate-50  label cell background

        public DocxGeneratorService(
            GeneratedDocumentRepository documentRepository,
            ProcessRepository processRepository,
            UseCaseRepository useCaseRepository,
            IWebHostEnvironment environment,
            IOptions<DocxSettings> settings,
            ILogger<DocxGeneratorService> logger)
        {
            _documentRepository = documentRepository;
            _processRepository = processRepository;
            _useCaseRepository = useCaseRepository;
            _environment = environment;
            _settings = settings.Value;
            _logger = logger;
        }

        // ── Public entry points ────────────────────────────────────────────────

        public async Task<byte[]> GenerateDocxAsync(string sessionId, DocxGenerationOptions options)
        {
            _logger.LogInformation("Generating DOCX (OpenXml) for session {SessionId}", sessionId);

            var allFields = (await _documentRepository.GetGeneratedFieldsAsync(sessionId)).ToList();
            var fields = allFields
                .Where(f => !string.IsNullOrWhiteSpace(f.DisplayName))
                .Where(f => !string.IsNullOrWhiteSpace(f.AiEnhancedValue ?? f.FieldValue))
                .ToList();

            // Check whether structured processes / use cases exist for this session
            var processes = await _processRepository.GetProcessesBySessionIdAsync(sessionId);
            bool hasStructuredProcesses = processes.Count > 0;

            List<UseCaseDetailDto> useCases = new();
            try
            {
                var ucSummaries = await _useCaseRepository.GetUseCasesBySessionIdAsync(sessionId);
                foreach (var u in ucSummaries)
                {
                    var detail = await _useCaseRepository.GetUseCaseByIdAsync(u.Id);
                    if (detail != null) useCases.Add(detail);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Use cases not available for session {SessionId}; skipping UC section", sessionId);
            }

            var doc = await _documentRepository.GetDocumentBySessionIdAsync(sessionId);
            var projectName = doc?.Title ?? sessionId;

            using var stream = new MemoryStream();
            using (var wordDoc = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document, true))
            {
                var mainPart = wordDoc.AddMainDocumentPart();
                AddStyles(mainPart);
                AddDocumentSettings(mainPart);

                var body = new Body();
                mainPart.Document = new Document(body);

                BuildCoverPage(body, projectName, fields);
                // Page break separates cover from body
                body.AppendChild(PageBreakPara());

                // Section ordering follows the reference BRS:
                //   intro/main sections → use cases → processes → appendix sections (e.g. system messages catalog)
                var (introFields, appendixFields) = SplitSectionsForRendering(fields);
                int nextSectionNum = BuildSections(body, introFields, hasStructuredProcesses);
                if (useCases.Count > 0)
                    BuildUseCaseSections(body, useCases);
                if (hasStructuredProcesses)
                    await BuildProcessSectionsAsync(body, processes, nextSectionNum);
                if (appendixFields.Count > 0)
                    BuildSections(body, appendixFields, hasStructuredProcesses);
                BuildPageSetup(body);

                // Header / Footer
                AddHeaderFooter(mainPart, projectName);

                // Document core properties
                SetDocumentProperties(wordDoc, projectName);

                mainPart.Document.Save();
            }

            return stream.ToArray();
        }

        // PDF without Syncfusion: return the DOCX bytes (caller can convert separately)
        public async Task<byte[]> GeneratePdfAsync(string sessionId, DocxGenerationOptions options)
        {
            _logger.LogWarning("PDF export falls back to DOCX (Syncfusion removed). Returning DOCX.");
            return await GenerateDocxAsync(sessionId, options);
        }

        // ── Cover page ────────────────────────────────────────────────────────

        private void BuildCoverPage(Body body, string projectName, List<GeneratedDocumentFieldDto> fields)
        {
            // ── Main title ──────────────────────────────────────────────────────
            body.AppendChild(RtlHeading(projectName, "36", bold: true));
            body.AppendChild(RtlHeading("وثيقة متطلبات الأعمال (BRS)", "24", bold: false));
            body.AppendChild(EmptyPara());

            // ── Document meta (version/date/status) ─────────────────────────────
            AppendTable(body,
                new[] { "الإصدار", "التاريخ", "الحالة", "ملاحظات" },
                new List<string[]>
                {
                    new[] { "1.0", DateTime.Now.ToString("yyyy-MM-dd"), "مسودة", "" }
                });
            body.AppendChild(EmptyPara());

            // ── BASIC_INFO tables on cover (change log, review list, approval) ──
            RenderBasicInfoTables(body, fields);
        }

        // Column headers for the standard cover-page tables (matches reference BRS)
        private static readonly Dictionary<string, string[]> CoverTableHeaders =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["CHANGE_LOG"]    = new[] { "النسخة", "تم التحليل بواسطة", "تاريخ التسليم", "الحالة", "ملاحظات" },
                ["REVIEW_LIST"]   = new[] { "الاسم", "التاريخ", "التوقيع", "ملاحظات" },
                ["APPROVAL_LIST"] = new[] { "الاسم", "التاريخ", "التوقيع", "ملاحظات" },
            };

        private static void RenderBasicInfoTables(Body body, List<GeneratedDocumentFieldDto> fields)
        {
            var basicFields = new[] { "CHANGE_LOG", "REVIEW_LIST", "APPROVAL_LIST" };
            foreach (var code in basicFields)
            {
                var f = fields.FirstOrDefault(x =>
                    string.Equals(x.FieldCode, code, StringComparison.OrdinalIgnoreCase));
                if (f == null) continue;
                var value = f.AiEnhancedValue ?? f.FieldValue ?? "";
                if (string.IsNullOrWhiteSpace(value)) continue;

                body.AppendChild(RtlHeading2(f.DisplayName));

                // If value is plain JSON / text, try to render as table with reference headers
                if (CoverTableHeaders.TryGetValue(code, out var headers) && !IsMarkdownTable(value) && !IsJsonArray(value))
                {
                    // Emit an empty table scaffold so the user can fill it in Word
                    AppendTable(body, headers, new List<string[]> { new string[headers.Length] });
                }
                else
                {
                    AppendStructuredContent(body, value, f.FieldCode);
                }
                body.AppendChild(EmptyPara());
            }
        }

        // ── Sections ──────────────────────────────────────────────────────────

        private static readonly HashSet<string> CoverFieldCodes =
            new(StringComparer.OrdinalIgnoreCase) { "PROJECT_TITLE", "CHANGE_LOG", "REVIEW_LIST", "APPROVAL_LIST" };

        // Returns the next available section number (so processes can continue the sequence)
        // Split dynamic sections into (intro, appendix). Appendix sections are those whose name
        // suggests they belong AFTER use cases / processes (e.g. system messages catalog, reports
        // appendices). Everything else is rendered up-front before use cases.
        private static readonly string[] AppendixSectionMarkers = new[]
        {
            "رسائل النظام", "رسائل", "كتالوج الرسائل", "ملاحق", "ملحق",
            "system messages", "messages catalog", "appendix", "appendices"
        };

        private static (List<GeneratedDocumentFieldDto> intro, List<GeneratedDocumentFieldDto> appendix)
            SplitSectionsForRendering(List<GeneratedDocumentFieldDto> fields)
        {
            var intro = new List<GeneratedDocumentFieldDto>();
            var appendix = new List<GeneratedDocumentFieldDto>();
            foreach (var f in fields)
            {
                var name = (f.SectionName ?? "").Trim();
                bool isAppendix = AppendixSectionMarkers.Any(marker =>
                    name.Contains(marker, StringComparison.OrdinalIgnoreCase));
                (isAppendix ? appendix : intro).Add(f);
            }
            return (intro, appendix);
        }

        private static int BuildSections(Body body, List<GeneratedDocumentFieldDto> fields, bool hasStructuredProcesses = false)
        {
            var sectionGroups = fields
                .Where(f => !CoverFieldCodes.Contains(f.FieldCode ?? ""))
                .GroupBy(f => f.SectionName ?? "عام")
                .ToList();

            int sectionNum = 1;
            foreach (var sg in sectionGroups)
            {
                body.AppendChild(RtlHeading(sg.Key, "16", bold: true, styleId: "Heading1"));
                sectionNum++;

                foreach (var field in sg)
                {
                    // Skip the plain-text processes field when structured process data exists
                    if (hasStructuredProcesses &&
                        string.Equals(field.FieldCode, "BUSINESS_PROCESSES_LIST", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var content = field.AiEnhancedValue ?? field.FieldValue ?? "";
                    if (string.IsNullOrWhiteSpace(content) ||
                        string.Equals(content.Trim(), "__PROCESSES_SAVED__", StringComparison.OrdinalIgnoreCase))
                        continue;

                    body.AppendChild(RtlHeading2(field.DisplayName));
                    AppendStructuredContent(body, content, field.FieldCode);
                    body.AppendChild(EmptyPara());
                }
            }
            return sectionNum; // next available number for callers
        }

        // ── Structured process sections (from DB) ─────────────────────────────

        private async Task BuildProcessSectionsAsync(Body body, List<ProcessDto> processes, int startNum = 1)
        {
            int procNum = startNum;
            foreach (var proc in processes.OrderBy(p => p.SortOrder))
            {
                var procTitle = proc.Title ?? $"الإجراء {procNum}";

                // ── إجراء العمل ──
                body.AppendChild(RtlHeading($"إجراء العمل ({procTitle})", "16", bold: true, styleId: "Heading1"));

                var activities = await _processRepository.GetActivitiesByProcessIdAsync(proc.Id);
                int actNum = 1;

                foreach (var act in activities.OrderBy(a => a.SortOrder))
                {
                    var detail = await _processRepository.GetActivityWithDetailsAsync(act.Id);
                    if (detail == null) { actNum++; continue; }

                    var actTitle = detail.Title ?? $"النشاط {actNum}";
                    var actCode  = detail.ActivityCode ?? $"{procNum}.{actNum}";

                    // ── عنوان النشاط ──
                    body.AppendChild(RtlHeading2(actTitle));

                    // وصف الإجراء
                    if (!string.IsNullOrWhiteSpace(detail.Description))
                    {
                        body.AppendChild(RtlSubHeading("وصف الإجراء"));
                        body.AppendChild(RtlPara(detail.Description));
                        body.AppendChild(EmptyPara());
                    }

                    // تفاصيل أنشطة الإجراء
                    var attrRows = new List<string[]> { new[] { "رمز النشاط", actCode } };
                    if (!string.IsNullOrWhiteSpace(detail.Role))               attrRows.Add(new[] { "الدور",                detail.Role });
                    if (!string.IsNullOrWhiteSpace(detail.Inputs))             attrRows.Add(new[] { "المدخلات",              detail.Inputs });
                    if (!string.IsNullOrWhiteSpace(detail.Outputs))            attrRows.Add(new[] { "المخرجات",              detail.Outputs });
                    if (!string.IsNullOrWhiteSpace(detail.IntegrationPoints))  attrRows.Add(new[] { "نقاط التكامل",          detail.IntegrationPoints });
                    if (!string.IsNullOrWhiteSpace(detail.ReportingRequirements)) attrRows.Add(new[] { "متطلبات التقارير",   detail.ReportingRequirements });
                    if (!string.IsNullOrWhiteSpace(detail.Notes))              attrRows.Add(new[] { "ملاحظات",               detail.Notes });

                    if (attrRows.Count > 1)
                    {
                        body.AppendChild(RtlSubHeading("تفاصيل أنشطة الإجراء"));
                        body.AppendChild(BuildProcessAttrTable(attrRows));
                        body.AppendChild(EmptyPara());
                    }

                    // قواعد العمل
                    if (detail.BusinessRules.Count > 0)
                    {
                        body.AppendChild(RtlSubHeading("قواعد العمل"));
                        var ruleHeaders = new[] { "#", "رمز القاعدة", "نص القاعدة" };
                        var ruleRows = detail.BusinessRules
                            .OrderBy(r => r.SortOrder)
                            .Select((r, i) => new[] { (i + 1).ToString(), r.RuleCode ?? "", r.RuleText ?? "" })
                            .ToList();
                        AppendTable(body, ruleHeaders, ruleRows);
                        body.AppendChild(EmptyPara());
                    }

                    // حقول الشاشة
                    if (detail.ScreenFields.Count > 0)
                    {
                        body.AppendChild(RtlSubHeading("حقول الشاشة"));
                        var fldHeaders = new[] { "رمز الحقل", "اسم الحقل", "النوع", "إلزامي", "ملاحظات" };
                        var fldRows = detail.ScreenFields
                            .OrderBy(f => f.SortOrder)
                            .Select(f => new[]
                            {
                                f.FieldCode ?? "",
                                f.FieldTitle ?? "",
                                f.FieldType ?? "",
                                f.IsMandatory ? "نعم" : "لا",
                                f.Notes ?? ""
                            })
                            .ToList();
                        AppendTable(body, fldHeaders, fldRows);
                        body.AppendChild(EmptyPara());
                    }

                    // رسائل النظام
                    if (detail.SystemMessages.Count > 0)
                    {
                        body.AppendChild(RtlSubHeading("رسائل النظام"));
                        var msgHeaders = new[] { "رمز الرسالة", "نص الرسالة", "النوع" };
                        var msgRows = detail.SystemMessages
                            .Select(m => new[] { m.MessageCode ?? "", m.MessageText ?? "", m.MessageType ?? "" })
                            .ToList();
                        AppendTable(body, msgHeaders, msgRows);
                        body.AppendChild(EmptyPara());
                    }

                    actNum++;
                }

                body.AppendChild(EmptyPara());
                procNum++;
            }
        }

        // ── Use-case sections (from DB) ───────────────────────────────────────

        private void BuildUseCaseSections(Body body, List<UseCaseDetailDto> useCases)
        {
            body.AppendChild(RtlHeading("حالات الاستخدام", "16", bold: true, styleId: "Heading1"));

            int idx = 1;
            foreach (var uc in useCases.OrderBy(u => u.SortOrder))
            {
                var ucCode = string.IsNullOrWhiteSpace(uc.UcCode) ? $"UC-{idx:D3}" : uc.UcCode;
                var title = string.IsNullOrWhiteSpace(uc.Title) ? $"حالة الاستخدام {idx}" : uc.Title;
                body.AppendChild(RtlHeading2($"{ucCode} — {title}"));

                // ── Main data: 2-column attribute table ─────────────────────
                var attrRows = new List<string[]>();
                if (!string.IsNullOrWhiteSpace(uc.UcType))                 attrRows.Add(new[] { "النوع",                  uc.UcType });
                if (!string.IsNullOrWhiteSpace(uc.Role))                   attrRows.Add(new[] { "الدور",                  uc.Role! });
                if (!string.IsNullOrWhiteSpace(uc.Description))            attrRows.Add(new[] { "الوصف",                 uc.Description! });
                if (!string.IsNullOrWhiteSpace(uc.Inputs))                 attrRows.Add(new[] { "المدخلات",                uc.Inputs! });
                if (!string.IsNullOrWhiteSpace(uc.Outputs))                attrRows.Add(new[] { "المخرجات",                uc.Outputs! });
                if (!string.IsNullOrWhiteSpace(uc.IntegrationPoints))      attrRows.Add(new[] { "نقاط التكامل",            uc.IntegrationPoints! });
                if (!string.IsNullOrWhiteSpace(uc.ReportingRequirements))  attrRows.Add(new[] { "متطلبات التقارير",        uc.ReportingRequirements! });
                if (!string.IsNullOrWhiteSpace(uc.Notes))                  attrRows.Add(new[] { "ملاحظات",                 uc.Notes! });

                if (attrRows.Count > 0)
                {
                    body.AppendChild(RtlSubHeading("البيانات الرئيسية"));
                    body.AppendChild(BuildProcessAttrTable(attrRows));
                    body.AppendChild(EmptyPara());
                }

                // ── Business rules ──────────────────────────────────────────
                if (uc.BusinessRules.Count > 0)
                {
                    body.AppendChild(RtlSubHeading("قواعد العمل"));
                    var headers = new[] { "#", "رمز القاعدة", "التصنيف", "نص القاعدة" };
                    var rows = uc.BusinessRules
                        .OrderBy(r => r.SortOrder)
                        .Select((r, i) => new[]
                        {
                            (i + 1).ToString(),
                            r.RuleCode ?? "",
                            r.Category ?? "",
                            r.RuleText ?? ""
                        }).ToList();
                    AppendTable(body, headers, rows);
                    body.AppendChild(EmptyPara());
                }

                // ── Screen fields ───────────────────────────────────────────
                if (uc.ScreenFields.Count > 0)
                {
                    body.AppendChild(RtlSubHeading("حقول الشاشة"));
                    var headers = new[] { "رمز الحقل", "اسم الحقل", "النوع", "إلزامي", "ملاحظات" };
                    var rows = uc.ScreenFields
                        .OrderBy(f => f.SortOrder)
                        .Select(f => new[]
                        {
                            f.FieldCode ?? "",
                            f.FieldTitle ?? "",
                            f.FieldType ?? "",
                            f.IsMandatory ? "نعم" : "لا",
                            f.Notes ?? ""
                        }).ToList();
                    AppendTable(body, headers, rows);
                    body.AppendChild(EmptyPara());
                }

                // ── System messages ─────────────────────────────────────────
                if (uc.SystemMessages.Count > 0)
                {
                    body.AppendChild(RtlSubHeading("رسائل النظام"));
                    var headers = new[] { "رمز الرسالة", "النوع", "القناة", "نص الرسالة" };
                    var rows = uc.SystemMessages
                        .OrderBy(m => m.SortOrder)
                        .Select(m => new[]
                        {
                            m.MessageCode ?? "",
                            m.MessageType ?? "",
                            m.Channel ?? "",
                            m.TextAr ?? ""
                        }).ToList();
                    AppendTable(body, headers, rows);
                    body.AppendChild(EmptyPara());
                }

                idx++;
            }
        }

        // ── Content dispatcher ────────────────────────────────────────────────

        private static void AppendStructuredContent(Body body, string content, string? fieldCode)
        {
            // Defensive: unwrap any wrapper JSON (`{"enhancedValue":"..."}`) that may have
            // slipped past the upstream sanitizer in legacy data.
            content = Repositories.GeneratedDocumentRepository.SanitizeEnhancedValue(content ?? "");
            var trimmed = content.Trim();

            // Business processes: parse into per-process structured tables
            if (string.Equals(fieldCode, "BUSINESS_PROCESSES_LIST", StringComparison.OrdinalIgnoreCase))
            {
                AppendBusinessProcessesTables(body, trimmed);
                return;
            }

            if (IsJsonArray(trimmed))
            {
                AppendJsonStructured(body, trimmed, fieldCode);
                return;
            }

            if (IsMarkdownTable(trimmed))
            {
                var parsed = ParseMarkdownToRows(trimmed);
                if (parsed.Count >= 1)
                {
                    AppendTable(body, parsed[0], parsed.Skip(1).ToList());
                    return;
                }
            }

            // Mixed markdown: walk line-by-line, promoting headings and lists to
            // matching DOCX elements so the exported file retains structure.
            AppendMarkdownContent(body, trimmed);
        }

        // Walks markdown line-by-line and emits matching DOCX elements:
        //   ## heading → RtlSubHeading,  ### heading → RtlPara (bold),
        //   - bullet   → bullet para,    | table      → table,   anything else → para
        private static void AppendMarkdownContent(Body body, string md)
        {
            var lines = md.Split('\n');
            int i = 0;
            while (i < lines.Length)
            {
                var raw = lines[i].TrimEnd('\r');
                var line = raw;

                if (string.IsNullOrWhiteSpace(line)) { i++; continue; }

                // Embedded markdown table block — collect contiguous pipe lines and render as DOCX table
                if (line.TrimStart().StartsWith("|"))
                {
                    var block = new List<string>();
                    while (i < lines.Length && lines[i].TrimEnd('\r').TrimStart().StartsWith("|"))
                    {
                        block.Add(lines[i].TrimEnd('\r'));
                        i++;
                    }
                    var tbl = string.Join("\n", block);
                    if (IsMarkdownTable(tbl))
                    {
                        var rows = ParseMarkdownToRows(tbl);
                        if (rows.Count >= 1)
                        {
                            AppendTable(body, rows[0], rows.Skip(1).ToList());
                            continue;
                        }
                    }
                    // Not a real table — fall through to plain-line rendering
                    foreach (var bl in block)
                    {
                        var cl = CleanMarkdownLine(bl);
                        if (!string.IsNullOrWhiteSpace(cl)) body.AppendChild(RtlPara(cl));
                    }
                    continue;
                }

                // Heading levels
                var trimmedLine = line.TrimStart();
                if (trimmedLine.StartsWith("### "))
                {
                    body.AppendChild(RtlSubHeading(CleanMarkdownLine(trimmedLine[4..])));
                    i++;
                    continue;
                }
                if (trimmedLine.StartsWith("## "))
                {
                    body.AppendChild(RtlSubHeading(CleanMarkdownLine(trimmedLine[3..])));
                    i++;
                    continue;
                }
                if (trimmedLine.StartsWith("# "))
                {
                    body.AppendChild(RtlSubHeading(CleanMarkdownLine(trimmedLine[2..])));
                    i++;
                    continue;
                }

                // Bullet list item
                if (Regex.IsMatch(trimmedLine, @"^\s*[-*•]\s+"))
                {
                    var text = Regex.Replace(trimmedLine, @"^\s*[-*•]\s+", "");
                    body.AppendChild(RtlPara("• " + CleanMarkdownLine(text)));
                    i++;
                    continue;
                }

                // Numbered list item
                if (Regex.IsMatch(trimmedLine, @"^\s*\d+\.\s+"))
                {
                    body.AppendChild(RtlPara(CleanMarkdownLine(trimmedLine)));
                    i++;
                    continue;
                }

                body.AppendChild(RtlPara(CleanMarkdownLine(line)));
                i++;
            }
        }

        // ── Business process tables ───────────────────────────────────────────

        private static void AppendBusinessProcessesTables(Body body, string content)
        {
            var processes = ParseProcessBlocks(content);

            if (processes.Count == 0)
            {
                foreach (var line in content.Split('\n'))
                {
                    var l = CleanMarkdownLine(line.TrimEnd('\r'));
                    if (!string.IsNullOrWhiteSpace(l)) body.AppendChild(RtlPara(l));
                }
                return;
            }

            foreach (var proc in processes)
            {
                var num  = proc["#"];
                var name = proc["الاسم"];

                // ── إجراء العمل (name) ──
                body.AppendChild(RtlHeading($"إجراء العمل ({name})", "16", bold: true, styleId: "Heading1"));

                int subIdx = 1;

                // ── وصف الإجراء ──
                bool hasDesc = proc.TryGetValue("الوصف", out var desc) && !string.IsNullOrWhiteSpace(desc);
                if (hasDesc)
                {
                    body.AppendChild(RtlHeading2("وصف الإجراء"));
                    body.AppendChild(RtlPara(desc!));
                    body.AppendChild(EmptyPara());
                }

                // ── تفاصيل أنشطة الإجراء ──
                var activityAttrs = new[] { "الدور", "المدخلات", "المخرجات", "نقاط التكامل", "متطلبات التقارير", "ملاحظات" };
                var rows = new List<string[]> { new[] { "رمز النشاط", num } };
                bool hasActivityData = false;
                foreach (var attr in activityAttrs)
                {
                    if (proc.TryGetValue(attr, out var v) && !string.IsNullOrWhiteSpace(v))
                    {
                        rows.Add(new[] { attr, v });
                        hasActivityData = true;
                    }
                }

                if (hasActivityData)
                {
                    body.AppendChild(RtlHeading2("تفاصيل أنشطة الإجراء"));
                    body.AppendChild(BuildProcessAttrTable(rows));
                    body.AppendChild(EmptyPara());
                }

                body.AppendChild(EmptyPara());
            }
        }

        private static List<Dictionary<string, string>> ParseProcessBlocks(string content)
        {
            var result = new List<Dictionary<string, string>>();
            Dictionary<string, string>? current = null;
            string? lastKey = null;

            foreach (var rawLine in content.Split('\n'))
            {
                var line = rawLine.TrimEnd('\r', ' ');

                // Numbered header: "1. اسم الإجراء"
                var headerMatch = Regex.Match(line, @"^(\d+)\.\s+(.+)$");
                if (headerMatch.Success)
                {
                    if (current != null) result.Add(current);
                    current = new Dictionary<string, string>
                    {
                        ["#"] = headerMatch.Groups[1].Value,
                        ["الاسم"] = headerMatch.Groups[2].Value.Trim()
                    };
                    lastKey = null;
                    continue;
                }

                if (current == null) continue;

                // Attribute: "الدور: ..."
                var attrMatch = Regex.Match(line,
                    @"^(الدور|الوصف|المخرجات|نقاط التكامل|المدخلات|ملاحظات):\s*(.*)$");
                if (attrMatch.Success)
                {
                    lastKey = attrMatch.Groups[1].Value;
                    current[lastKey] = attrMatch.Groups[2].Value.Trim();
                    continue;
                }

                // Continuation line (non-blank, attached to previous attribute)
                if (lastKey != null && !string.IsNullOrWhiteSpace(line))
                    current[lastKey] += "\n" + line.Trim();
                else if (string.IsNullOrWhiteSpace(line))
                    lastKey = null;
            }

            if (current != null) result.Add(current);
            return result;
        }

        private static Table BuildProcessAttrTable(List<string[]> rows)
        {
            var table = new Table();

            var tblPr = new TableProperties();
            tblPr.AppendChild(new TableWidth { Width = "5000", Type = TableWidthUnitValues.Pct });
            tblPr.AppendChild(new BiDiVisual());

            var borders = new TableBorders();
            foreach (var b in new OpenXmlElement[]
            {
                new TopBorder    { Val = BorderValues.Single, Color = ColorBorder, Size = 4, Space = 0 },
                new BottomBorder { Val = BorderValues.Single, Color = ColorBorder, Size = 4, Space = 0 },
                new LeftBorder   { Val = BorderValues.Single, Color = ColorBorder, Size = 4, Space = 0 },
                new RightBorder  { Val = BorderValues.Single, Color = ColorBorder, Size = 4, Space = 0 },
                new InsideHorizontalBorder { Val = BorderValues.Single, Color = ColorBorder, Size = 4, Space = 0 },
                new InsideVerticalBorder   { Val = BorderValues.Single, Color = ColorBorder, Size = 4, Space = 0 },
            })
                borders.AppendChild(b);
            tblPr.AppendChild(borders);
            table.AppendChild(tblPr);

            // Column widths: label 25% (2268 of 9072 dxa), value 75% (6804 dxa)
            var grid = new TableGrid();
            grid.AppendChild(new GridColumn { Width = "2268" });
            grid.AppendChild(new GridColumn { Width = "6804" });
            table.AppendChild(grid);

            foreach (var row in rows)
            {
                var tr = new TableRow();
                tr.AppendChild(BuildLabelCell(row[0], "2268"));
                tr.AppendChild(BuildValueCell(row[1], "6804"));
                table.AppendChild(tr);
            }

            return table;
        }

        private static TableCell BuildLabelCell(string text, string widthDxa)
        {
            var tc = new TableCell();
            var tcp = new TableCellProperties();
            tcp.AppendChild(new TableCellWidth { Width = widthDxa, Type = TableWidthUnitValues.Dxa });
            tcp.AppendChild(new TableCellVerticalAlignment { Val = TableVerticalAlignmentValues.Center });
            tcp.AppendChild(new Shading { Val = ShadingPatternValues.Clear, Fill = ColorSubheadBg, Color = "auto" });
            var m = new TableCellMargin();
            m.AppendChild(new TopMargin    { Width = "80",  Type = TableWidthUnitValues.Dxa });
            m.AppendChild(new BottomMargin { Width = "80",  Type = TableWidthUnitValues.Dxa });
            m.AppendChild(new StartMargin  { Width = "120", Type = TableWidthUnitValues.Dxa });
            m.AppendChild(new EndMargin    { Width = "120", Type = TableWidthUnitValues.Dxa });
            tcp.AppendChild(m);
            tc.AppendChild(tcp);

            var para = new Paragraph();
            var ppr = new ParagraphProperties();
            ppr.AppendChild(new BiDi());
            ppr.AppendChild(new Justification { Val = JustificationValues.Right });
            ppr.AppendChild(new SpacingBetweenLines { After = "0", Line = "240", LineRule = LineSpacingRuleValues.Auto });
            para.AppendChild(ppr);

            var run = new Run();
            var rpr = new RunProperties();
            rpr.AppendChild(new RunFonts { Ascii = ArabicFont, HighAnsi = ArabicFont, ComplexScript = ArabicFont });
            rpr.AppendChild(new FontSize { Val = "20" }); rpr.AppendChild(new FontSizeComplexScript { Val = "20" });
            rpr.AppendChild(new Bold()); rpr.AppendChild(new BoldComplexScript());
            rpr.AppendChild(new RightToLeftText());
            run.AppendChild(rpr);
            run.AppendChild(new Text(text) { Space = SpaceProcessingModeValues.Preserve });
            para.AppendChild(run);
            tc.AppendChild(para);
            return tc;
        }

        private static TableCell BuildValueCell(string text, string widthDxa)
        {
            var tc = new TableCell();
            var tcp = new TableCellProperties();
            tcp.AppendChild(new TableCellWidth { Width = widthDxa, Type = TableWidthUnitValues.Dxa });
            tcp.AppendChild(new TableCellVerticalAlignment { Val = TableVerticalAlignmentValues.Center });
            tcp.AppendChild(new Shading { Val = ShadingPatternValues.Clear, Fill = "FFFFFF", Color = "auto" });
            var m = new TableCellMargin();
            m.AppendChild(new TopMargin    { Width = "80",  Type = TableWidthUnitValues.Dxa });
            m.AppendChild(new BottomMargin { Width = "80",  Type = TableWidthUnitValues.Dxa });
            m.AppendChild(new StartMargin  { Width = "120", Type = TableWidthUnitValues.Dxa });
            m.AppendChild(new EndMargin    { Width = "120", Type = TableWidthUnitValues.Dxa });
            tcp.AppendChild(m);
            tc.AppendChild(tcp);

            var para = new Paragraph();
            var ppr = new ParagraphProperties();
            ppr.AppendChild(new BiDi());
            ppr.AppendChild(new Justification { Val = JustificationValues.Right });
            ppr.AppendChild(new SpacingBetweenLines { After = "0", Line = "240", LineRule = LineSpacingRuleValues.Auto });
            para.AppendChild(ppr);

            if (!string.IsNullOrEmpty(text))
            {
                var run = new Run();
                var rpr = new RunProperties();
                rpr.AppendChild(new RunFonts { Ascii = ArabicFont, HighAnsi = ArabicFont, ComplexScript = ArabicFont });
                rpr.AppendChild(new FontSize { Val = "20" }); rpr.AppendChild(new FontSizeComplexScript { Val = "20" });
                rpr.AppendChild(new RightToLeftText());
                run.AppendChild(rpr);
                var parts = text.Split('\n');
                for (int i = 0; i < parts.Length; i++)
                {
                    if (i > 0) run.AppendChild(new Break());
                    run.AppendChild(new Text(parts[i].Trim()) { Space = SpaceProcessingModeValues.Preserve });
                }
                para.AppendChild(run);
            }

            tc.AppendChild(para);
            return tc;
        }

        // ── JSON rendering ────────────────────────────────────────────────────

        private static bool IsJsonArray(string s) => s.StartsWith('[') && s.EndsWith(']');

        private static readonly Dictionary<string, string> ListFieldHeaders =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["OBJECTIVES"]   = "الأهداف",
                ["ASSUMPTIONS"]  = "الافتراضات",
                ["OUT_OF_SCOPE"] = "خارج نطاق العمل",
                ["REFERENCES"]   = "المراجع",
            };

        private static void AppendJsonStructured(Body body, string json, string? fieldCode)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var arr = doc.RootElement;
                if (arr.ValueKind != JsonValueKind.Array || arr.GetArrayLength() == 0) { body.AppendChild(RtlPara(json)); return; }

                var first = arr[0];

                if (first.ValueKind == JsonValueKind.String)
                {
                    // Render as numbered List Paragraph paragraphs (matches reference BRS format)
                    int num = 1;
                    foreach (var el in arr.EnumerateArray())
                    {
                        var txt = el.GetString() ?? "";
                        if (!string.IsNullOrWhiteSpace(txt))
                            body.AppendChild(RtlListPara($"{num++}. {txt}"));
                    }
                    return;
                }

                if (first.ValueKind == JsonValueKind.Object)
                {
                    var columns = first.EnumerateObject().Select(p => p.Name).ToList();
                    var dataRows = arr.EnumerateArray().Select(row =>
                        columns.Select(col =>
                        {
                            if (!row.TryGetProperty(col, out var cv)) return "";
                            return cv.ValueKind == JsonValueKind.String ? cv.GetString() ?? "" : cv.GetRawText();
                        }).ToArray()
                    ).ToList();
                    AppendTable(body, columns.ToArray(), dataRows);
                }
            }
            catch (JsonException)
            {
                body.AppendChild(RtlPara(json));
            }
        }

        // ── Markdown table ────────────────────────────────────────────────────

        private static bool IsMarkdownTable(string s) =>
            s.Contains('|') && Regex.IsMatch(s, @"^\|[-\s|:]+\|$", RegexOptions.Multiline);

        private static List<string[]> ParseMarkdownToRows(string md)
        {
            var lines = md.Split('\n')
                .Select(l => l.Trim())
                .Where(l => l.StartsWith('|') && l.EndsWith('|'))
                .ToList();

            var result = new List<string[]>();
            foreach (var line in lines)
            {
                // Skip separator rows
                var cells = line.Trim('|').Split('|').Select(c => c.Trim()).ToArray();
                if (cells.All(c => Regex.IsMatch(c, @"^[-:\s]+$"))) continue;
                result.Add(cells);
            }
            return result;
        }

        private static string CleanMarkdownLine(string line)
        {
            // Remove markdown headings, bold markers, bullet prefixes
            line = Regex.Replace(line, @"^#{1,6}\s*", "");
            line = line.Replace("**", "").Replace("__", "").Replace("*", "").Replace("_", "");
            line = Regex.Replace(line, @"^\s*[-*•]\s*", "");
            return line.Trim();
        }

        // ── Table builder ─────────────────────────────────────────────────────

        private static Table AppendTable(Body body, IReadOnlyList<string> headers, IReadOnlyList<string[]> rows)
        {
            var table = new Table();
            table.AppendChild(TableProps(headers.Count));
            table.AppendChild(EvenGrid(headers.Count));

            // Header row
            table.AppendChild(BuildHeaderRow(headers));

            // Data rows
            foreach (var row in rows)
            {
                var tr = new TableRow();
                for (int c = 0; c < headers.Count; c++)
                {
                    var cellVal = c < row.Length ? row[c] : "";
                    tr.AppendChild(BuildCell(cellVal, isHeader: false));
                }
                table.AppendChild(tr);
            }

            body.AppendChild(table);
            return table;
        }

        private static TableRow BuildHeaderRow(IReadOnlyList<string> headers)
        {
            var tr = new TableRow();
            foreach (var h in headers)
                tr.AppendChild(BuildCell(h, isHeader: true));
            return tr;
        }

        private static TableCell BuildCell(string text, bool isHeader)
        {
            var tc = new TableCell();

            var tcp = new TableCellProperties();
            tcp.AppendChild(new TableCellVerticalAlignment { Val = TableVerticalAlignmentValues.Center });
            if (isHeader)
                tcp.AppendChild(new Shading { Val = ShadingPatternValues.Clear, Fill = ColorHeader, Color = "auto" });
            else
                tcp.AppendChild(new Shading { Val = ShadingPatternValues.Clear, Fill = "FFFFFF", Color = "auto" });

            // Cell margins
            var margins = new TableCellMargin();
            margins.AppendChild(new TopMargin { Width = "80", Type = TableWidthUnitValues.Dxa });
            margins.AppendChild(new BottomMargin { Width = "80", Type = TableWidthUnitValues.Dxa });
            margins.AppendChild(new StartMargin { Width = "120", Type = TableWidthUnitValues.Dxa });
            margins.AppendChild(new EndMargin { Width = "120", Type = TableWidthUnitValues.Dxa });
            tcp.AppendChild(margins);
            tc.AppendChild(tcp);

            // Paragraph
            var para = new Paragraph();
            var ppr = new ParagraphProperties();
            ppr.AppendChild(new BiDi());
            ppr.AppendChild(new Justification { Val = JustificationValues.Right });
            ppr.AppendChild(new SpacingBetweenLines { After = "0", Line = "240", LineRule = LineSpacingRuleValues.Auto });
            para.AppendChild(ppr);

            if (!string.IsNullOrEmpty(text))
            {
                var run = new Run();
                var rpr = new RunProperties();
                rpr.AppendChild(new RunFonts { Ascii = ArabicFont, HighAnsi = ArabicFont, ComplexScript = ArabicFont });
                rpr.AppendChild(new FontSize { Val = "20" });
                rpr.AppendChild(new FontSizeComplexScript { Val = "20" });
                rpr.AppendChild(new RightToLeftText());
                if (isHeader)
                {
                    rpr.AppendChild(new Bold());
                    rpr.AppendChild(new BoldComplexScript());
                    rpr.AppendChild(new Color { Val = ColorHeaderText });
                }
                run.AppendChild(rpr);
                // Split on newlines for multi-line cells
                var parts = text.Split('\n');
                for (int i = 0; i < parts.Length; i++)
                {
                    if (i > 0) run.AppendChild(new Break());
                    run.AppendChild(new Text(parts[i].Trim()) { Space = SpaceProcessingModeValues.Preserve });
                }
                para.AppendChild(run);
            }

            tc.AppendChild(para);
            return tc;
        }

        private static TableProperties TableProps(int colCount)
        {
            var tblPr = new TableProperties();
            tblPr.AppendChild(new TableWidth { Width = "5000", Type = TableWidthUnitValues.Pct });
            tblPr.AppendChild(new BiDiVisual());
            tblPr.AppendChild(new TableLayout { Type = TableLayoutValues.Fixed });

            var borders = new TableBorders();
            foreach (var b in new OpenXmlElement[]
            {
                new TopBorder    { Val = BorderValues.Single, Color = ColorBorder, Size = 4, Space = 0 },
                new BottomBorder { Val = BorderValues.Single, Color = ColorBorder, Size = 4, Space = 0 },
                new LeftBorder   { Val = BorderValues.Single, Color = ColorBorder, Size = 4, Space = 0 },
                new RightBorder  { Val = BorderValues.Single, Color = ColorBorder, Size = 4, Space = 0 },
                new InsideHorizontalBorder { Val = BorderValues.Single, Color = ColorBorder, Size = 4, Space = 0 },
                new InsideVerticalBorder   { Val = BorderValues.Single, Color = ColorBorder, Size = 4, Space = 0 },
            })
                borders.AppendChild(b);

            tblPr.AppendChild(borders);
            return tblPr;
        }

        // Build a TableGrid with evenly distributed columns (required by Word spec)
        private static TableGrid EvenGrid(int colCount)
        {
            // Page content width ≈ 9072 dxa (A4 minus margins); divide evenly
            int colWidth = colCount > 0 ? 9072 / colCount : 9072;
            var grid = new TableGrid();
            for (int i = 0; i < colCount; i++)
                grid.AppendChild(new GridColumn { Width = colWidth.ToString() });
            return grid;
        }

        // Convenience 2-col simple table
        private static Table BuildSimpleTable(string[,] data)
        {
            var table = new Table();
            table.AppendChild(TableProps(2));
            table.AppendChild(EvenGrid(2));
            int rows = data.GetLength(0);
            for (int r = 0; r < rows; r++)
            {
                var tr = new TableRow();
                tr.AppendChild(BuildCell(data[r, 0], isHeader: false));
                tr.AppendChild(BuildCell(data[r, 1], isHeader: false));
                table.AppendChild(tr);
            }
            return table;
        }

        // ── Paragraph helpers ─────────────────────────────────────────────────

        private static Paragraph RtlPara(string text, string? fontSize = "22")
        {
            var para = new Paragraph();
            var ppr = new ParagraphProperties();
            ppr.AppendChild(new BiDi());
            ppr.AppendChild(new Justification { Val = JustificationValues.Right });
            ppr.AppendChild(new SpacingBetweenLines { After = "80", Line = "300", LineRule = LineSpacingRuleValues.Auto });
            para.AppendChild(ppr);

            if (!string.IsNullOrEmpty(text))
            {
                var run = new Run();
                var rpr = new RunProperties();
                rpr.AppendChild(new RunFonts { Ascii = ArabicFont, HighAnsi = ArabicFont, ComplexScript = ArabicFont });
                rpr.AppendChild(new FontSize { Val = fontSize });
                rpr.AppendChild(new FontSizeComplexScript { Val = fontSize });
                rpr.AppendChild(new RightToLeftText());
                run.AppendChild(rpr);
                run.AppendChild(new Text(text) { Space = SpaceProcessingModeValues.Preserve });
                para.AppendChild(run);
            }

            return para;
        }

        // List Paragraph — numbered item matching reference BRS style
        private static Paragraph RtlListPara(string text)
        {
            var para = new Paragraph();
            var ppr = new ParagraphProperties();
            ppr.AppendChild(new ParagraphStyleId { Val = "ListParagraph" });
            ppr.AppendChild(new BiDi());
            ppr.AppendChild(new Justification { Val = JustificationValues.Right });
            ppr.AppendChild(new Indentation { Right = "360" });
            ppr.AppendChild(new SpacingBetweenLines { After = "60", Line = "276", LineRule = LineSpacingRuleValues.Auto });
            para.AppendChild(ppr);

            var run = new Run();
            var rpr = new RunProperties();
            rpr.AppendChild(new RunFonts { Ascii = ArabicFont, HighAnsi = ArabicFont, ComplexScript = ArabicFont });
            rpr.AppendChild(new FontSize { Val = "22" });
            rpr.AppendChild(new FontSizeComplexScript { Val = "22" });
            rpr.AppendChild(new RightToLeftText());
            run.AppendChild(rpr);
            run.AppendChild(new Text(text) { Space = SpaceProcessingModeValues.Preserve });
            para.AppendChild(run);
            return para;
        }

        // OOXML schema requires pPr children in this order:
        //   pStyle → keepNext → ... → bidi → spacing → ind → ... → jc
        // If we append out of order, Word silently drops or misapplies them — which is what
        // caused headings to render LEFT-aligned in spite of our explicit Justification.Right.
        private static Paragraph RtlHeading(string text, string fontSize = "28", bool bold = true, string? styleId = null)
        {
            var para = new Paragraph();
            var ppr = new ParagraphProperties();
            if (styleId != null)
                ppr.AppendChild(new ParagraphStyleId { Val = styleId });
            ppr.AppendChild(new BiDi());
            ppr.AppendChild(new SpacingBetweenLines { Before = "480", After = "120", Line = "276", LineRule = LineSpacingRuleValues.Auto });
            ppr.AppendChild(new Justification { Val = JustificationValues.Right });
            para.AppendChild(ppr);

            var run = new Run();
            var rpr = new RunProperties();
            rpr.AppendChild(new RunFonts { Ascii = HeadingFont, HighAnsi = HeadingFont, ComplexScript = HeadingFont });
            if (bold) { rpr.AppendChild(new Bold()); rpr.AppendChild(new BoldComplexScript()); }
            rpr.AppendChild(new Color { Val = ColorHeading1 });
            rpr.AppendChild(new FontSize { Val = fontSize });
            rpr.AppendChild(new FontSizeComplexScript { Val = fontSize });
            rpr.AppendChild(new RightToLeftText());
            run.AppendChild(rpr);
            run.AppendChild(new Text(text) { Space = SpaceProcessingModeValues.Preserve });
            para.AppendChild(run);
            return para;
        }

        // Direct-formatted (no built-in style) so Word's locale-defaulting on "heading 2"
        // can't override our right alignment.
        private static Paragraph RtlHeading2(string text)
        {
            var para = new Paragraph();
            var ppr = new ParagraphProperties();
            ppr.AppendChild(new BiDi());
            ppr.AppendChild(new SpacingBetweenLines { Before = "160", After = "80", Line = "360", LineRule = LineSpacingRuleValues.Auto });
            ppr.AppendChild(new Justification { Val = JustificationValues.Right });
            para.AppendChild(ppr);

            var run = new Run();
            var rpr = new RunProperties();
            rpr.AppendChild(new RunFonts { Ascii = ArabicFont, HighAnsi = ArabicFont, ComplexScript = ArabicFont });
            rpr.AppendChild(new Color { Val = ColorHeading2 });
            rpr.AppendChild(new FontSize { Val = "24" });
            rpr.AppendChild(new FontSizeComplexScript { Val = "24" });
            rpr.AppendChild(new RightToLeftText());
            run.AppendChild(rpr);
            run.AppendChild(new Text(text) { Space = SpaceProcessingModeValues.Preserve });
            para.AppendChild(run);
            return para;
        }

        // Sub-heading inside an activity / section — same direct-formatting approach as Heading2.
        private static Paragraph RtlSubHeading(string text)
        {
            var para = new Paragraph();
            var ppr = new ParagraphProperties();
            ppr.AppendChild(new BiDi());
            ppr.AppendChild(new SpacingBetweenLines { Before = "120", After = "40", Line = "360", LineRule = LineSpacingRuleValues.Auto });
            ppr.AppendChild(new Justification { Val = JustificationValues.Right });
            para.AppendChild(ppr);

            var run = new Run();
            var rpr = new RunProperties();
            rpr.AppendChild(new RunFonts { Ascii = ArabicFont, HighAnsi = ArabicFont, ComplexScript = ArabicFont });
            rpr.AppendChild(new FontSize { Val = "22" });
            rpr.AppendChild(new FontSizeComplexScript { Val = "22" });
            rpr.AppendChild(new Bold()); rpr.AppendChild(new BoldComplexScript());
            rpr.AppendChild(new RightToLeftText());
            rpr.AppendChild(new Color { Val = ColorHeading2 });
            run.AppendChild(rpr);
            run.AppendChild(new Text(text) { Space = SpaceProcessingModeValues.Preserve });
            para.AppendChild(run);
            return para;
        }

        private static Paragraph PageBreakPara()
        {
            var para = new Paragraph();
            var run = new Run();
            run.AppendChild(new Break { Type = BreakValues.Page });
            para.AppendChild(run);
            return para;
        }

        private static Paragraph EmptyPara()
        {
            var para = new Paragraph();
            var ppr = new ParagraphProperties();
            ppr.AppendChild(new SpacingBetweenLines { After = "80" });
            para.AppendChild(ppr);
            return para;
        }

        // ── Page setup ────────────────────────────────────────────────────────

        private static void BuildPageSetup(Body body)
        {
            var sectPr = new SectionProperties();
            // OOXML CT_SectPr child order: pgSz → pgMar → ... → bidi
            sectPr.AppendChild(new PageSize { Width = 11906, Height = 16838 });
            sectPr.AppendChild(new PageMargin
            {
                Top = 1440,
                Bottom = 1440,
                Left = 1800,   // reference: 1800 dxa (~3.17 cm)
                Right = 1800,
                Header = 708,
                Footer = 708,
            });
            sectPr.AppendChild(new BiDi());   // RTL section — must come AFTER pgSz/pgMar per schema
            body.AppendChild(sectPr);
        }

        // ── Styles ────────────────────────────────────────────────────────────

        // ── Header / Footer ───────────────────────────────────────────────────

        private static void AddHeaderFooter(MainDocumentPart mainPart, string docTitle)
        {
            // ── Header: doc title right + "وثيقة متطلبات الأعمال" left (matches reference) ────
            var hdrPart = mainPart.AddNewPart<HeaderPart>();
            var hdr = new Header();

            var hdrPara = new Paragraph();
            var hdrPpr = new ParagraphProperties();
            hdrPpr.AppendChild(new BiDi());
            hdrPpr.AppendChild(new Justification { Val = JustificationValues.Right });
            hdrPpr.AppendChild(new ParagraphBorders(
                new BottomBorder { Val = BorderValues.Single, Color = ColorBorder, Size = 4, Space = 0 }));
            hdrPara.AppendChild(hdrPpr);

            RunProperties MakeHdrRpr() {
                var r = new RunProperties();
                r.AppendChild(new RunFonts { Ascii = ArabicFont, HighAnsi = ArabicFont, ComplexScript = ArabicFont });
                r.AppendChild(new FontSize { Val = "18" }); r.AppendChild(new FontSizeComplexScript { Val = "18" });
                r.AppendChild(new Color { Val = "6B7280" });
                r.AppendChild(new RightToLeftText());
                return r;
            }

            // Right side: project title
            var hdrRunTitle = new Run();
            hdrRunTitle.AppendChild(MakeHdrRpr());
            hdrRunTitle.AppendChild(new Text(docTitle) { Space = SpaceProcessingModeValues.Preserve });

            // Tab separator to push left text to the opposite side
            var hdrRunTab = new Run();
            hdrRunTab.AppendChild(MakeHdrRpr());
            hdrRunTab.AppendChild(new TabChar());

            // Left side: BRS label
            var hdrRunLabel = new Run();
            hdrRunLabel.AppendChild(MakeHdrRpr());
            hdrRunLabel.AppendChild(new Text("وثيقة متطلبات الأعمال") { Space = SpaceProcessingModeValues.Preserve });

            hdrPara.AppendChild(hdrRunTitle);
            hdrPara.AppendChild(hdrRunTab);
            hdrPara.AppendChild(hdrRunLabel);
            hdr.AppendChild(hdrPara);
            hdrPart.Header = hdr;
            hdrPart.Header.Save();

            // ── Footer: page number centered ─────────────────────────────────
            var ftrPart = mainPart.AddNewPart<FooterPart>();
            var ftr = new Footer();

            var ftrPara = new Paragraph();
            var ftrPpr = new ParagraphProperties();
            ftrPpr.AppendChild(new BiDi());
            ftrPpr.AppendChild(new Justification { Val = JustificationValues.Center });
            ftrPpr.AppendChild(new ParagraphBorders(
                new TopBorder { Val = BorderValues.Single, Color = ColorBorder, Size = 4, Space = 0 }));
            ftrPara.AppendChild(ftrPpr);

            // Org name + separator text
            var ftrRpr = new RunProperties();
            ftrRpr.AppendChild(new RunFonts { Ascii = ArabicFont, HighAnsi = ArabicFont, ComplexScript = ArabicFont });
            ftrRpr.AppendChild(new FontSize { Val = "18" }); ftrRpr.AppendChild(new FontSizeComplexScript { Val = "18" });
            ftrRpr.AppendChild(new Color { Val = "6B7280" });
            var ftrTxt = new Run();
            ftrTxt.AppendChild((RunProperties)ftrRpr.CloneNode(true));
            ftrTxt.AppendChild(new Text($"هيئة الاتصالات وتقنية المعلومات | {DateTime.Now.Year} | ") { Space = SpaceProcessingModeValues.Preserve });

            // PAGE field
            var pgRun = new Run();
            pgRun.AppendChild((RunProperties)ftrRpr.CloneNode(true));
            pgRun.AppendChild(new FieldChar { FieldCharType = FieldCharValues.Begin });
            var pgInstr = new Run();
            pgInstr.AppendChild((RunProperties)ftrRpr.CloneNode(true));
            pgInstr.AppendChild(new FieldCode(" PAGE ") { Space = SpaceProcessingModeValues.Preserve });
            var pgEnd = new Run();
            pgEnd.AppendChild((RunProperties)ftrRpr.CloneNode(true));
            pgEnd.AppendChild(new FieldChar { FieldCharType = FieldCharValues.End });

            ftrPara.AppendChild(ftrTxt);
            ftrPara.AppendChild(pgRun);
            ftrPara.AppendChild(pgInstr);
            ftrPara.AppendChild(pgEnd);
            ftr.AppendChild(ftrPara);
            ftrPart.Footer = ftr;
            ftrPart.Footer.Save();

            // Wire header/footer into sectPr via relationships
            string hdrRelId = mainPart.GetIdOfPart(hdrPart);
            string ftrRelId = mainPart.GetIdOfPart(ftrPart);

            var body = mainPart.Document.Body!;
            var sectPr = body.Elements<SectionProperties>().LastOrDefault();
            if (sectPr == null) { sectPr = new SectionProperties(); body.AppendChild(sectPr); }

            // headerReference / footerReference must appear FIRST inside sectPr per OOXML schema.
            sectPr.InsertAt(new FooterReference { Type = HeaderFooterValues.Default, Id = ftrRelId }, 0);
            sectPr.InsertAt(new HeaderReference { Type = HeaderFooterValues.Default, Id = hdrRelId }, 0);
        }

        // ── Document core properties ─────────────────────────────────────────

        private static void SetDocumentProperties(WordprocessingDocument doc, string title)
        {
            var cp = doc.PackageProperties;
            cp.Title   = title;
            cp.Subject = "وثيقة متطلبات الأعمال (BRS)";
            cp.Creator = "AiGeneratorApp";
            cp.Language = "ar-SA";
        }

        private static void AddStyles(MainDocumentPart mainPart)
        {
            var stylesPart = mainPart.AddNewPart<StyleDefinitionsPart>();
            stylesPart.Styles = new Styles(
                DefaultStyle(),
                Heading1Style(),
                Heading2Style(),
                ListParagraphStyle()
            );
            stylesPart.Styles.Save();
        }

        private static Style DefaultStyle()
        {
            var style = new Style { Type = StyleValues.Paragraph, StyleId = "Normal", Default = true };
            style.AppendChild(new StyleName { Val = "Normal" });
            // Default paragraph direction: RTL, right-justified.
            // OOXML schema order: bidi → spacing → jc.
            var ppr = new StyleParagraphProperties();
            ppr.AppendChild(new BiDi());
            ppr.AppendChild(new Justification { Val = JustificationValues.Right });
            style.AppendChild(ppr);
            var rpr = new StyleRunProperties();
            rpr.AppendChild(new RunFonts { Ascii = ArabicFont, HighAnsi = ArabicFont, ComplexScript = ArabicFont });
            rpr.AppendChild(new FontSize { Val = "22" });
            rpr.AppendChild(new FontSizeComplexScript { Val = "22" });
            rpr.AppendChild(new RightToLeftText());
            style.AppendChild(rpr);
            return style;
        }

        private static void AddDocumentSettings(MainDocumentPart mainPart)
        {
            var settingsPart = mainPart.AddNewPart<DocumentSettingsPart>();
            var settings = new Settings();
            // Enable complex script / bidi shaping at document level
            settings.AppendChild(new EvenAndOddHeaders());
            settingsPart.Settings = settings;
            settingsPart.Settings.Save();
        }

        private static Style Heading1Style()
        {
            var style = new Style { Type = StyleValues.Paragraph, StyleId = "Heading1" };
            style.AppendChild(new StyleName { Val = "heading 1" });
            style.AppendChild(new BasedOn { Val = "Normal" });
            // OOXML schema order: keepNext → outlineLvl → bidi → spacing → jc
            var ppr = new StyleParagraphProperties();
            ppr.AppendChild(new KeepNext());
            ppr.AppendChild(new OutlineLevel { Val = 0 });
            ppr.AppendChild(new BiDi());
            ppr.AppendChild(new SpacingBetweenLines { Before = "480", After = "120", Line = "276", LineRule = LineSpacingRuleValues.Auto });
            ppr.AppendChild(new Justification { Val = JustificationValues.Right });
            style.AppendChild(ppr);
            var rpr = new StyleRunProperties();
            rpr.AppendChild(new RunFonts { Ascii = HeadingFont, HighAnsi = HeadingFont, ComplexScript = HeadingFont });
            rpr.AppendChild(new FontSize { Val = "28" });           // 14pt
            rpr.AppendChild(new FontSizeComplexScript { Val = "28" });
            rpr.AppendChild(new Bold()); rpr.AppendChild(new BoldComplexScript());
            rpr.AppendChild(new Color { Val = ColorHeading1 });
            // Force RTL on every run so headings remain right-aligned even when Word
            // auto-detects mixed Latin/Arabic content at the run level.
            rpr.AppendChild(new RightToLeftText());
            style.AppendChild(rpr);
            return style;
        }

        private static Style Heading2Style()
        {
            var style = new Style { Type = StyleValues.Paragraph, StyleId = "Heading2" };
            style.AppendChild(new StyleName { Val = "heading 2" });
            style.AppendChild(new BasedOn { Val = "Normal" });
            var ppr = new StyleParagraphProperties();
            ppr.AppendChild(new KeepNext());
            ppr.AppendChild(new OutlineLevel { Val = 1 });
            ppr.AppendChild(new BiDi());
            ppr.AppendChild(new SpacingBetweenLines { Before = "160", After = "80", Line = "360", LineRule = LineSpacingRuleValues.Auto });
            ppr.AppendChild(new Justification { Val = JustificationValues.Right });
            style.AppendChild(ppr);
            var rpr = new StyleRunProperties();
            rpr.AppendChild(new RunFonts { Ascii = ArabicFont, HighAnsi = ArabicFont, ComplexScript = ArabicFont });
            rpr.AppendChild(new FontSize { Val = "24" });           // 12pt
            rpr.AppendChild(new FontSizeComplexScript { Val = "24" });
            rpr.AppendChild(new Color { Val = ColorHeading2 });
            // Reference Heading2 is NOT bold (only color distinguishes it)
            rpr.AppendChild(new RightToLeftText());
            style.AppendChild(rpr);
            return style;
        }

        private static Style ListParagraphStyle()
        {
            var style = new Style { Type = StyleValues.Paragraph, StyleId = "ListParagraph" };
            style.AppendChild(new StyleName { Val = "List Paragraph" });
            style.AppendChild(new BasedOn { Val = "Normal" });
            var ppr = new StyleParagraphProperties();
            ppr.AppendChild(new BiDi());
            ppr.AppendChild(new Justification { Val = JustificationValues.Right });
            ppr.AppendChild(new Indentation { Right = "360" });
            style.AppendChild(ppr);
            var rpr = new StyleRunProperties();
            rpr.AppendChild(new RunFonts { Ascii = ArabicFont, HighAnsi = ArabicFont, ComplexScript = ArabicFont });
            rpr.AppendChild(new FontSize { Val = "22" });
            rpr.AppendChild(new FontSizeComplexScript { Val = "22" });
            rpr.AppendChild(new RightToLeftText());
            style.AppendChild(rpr);
            return style;
        }
    }
}
