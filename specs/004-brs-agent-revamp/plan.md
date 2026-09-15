# Implementation Plan: BRS Agent Revamp

**Branch**: `004-brs-agent-revamp` | **Date**: 2026-04-07 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/004-brs-agent-revamp/spec.md`

## Summary

Transform the existing BRS document builder from a flat "form builder with AI" into a true Business Analyst Agent. The core change is introducing a hierarchical data model for business processes (Document > Process > Activity > Rules/Fields/Messages), field-by-field AI enhancement with specialized multi-layer prompts and accumulated context injection, a visual process builder with Mermaid diagram support, and agent capabilities (DOCX import, quality audit, professional export). The implementation extends the existing ASP.NET Core MVC + Dapper + SignalR + n8n architecture without replacing working features.

## Technical Context

**Language/Version**: C# 12 / .NET 8.0  
**Primary Dependencies**: ASP.NET Core MVC, Dapper 2.1.66, SignalR 1.2.0, Syncfusion DocIO, Mermaid.js (new), AutoMapper 15.0.0  
**Storage**: SQL Server (DynamicDocumentsAssistant10 database), Dapper micro-ORM with stored procedures  
**Testing**: Manual integration testing via n8n and browser; no existing automated test framework  
**Target Platform**: Windows server (IIS/Kestrel), modern browsers  
**Project Type**: Web application (ASP.NET Core MVC)  
**Performance Goals**: AI field enhancement < 15s per field (light model), activity generation < 45s (heavy model), CRUD operations < 500ms  
**Constraints**: Max 3 concurrent AI calls (SemaphoreSlim), 50KB context payload cap, 10MB max document upload, Arabic RTL content throughout  
**Scale/Scope**: Single-user editing, up to 15 processes and 50 activities per document, up to 50 concurrent users

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

The project constitution is an unpopulated template — no project-specific principles are defined. Gate passes by default. No constraints to evaluate.

**Post-Phase 1 re-check**: No constitution violations. The design extends existing patterns (Dapper repos, SignalR events, n8n orchestration) rather than introducing conflicting paradigms.

## Project Structure

### Documentation (this feature)

```text
specs/004-brs-agent-revamp/
├── plan.md              # This file
├── spec.md              # Feature specification
├── research.md          # Phase 0: Research decisions
├── data-model.md        # Phase 1: Database schema design
├── quickstart.md        # Phase 1: Developer onboarding guide
├── contracts/
│   ├── api-endpoints.md # Phase 1: REST API contracts
│   └── signalr-events.md # Phase 1: Real-time event contracts
├── checklists/
│   └── requirements.md  # Specification quality checklist
└── tasks.md             # Phase 2: Implementation tasks (via /speckit.tasks)
```

### Source Code (repository root)

```text
DocumentAiGenerator/
├── Controllers/
│   ├── ChatController.cs           # Existing — extended with field AI endpoints
│   ├── ProcessController.cs        # NEW — Process & Activity CRUD
│   ├── AuditController.cs          # NEW — Quality audit trigger & report
│   └── DocumentExportController.cs # NEW — Import/Export endpoints
│
├── Models/
│   ├── DocumentDocumentsModels.cs  # Existing — extended models
│   ├── DocumentProcess.cs          # NEW — Process entity
│   ├── ProcessActivity.cs          # NEW — Activity entity
│   ├── ActivityBusinessRule.cs     # NEW — Business rule entity
│   ├── ActivityScreenField.cs      # NEW — Screen field entity
│   ├── ActivitySystemMessage.cs    # NEW — System message entity
│   └── Enums/ProcessStatus.cs     # NEW — Status enum
│
├── Repositories/
│   ├── ProcessRepository.cs        # NEW — Process & Activity CRUD (Dapper)
│   ├── PromptRepository.cs         # NEW — Enhanced prompt loading
│   └── AiLogRepository.cs          # Existing — extended for new entity types
│
├── Services/
│   ├── N8nService.cs               # Existing — extended with activity generator & audit calls
│   ├── ContextBuilderService.cs    # Existing — extended with process context
│   ├── DocumentProcessService.cs   # NEW — Process business logic
│   ├── AiOrchestrationService.cs   # NEW — Coordinates field/activity AI calls
│   ├── BrsImportService.cs         # NEW — DOCX parsing and import
│   ├── BrsExportService.cs         # NEW — Professional DOCX generation
│   └── BrsQualityAuditService.cs   # NEW — Hybrid local + AI audit
│
├── Hubs/
│   └── ChatHub.cs                  # Existing — extended with process/audit events
│
├── Views/
│   └── Chat/
│       └── Partials/
│           ├── _FieldWithAi.cshtml         # NEW — AI-enhanced field component
│           ├── _AiSuggestionPanel.cshtml    # NEW — Accept/reject suggestion UI
│           ├── _ProcessEditor.cshtml        # NEW — Process list & management
│           ├── _ActivityCard.cshtml         # NEW — Activity detail editor
│           ├── _BusinessRulesEditor.cshtml  # NEW — Rules inline editor
│           ├── _ScreenFieldsEditor.cshtml   # NEW — Screen fields table editor
│           ├── _MessagesEditor.cshtml       # NEW — Messages inline editor
│           └── _MermaidPreview.cshtml       # NEW — Diagram preview panel
│
├── wwwroot/
│   ├── js/
│   │   ├── field-ai.js             # NEW — Field enhancement logic
│   │   ├── process-editor.js       # NEW — Process builder UI logic
│   │   └── mermaid-renderer.js     # NEW — Mermaid diagram rendering
│   └── css/
│       └── styles.css              # Existing — extended with process editor styles
│
├── Scripts/
│   ├── Migration_004_ProcessTables.sql        # NEW
│   ├── Migration_005_EnhancedPromptColumns.sql # NEW
│   ├── Migration_006_AiProcessingLog.sql      # NEW
│   ├── Migration_007_SeedEnhancedPrompts.sql  # NEW
│   └── Migration_008_ProcessStoredProcedures.sql # NEW
│
└── Templates/
    └── brd-template.docx           # Existing — used by export service
```

**Structure Decision**: Follows the existing single-project ASP.NET Core MVC structure. All new files are placed in the established directory conventions (Controllers/, Models/, Services/, Repositories/, Views/Chat/Partials/, wwwroot/js/, Scripts/). No new projects or solutions are introduced.

## Complexity Tracking

No constitution violations to justify — constitution is unpopulated.

| Decision | Rationale | Simpler Alternative Rejected Because |
| -------- | --------- | ------------------------------------ |
| 6 new DB tables | Process hierarchy requires relational structure | JSON blobs lose queryability and relational integrity |
| Hybrid audit (local + AI) | Deterministic checks don't need AI; semantic checks require it | All-AI is slower and less reliable for simple checks; all-local can't do semantic analysis |
| Template-based DOCX export | Must match org's exact BRS formatting | Programmatic-only generation can't reliably reproduce complex styles |
