# Implementation Plan: AI-First BRD Authoring

**Branch**: `002-wizard-document-builder` | **Date**: 2026-03-23 | **Spec**: [spec.md](spec.md)
**Input**: Transform the system from manual form-filler to AI-first authoring tool

## Summary

Add three new capabilities that fundamentally change how BAs interact with the system:
1. **P0 — Describe & Generate**: BA writes a brief → AI generates complete BRD draft → BA reviews/refines
2. **P1 — Upload & Parse**: BA uploads existing BRD → AI extracts → pre-fills all fields
3. **P1 — Bulk Table Paste**: Paste from Excel/Word into structured tables
4. **P2 — Completeness Dashboard**: Real-time progress + cross-reference validation

## Technical Context

**Language/Version**: C# 12 / .NET 8.0 + ASP.NET Core MVC
**Primary Dependencies**: Dapper 2.1.66, SignalR, Syncfusion DocIO, jQuery
**Storage**: SQL Server (DynamicDocumentsAssistant10)
**AI Processing**: n8n webhooks (external)
**Target Platform**: Windows Server / IIS
**Project Type**: Web application (server-rendered MVC + JS)

## Project Structure

```text
DocumentAiGenerator/
├── Controllers/
│   └── ChatController.cs          # New endpoints: GenerateFromBrief, UploadAndParse
├── Services/
│   ├── ChatService.cs             # New methods: GenerateFromBriefAsync, ParseUploadedDocumentAsync
│   ├── BriefToDocumentService.cs  # NEW: Orchestrates brief → AI → field population
│   └── N8nService.cs              # New webhook: SendBriefForGeneration
├── Hubs/
│   └── ChatHub.cs                 # New events: BriefGenerationProgress, BriefGenerationComplete
├── Models/
│   └── DocumentDocumentsModels.cs # New DTOs: BriefRequestDto, BriefGenerationResultDto
├── wwwroot/js/
│   └── document-app.js            # New: describe screen, upload UI, paste handler, dashboard
└── Views/Chat/
    └── _MainDocument.cshtml       # New: describe step panel
```

## Architecture: Describe & Generate Flow

```
BA writes brief → ChatController.GenerateFromBrief
  → BriefToDocumentService.GenerateAsync
    → Builds prompt with template structure (sections, fields, types, columns)
    → N8nService.SendBriefForGeneration (new webhook)
      → n8n AI generates JSON with all field values
    → Parse AI response into field-value map
    → Populate GeneratedFields for all fields
    → SignalR push: BriefGenerationProgress (per section)
  → ChatHub notifies client
    → Frontend populates all fields, switches to wizard for review
```

### AI Prompt Strategy

The key to quality output is giving the AI the exact template structure:

```json
{
  "brief": "وصف المشروع من المحلل...",
  "templateStructure": {
    "sections": [
      {
        "code": "BASIC_INFO",
        "name": "المعلومات الأساسية",
        "fields": [
          { "code": "PROJECT_NAME", "name": "اسم المشروع", "type": "Text", "required": true },
          { "code": "CHANGE_LOG", "name": "قائمة التعديلات", "type": "StructuredList",
            "columns": ["النسخة","تم التحليل بواسطة","تاريخ التسليم","الحالة","ملاحظات"] }
        ]
      },
      {
        "code": "BUSINESS_PROCESSES",
        "name": "إجراءات العمل",
        "fields": [
          { "code": "BUSINESS_PROCESSES_LIST", "name": "قائمة الإجراءات", "type": "DynamicCards",
            "subFields": [
              { "code": "procedure_name", "type": "Text" },
              { "code": "procedure_activities", "type": "StructuredList",
                "columns": ["رمز النشاط","عنوان النشاط","الدور","المدخلات","المخرجات","الوصف","نقاط التكامل","متطلبات التقارير","ملاحظات"] }
            ]
          }
        ]
      }
    ]
  }
}
```

The AI returns a matching JSON where each field code maps to its value (JSON strings for structured types).

## Architecture: Upload & Parse Flow

```
BA uploads .docx → ChatController.UploadAndParse
  → Syncfusion DocIO extracts full text
  → Same flow as Describe & Generate but with extracted text as "brief"
  → Richer input = better AI output
```

## Architecture: Bulk Table Paste

```
BA pastes from Excel → Frontend clipboard handler
  → Parse tab-separated values
  → Map columns to table headers
  → Auto-fill table rows
  → No backend needed (pure frontend)
```

## Architecture: Completeness Dashboard

```
Frontend polls field states → Render progress bar per section
  → Count filled vs total fields
  → Cross-reference: scan MSG references in field tables, verify they exist in messages
  → Show warnings for orphaned references
```

## Phase Breakdown

### Phase 0: Backend — BriefToDocument Service + n8n Webhook
- Create `BriefToDocumentService.cs`
- Add `SendBriefForGeneration` to `N8nService.cs`
- Add `GenerateFromBrief` endpoint to `ChatController.cs`
- Add SignalR events for generation progress
- New DTOs in models

### Phase 1: Frontend — Describe & Generate Screen
- Add "describe" step as first screen in wizard (before section navigation)
- Textarea for brief + "Generate BRD" button
- Progress animation during generation
- Auto-populate all fields when generation completes
- Transition to wizard for review/editing

### Phase 2: Upload & Parse
- File upload UI + backend endpoint
- DOCX text extraction via Syncfusion DocIO
- Feed extracted text through same BriefToDocument pipeline

### Phase 3: Bulk Table Paste
- Clipboard event handler on all StructuredList/MessageStructure tables
- Parse TSV from clipboard
- Column mapping heuristic (match header names)

### Phase 4: Completeness Dashboard
- Section progress indicators
- Cross-reference validation
- Missing field warnings

### Phase 5: Integration Test
- Test against original BRS document
- Verify AI generation quality
- Compare output structure to original
