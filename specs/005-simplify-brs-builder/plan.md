# Implementation Plan: Simplified BRS Builder with Field-by-Field AI Enrichment

**Branch**: `005-simplify-brs-builder` | **Date**: 2026-04-08 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/005-simplify-brs-builder/spec.md`

## Summary

Simplify the BRS builder by removing the two-phase brief generation approach in favor of a direct wizard where users enter each field and get individual AI enrichment. Rebuild the wizard UI with Bootstrap 5 (light-only, professional theme). Overhaul DOCX generation to use a pre-designed Word template matching reference BRS documents. Build a guided sub-wizard for the complex Business Processes section with its nested activities, business rules, and screen fields.

## Technical Context

**Language/Version**: C# 12 / .NET 8.0  
**Primary Dependencies**: ASP.NET Core MVC, SignalR 1.2.0, Dapper 2.1.66, Syncfusion DocIO, jQuery 3.7.1, Bootstrap 5.1.0 (already installed, to be activated), Mermaid.js 10  
**Storage**: SQL Server (DynamicDocumentsAssistant10), Dapper micro-ORM with stored procedures  
**Testing**: Manual integration testing (no test framework currently configured)  
**Target Platform**: Windows Server / IIS  
**Project Type**: Web application (ASP.NET Core MVC)  
**Performance Goals**: Field enrichment < 30 seconds, wizard interaction responsive  
**Constraints**: RTL Arabic support required, n8n must be running for AI features  
**Scale/Scope**: Single-user sessions, ~10 sections × ~5 fields per BRS, 3-5 business processes per document  

## Constitution Check

*GATE: Constitution is template-only (not project-specific). No gates to enforce.*

No violations. Proceeding.

## Project Structure

### Documentation (this feature)

```text
specs/005-simplify-brs-builder/
├── plan.md              # This file
├── spec.md              # Feature specification
├── research.md          # Phase 0 research findings
├── data-model.md        # Entity model (existing schema, no changes)
├── quickstart.md        # Getting started guide
├── contracts/
│   ├── api-endpoints.md # REST API contract
│   └── signalr-events.md # SignalR events contract
├── checklists/
│   └── requirements.md  # Spec quality checklist
└── tasks.md             # Phase 2 output (via /speckit.tasks)
```

### Source Code (repository root)

```text
DocumentAiGenerator/
├── Controllers/
│   ├── ChatController.cs           # MODIFY: Remove brief endpoint, add prompt admin
│   └── AdminController.cs          # NEW: Prompt management endpoints
├── Hubs/
│   └── ChatHub.cs                  # MODIFY: Remove GenerateFromBrief, simplify StartSession
├── Models/
│   └── DocumentDocumentsModels.cs  # MODIFY: Remove brief-related DTOs
├── Services/
│   ├── BriefToDocumentService.cs   # DELETE entirely
│   ├── DocxGeneratorService.cs     # REWRITE: Template-based generation
│   ├── WizardStateService.cs       # MODIFY: Simplify initialization
│   ├── ContextBuilderService.cs    # KEEP: Cross-field context building
│   ├── N8nService.cs               # MODIFY: Remove GenerateFromBriefAsync
│   └── BackgroundAiProcessor.cs    # KEEP: Per-field AI enrichment
├── Templates/
│   └── brs-template.docx           # NEW: Pre-designed Word template
├── Views/Chat/
│   ├── _Head.cshtml                # MODIFY: Add Bootstrap 5 CSS
│   ├── _MainDocument.cshtml        # REWRITE: Bootstrap 5 wizard UI
│   ├── _Sidebar.cshtml             # REWRITE: Bootstrap 5 sidebar
│   ├── _Scripts.cshtml             # MODIFY: Add Bootstrap JS, remove theme-toggle
│   └── _ModalsAndContextMenus.cshtml # REWRITE: Bootstrap 5 modals
├── wwwroot/
│   ├── css/styles.css              # REDUCE: BRS-specific overrides only
│   ├── js/document-app.js          # MODIFY: Remove brief UI, Bootstrap integration
│   └── js/theme-toggle.js          # DELETE entirely
└── appsettings.json                # MODIFY: Remove BriefGeneratorEndpoint
```

**Structure Decision**: Single ASP.NET Core MVC project. No structural changes — modifications within existing directories. One new file (`Templates/brs-template.docx`) and one new controller (`AdminController.cs`).

## Implementation Phases

### Phase 1: Remove Brief Generation + Simplify Creation (FR-001, FR-002, FR-003)

**Goal**: User enters project name → wizard opens immediately with empty fields.

| Step | File | Action | FR |
|------|------|--------|----|
| 1.1 | `Services/BriefToDocumentService.cs` | Delete entirely | FR-003 |
| 1.2 | `Hubs/ChatHub.cs` | Remove `GenerateFromBrief()` method. Modify `StartSession()` to skip brief step — create session, init wizard state, emit `SessionStarted` + `WizardStateUpdated` immediately | FR-001, FR-002 |
| 1.3 | `Controllers/ChatController.cs` | Remove `GenerateFromBrief()` endpoint. Modify `CreateSession()` to return wizard state in response | FR-003 |
| 1.4 | `Services/N8nService.cs` | Remove `GenerateFromBriefAsync()` method and `TemplateStructurePayload` class | FR-003 |
| 1.5 | `Models/DocumentDocumentsModels.cs` | Remove `GenerateFromBriefRequest`, `BriefGenerationResult`, `TemplateStructurePayload`, and related DTOs | FR-003 |
| 1.6 | `wwwroot/js/document-app.js` | Remove brief input modal/form, `generateFromBrief()` method, `onBriefGenerationComplete()`, progress indicators | FR-003 |
| 1.7 | `appsettings.json` | Remove `BriefGeneratorEndpoint` from `N8nSettings` | FR-003 |
| 1.8 | `Services/WizardStateService.cs` | Ensure `InitializeWizardStateAsync()` works standalone without brief pre-population | FR-002 |

**Verification**: Create new BRS → wizard opens instantly, all sections "not started", no brief UI visible.

### Phase 2: Bootstrap 5 UI Overhaul (FR-022, FR-023, FR-024)

**Goal**: Professional light-only wizard using Bootstrap 5 components.

| Step | File | Action | FR |
|------|------|--------|----|
| 2.1 | `Views/Chat/_Head.cshtml` | Add `<link>` to `/lib/bootstrap/dist/css/bootstrap.rtl.min.css` (RTL for Arabic). Remove animations.css if unused | FR-022 |
| 2.2 | `wwwroot/js/theme-toggle.js` | Delete entirely | FR-022 |
| 2.3 | `wwwroot/css/styles.css` | Remove dark mode CSS variables (`[data-theme="dark"]` block and `@media prefers-color-scheme` block). Remove component styles that Bootstrap replaces. Keep BRS-specific styles | FR-022 |
| 2.4 | `Views/Chat/_MainDocument.cshtml` | Rebuild wizard with Bootstrap components: `list-group` for sidebar items, `nav-tabs` for input/preview tabs, `card` for field wrappers, `form-control` / `form-label` / `form-text` for fields, `btn` variants for actions, `progress` for completion bars | FR-023 |
| 2.5 | `Views/Chat/_Sidebar.cshtml` | Rebuild with Bootstrap `list-group`, `badge`, `progress`, `text-muted` utilities | FR-023 |
| 2.6 | `Views/Chat/_ModalsAndContextMenus.cshtml` | Convert modals to Bootstrap modal pattern with `modal`, `modal-dialog`, `modal-content` | FR-024 |
| 2.7 | `Views/Chat/_Scripts.cshtml` | Add Bootstrap JS bundle (`/lib/bootstrap/dist/js/bootstrap.bundle.min.js`). Remove `theme-toggle.js` reference. Update inline init code to remove theme references | FR-022 |
| 2.8 | `wwwroot/js/document-app.js` | Update DOM references if class names changed. Replace custom toast/modal logic with Bootstrap APIs (`bootstrap.Modal`, `bootstrap.Toast`) | FR-024 |

**Verification**: Wizard renders with clean Bootstrap styling, light-only, all components consistent, RTL Arabic layout works.

### Phase 3: Template-Based DOCX Generation (FR-025–FR-030)

**Goal**: Generated documents match reference BRS formatting exactly.

| Step | File | Action | FR |
|------|------|--------|----|
| 3.1 | `Templates/brs-template.docx` | Create professional Word template based on reference documents (`_Files/documents/وثيقة تحليل نظام المخالفات 0.7 BRS*`). Include: cover page, TOC, section heading styles, table styles, headers/footers | FR-029 |
| 3.2 | `Services/DocxGeneratorService.cs` | Rewrite `GenerateDocxAsync()` to: (1) Load template from `Templates/brs-template.docx`, (2) Replace cover page placeholders, (3) Navigate to body section and inject content using template's heading/paragraph styles, (4) Clone template table styles for structured data, (5) Update TOC | FR-025, FR-029 |
| 3.3 | `Services/DocxGeneratorService.cs` | Rewrite `AppendMarkdownTable()`, `AppendObjectArrayAsTable()`, `AppendActivityCards()` to use template-defined table styles instead of programmatic styling | FR-026 |
| 3.4 | `Services/DocxGeneratorService.cs` | Rewrite `AppendProcedureInstances()` to render business processes with proper sub-headings (Heading2 for process title, Heading3 for activities), numbered activity cards, BR-XXX coded rules tables, FLD-XXX screen field tables | FR-027 |
| 3.5 | `Services/DocxGeneratorService.cs` | Ensure TOC generation works with template's pre-defined TOC field | FR-028 |
| 3.6 | `appsettings.json` | Add `DocxSettings.TemplatePath` pointing to `Templates/brs-template.docx` (or update existing) | FR-030 |

**Verification**: Generate DOCX from test session → compare side-by-side with reference BRS document → formatting matches.

### Phase 4: Business Process Sub-Wizard (FR-009–FR-016)

**Goal**: Guided nested wizard for Process → Activity → Rules → Screen Fields.

| Step | File | Action | FR |
|------|------|--------|----|
| 4.1 | `wwwroot/js/document-app.js` | Add process list view component: renders `DocumentProcesses` with add/edit/delete/reorder. Uses Bootstrap `list-group`, `card`, `btn-group` | FR-009 |
| 4.2 | `wwwroot/js/document-app.js` | Add process detail form: title input, description textarea (with AI enrich button), activity list, flow diagram preview. Bootstrap `card`, `form-control`, `accordion` | FR-010 |
| 4.3 | `wwwroot/js/document-app.js` | Add activity detail form with Bootstrap `nav-tabs`: Tab 1: Details (code, title, role, inputs, outputs, description), Tab 2: Business Rules (table editor), Tab 3: Screen Fields (table editor), Tab 4: System Messages (table editor) | FR-011, FR-012, FR-013, FR-014 |
| 4.4 | `wwwroot/js/document-app.js` | Add AI enrich button at each level: process description, activity details, business rules, screen fields, system messages. Each calls n8n with the level's dedicated prompt | FR-016 |
| 4.5 | `wwwroot/js/document-app.js` | Add flow diagram generation: after activities defined, call `/webhook/flow-diagram-generator`, render Mermaid output in preview | FR-015 |
| 4.6 | `wwwroot/js/document-app.js` | Add breadcrumb navigation: Processes → [Process Name] → [Activity Name] | FR-010 |
| 4.7 | `Views/Chat/_MainDocument.cshtml` | Add HTML template regions for process list, process detail, activity detail views | FR-010 |

**Verification**: Create process with 3 activities, each with rules and screen fields → all levels AI-enrichable → flow diagram generated → breadcrumb navigation works.

### Phase 5: Field-by-Field Enrichment Polish (FR-004–FR-008)

**Goal**: Each field independently enriched with strong prompts, showing original vs AI output.

| Step | File | Action | FR |
|------|------|--------|----|
| 5.1 | `wwwroot/js/document-app.js` | Enhance field form to show split view: left = user input, right = AI-enriched output. Add accept/edit/regenerate/revert buttons per field | FR-006 |
| 5.2 | `wwwroot/js/document-app.js` | Add per-field progress spinner (Bootstrap `spinner-border`) during AI processing. Field remains editable while processing | FR-007, FR-008 |
| 5.3 | `Services/ContextBuilderService.cs` | Verify context includes AI-enriched values from previously completed fields. No changes expected — already implemented | FR-005 |
| 5.4 | `Services/BackgroundAiProcessor.cs` | Verify field processing uses `EnhancedPrompt` from field definition. Ensure context is passed correctly | FR-004 |

**Verification**: Enter text in field → AI enriches → see original vs enhanced side-by-side → accept/edit/revert works.

### Phase 6: System Prompt Management (FR-017–FR-019)

**Goal**: Admins can view and edit field prompts.

| Step | File | Action | FR |
|------|------|--------|----|
| 6.1 | `Controllers/AdminController.cs` | NEW: Create controller with `GetTemplatePrompts()`, `GetFieldPrompt()`, `UpdateFieldPrompt()` endpoints | FR-018, FR-019 |
| 6.2 | `Repositories/` | Add repository methods for reading/updating `Fields.EnhancedPrompt`, `ModelHint`, `ExampleOutput`, `OutputFormat` | FR-019 |
| 6.3 | `Views/Admin/Prompts.cshtml` (or inline in wizard) | Create prompt management UI: tree view of Template → Sections → Fields, each showing prompt text with edit capability | FR-018 |
| 6.4 | `wwwroot/js/document-app.js` | Add "View AI Instructions" button on each field form that shows a read-only modal with the field's `EnhancedPrompt` | FR-018 |

**Verification**: Navigate to prompt admin → view all prompts → edit one → next AI enrichment uses updated prompt.

### Phase 7: Prompt Quality Enhancement (FR-017)

**Goal**: Strengthen all system prompts for maximum AI output quality.

| Step | File | Action | FR |
|------|------|--------|----|
| 7.1 | SQL migration | Review and update `EnhancedPrompt` for all standard BRS fields. Strengthen with: clear role definition, specific output format, quality criteria, example output, cross-field consistency rules | FR-017 |
| 7.2 | SQL migration | Add/improve prompts for business process sub-elements: process description, activity details, business rules generation, screen field table generation, system messages | FR-017 |
| 7.3 | SQL migration | Update `Templates.SystemPrompt` with stronger template-level context | FR-017 |

**Verification**: AI enrichment output for each field type produces professional, well-structured content requiring minimal editing.

## Complexity Tracking

No constitution violations to justify.

## Risk Areas

| Risk | Mitigation |
|------|-----------|
| Bootstrap migration breaks existing wizard functionality | Incremental migration — keep jQuery, replace CSS class-by-class |
| DOCX template doesn't render consistently across Word versions | Test with Microsoft Word and LibreOffice; use standard styles only |
| AI enrichment quality depends on prompt quality | Phase 7 dedicated to prompt improvement; admin UI enables iteration |
| Business process sub-wizard adds UX complexity | Breadcrumb navigation + Bootstrap accordion keeps hierarchy navigable |
| Large `styles.css` (6,861 lines) hard to prune | Use browser DevTools coverage to identify unused CSS; remove in stages |
