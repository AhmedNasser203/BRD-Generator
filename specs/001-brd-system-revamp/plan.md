# Implementation Plan: BRD System Production Revamp

**Branch**: `001-brd-system-revamp` | **Date**: 2026-03-20 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/001-brd-system-revamp/spec.md`

## Summary

Transform the existing Document AI Generator from a Markdown-based field-by-field document builder into a production-ready, intelligent BRD generation platform. The revamp addresses three critical gaps: (1) AI intelligence — adding cross-section context, contradiction detection, and gap analysis to the n8n workflows so the system outperforms generic ChatGPT for BRD creation; (2) Professional document export — implementing real Word (.docx) and PDF generation with TOC, headers/footers, corporate branding, and formatted tables; (3) Production resilience — adding versioning, quality scoring, graceful degradation, and organizational knowledge retention.

## Technical Context

**Language/Version**: C# 12 / .NET 8.0
**Primary Dependencies**: ASP.NET Core MVC, Dapper 2.1.66, AutoMapper 15.0.0, SignalR 1.2.0, Microsoft.Data.SqlClient 6.0.2
**Storage**: SQL Server (LocalDB — `DynamicDocumentsAssistant10`) via Dapper ORM
**Testing**: No test framework currently in place — will introduce xUnit + Moq
**Target Platform**: Windows server (IIS/Kestrel), n8n on localhost:5678
**Project Type**: Web application (ASP.NET Core MVC + REST API + SignalR)
**Performance Goals**: <5s per field AI enhancement, <60s document generation, 10 concurrent analysts
**Constraints**: n8n as workflow orchestrator (existing), OpenRouter as AI gateway (existing), SQL Server as database (existing)
**Scale/Scope**: 10-50 concurrent users, BRDs with 15-40 sections / 50-200 fields each, documents up to 10MB

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

No project-specific constitution has been defined (`.specify/memory/constitution.md` contains placeholder template only). All gates pass by default. Recommend defining a constitution before the next major feature to establish architectural principles.

## Project Structure

### Documentation (this feature)

```text
specs/001-brd-system-revamp/
├── plan.md              # This file
├── research.md          # Phase 0 output — technology decisions
├── data-model.md        # Phase 1 output — entity definitions
├── quickstart.md        # Phase 1 output — developer setup guide
├── contracts/           # Phase 1 output — API contracts
│   ├── api-endpoints.md
│   └── n8n-webhooks.md
└── tasks.md             # Phase 2 output (/speckit.tasks)
```

### Source Code (repository root)

```text
DocumentAiGenerator/
├── Configuration/
│   └── ChatConfiguration.cs
├── Controllers/
│   ├── AuthController.cs
│   ├── BookmarksController.cs
│   ├── ChatController.cs
│   ├── DocumentsController.cs          # Updated — binary DOCX/PDF download
│   └── QualityController.cs            # NEW — quality dashboard API
├── Extensions/
│   ├── ServiceCollectionExtensions.cs
│   └── SignalRExtensions.cs
├── Hubs/
│   └── ChatHub.cs
├── Middlewares/
│   └── DynamicDocumentsExceptionMiddleware.cs
├── Models/
│   ├── DocumentDocumentsModels.cs      # Updated — new DTOs for context, versioning, quality
│   └── Configuration.cs
├── Repositories/
│   ├── GeneratedDocumentRepository.cs  # Updated — versioning, binary storage
│   ├── QualityRepository.cs            # NEW — quality scores persistence
│   ├── KnowledgeBaseRepository.cs      # NEW — organizational knowledge
│   └── ... (existing repositories)
├── Services/
│   ├── DocxGeneratorService.cs         # NEW — Word document generation
│   ├── PdfExportService.cs             # NEW — PDF conversion
│   ├── ContextBuilderService.cs        # NEW — session context aggregation for AI
│   ├── QualityAnalysisService.cs       # NEW — BRD quality scoring
│   ├── VersioningService.cs            # NEW — document version management
│   ├── KnowledgeBaseService.cs         # NEW — organizational knowledge extraction
│   ├── DynamicDocumentGenerator.cs     # Updated — context-aware field processing
│   ├── N8nService.cs                   # Updated — new webhook endpoints, context passing
│   └── ... (existing services)
├── Templates/
│   └── brd-template.docx              # NEW — branded Word template
├── Views/
│   └── Chat/
│       └── Index.cshtml               # Updated — quality dashboard, version history UI
└── wwwroot/

_Files/n8n/
└── Document AI Generator.json         # Updated — context-aware multi-model workflow
```

**Structure Decision**: Extending the existing single-project ASP.NET Core MVC application. No new projects needed — all new services integrate into the existing DI container and repository pattern. New services follow the established pattern: interface + implementation registered in `ServiceCollectionExtensions.cs`.

## Complexity Tracking

No constitution violations to justify — the project maintains the existing single-project architecture and extends it with new services following established patterns.
