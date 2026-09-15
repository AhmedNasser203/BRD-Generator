# Research: Simplified BRS Builder

**Branch**: `005-simplify-brs-builder` | **Date**: 2026-04-08

## Decision 1: Frontend UI Framework

**Decision**: Adopt Bootstrap 5.1.0 for all wizard components, light-only theme, remove dark mode.

**Rationale**:
- Bootstrap 5.1.0 is already installed locally at `/wwwroot/lib/bootstrap/dist/` but completely unused
- Current CSS is 6,861 lines of custom styling with a custom component system — maintenance burden
- Bootstrap 5.1.0 includes RTL support (`bootstrap.rtl.min.css`) critical for Arabic content
- jQuery 3.7.1 already loaded — Bootstrap 5 works with jQuery but doesn't require it
- The wizard has 306+ jQuery calls in document-app.js — migration to Bootstrap components is incremental, jQuery stays

**Alternatives considered**:
- Tailwind CSS: Would require build tooling (no npm/bundler in project), rejected for complexity
- Keep custom CSS + polish: Too much effort to bring 6,861 lines to professional quality
- Premium Bootstrap theme (AdminLTE/Tabler): Adds unnecessary complexity; clean Bootstrap 5 with custom variables is sufficient

**Migration strategy**:
1. Reference Bootstrap CSS and JS in `_Head.cshtml` (from local `/lib/bootstrap/`)
2. Remove dark mode CSS variables and `theme-toggle.js`
3. Incrementally replace custom component classes with Bootstrap equivalents
4. Keep custom CSS only for BRS-specific components not covered by Bootstrap
5. Use Bootstrap RTL variant for Arabic support

## Decision 2: DOCX Generation Approach

**Decision**: Use pre-designed .docx template files with placeholder regions, populated by Syncfusion DocIO.

**Rationale**:
- Current `DocxGeneratorService.cs` builds formatting programmatically (830 lines) — results don't match reference BRS documents
- Reference documents have complex formatting: professional cover pages, styled headers/footers, specific table styles, section numbering, logos
- Recreating this in code is fragile and hard to maintain
- Syncfusion DocIO supports Mail Merge and content control replacement from template files
- Template-based approach lets administrators update document design without code changes

**Alternatives considered**:
- Keep programmatic generation + improve styling: Fragile, hard to match exact reference formatting
- Use OpenXML SDK directly: Lower-level than Syncfusion, more code needed
- Export from HTML/Markdown: Loses precise formatting control

**Implementation approach**:
1. Create a master .docx template from reference BRS documents with:
   - Cover page with `{{ProjectName}}`, `{{Date}}`, `{{Version}}` placeholders
   - Pre-styled section heading styles (Heading1, Heading2, Heading3)
   - Pre-styled table templates for different content types
   - Professional headers/footers with page numbers
   - TOC placeholder
2. Refactor `DocxGeneratorService` to:
   - Load the template file
   - Navigate sections and populate placeholders
   - Clone pre-styled table templates for dynamic content
   - Preserve all template formatting

## Decision 3: Brief Generation Removal Scope

**Decision**: Remove `BriefToDocumentService` entirely. Keep `BackgroundAiProcessor` for per-field AI enrichment.

**Rationale**:
- `BriefToDocumentService.GenerateFromBriefAsync()` calls `/webhook/brief-to-document` to generate ALL fields at once
- Then `BackgroundAiProcessor` re-processes each field individually — redundant two-phase approach
- New flow: user enters each field manually → per-field AI enrichment via `BackgroundAiProcessor`
- The n8n endpoint `webhook/brief-to-document` is no longer needed

**What to remove**:
- `BriefToDocumentService.cs` (entire file)
- `ChatHub.GenerateFromBrief()` method
- `ChatController.GenerateFromBrief()` endpoint
- Brief-related UI elements in `document-app.js` (brief input modal, generation progress)
- `BriefGeneratorEndpoint` from `N8nSettings`
- `TemplateStructurePayload` and related parsing classes
- Brief-related SignalR events: `BriefGenerationProgress`, `BriefGenerationComplete`

**What to keep**:
- `BackgroundAiProcessor` — processes fields with per-field prompts via `/webhook/document-field-processor`
- `ContextBuilderService` — builds cross-field context for consistency
- `N8nService.ProcessDocumentFieldWithContextAsync()` — core field processing
- All process/activity generation endpoints

## Decision 4: Business Process Sub-Wizard UX

**Decision**: Build a nested wizard-within-wizard for the Business Processes section.

**Rationale**:
- Current data model already supports the full hierarchy: `DocumentProcesses` → `ProcessActivities` → `ActivityBusinessRules` / `ActivityScreenFields` / `ActivitySystemMessages`
- Stored procedures exist for CRUD: `GetProcessesBySessionId`, `GetActivityWithDetails`, sort order management
- n8n endpoints exist for activity generation (`/webhook/process-activity-generator`) and flow diagrams (`/webhook/flow-diagram-generator`)
- The challenge is UX — presenting this 3-level hierarchy without overwhelming users

**UX approach**:
1. **Process List View** — shows all processes with add/edit/reorder controls
2. **Process Detail View** — title, description (with AI enrich), activity list, flow diagram
3. **Activity Detail View** — form with tabs for: details, business rules, screen fields, system messages
4. Each level has its own AI enrichment button using dedicated prompts
5. Navigation breadcrumb: Processes → Process Name → Activity Name

## Decision 5: System Prompt Storage and Enhancement

**Decision**: Leverage existing `Fields.Prompt`, `Fields.EnhancedPrompt`, `Fields.ModelHint` columns. Add admin UI for viewing/editing.

**Rationale**:
- `Migration_009_SeedEnhancedPrompts.sql` and `Migration_010_SeedAllBrsPrompts.sql` already seed comprehensive prompts
- Fields already have: `EnhancedPrompt` (nvarchar(max)), `ModelHint` (light/heavy), `ExampleOutput`, `OutputFormat`
- Template has `SystemPrompt` and `BriefPrompt` columns
- No schema changes needed — just improve prompt content quality and add management UI

**Prompt quality improvement plan**:
- Review and enhance each field's `EnhancedPrompt` with:
  - Stronger role definition
  - Output format specification
  - Quality criteria
  - Example output
  - Cross-field consistency rules
- Add prompts for business process sub-elements that may be missing

## Decision 6: Word Template Design

**Decision**: Create a professional .docx template based on the reference BRS documents in `_Files/documents/`.

**Template structure**:
1. **Cover page** — logo area, project name, date, version, document type
2. **Revision history page** — change log table, review table, approval table
3. **Table of contents** — auto-generated from heading styles
4. **Section templates** — pre-styled heading levels, paragraph styles
5. **Table templates** — multiple styles for:
   - Simple 2-column numbered lists (assumptions, out-of-scope)
   - Multi-column data tables (user roles, screen fields)
   - Activity card tables (vertical key-value layout)
   - Business rules tables (numbered with codes)
6. **Headers/footers** — document title, page numbers, version

**Placeholder conventions**:
- `{{ProjectName}}`, `{{Date}}`, `{{Version}}` — cover page
- `{{TOC}}` — table of contents insertion point
- `{{Content}}` — main body insertion point
- Section content injected programmatically after body marker
