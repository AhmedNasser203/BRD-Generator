# Research: BRS Agent Revamp

**Feature**: 004-brs-agent-revamp  
**Date**: 2026-04-07

## R1: Hierarchical Process Data Model — Extend vs. Replace Existing Tables

**Decision**: Extend the existing schema by adding new tables (DocumentProcesses, ProcessActivities, ActivityBusinessRules, ActivityScreenFields, ActivitySystemMessages) that reference DocumentInstances. Keep all existing tables (Templates, Sections, Fields, Sessions, GeneratedDocuments, GeneratedFields) untouched.

**Rationale**: The existing system already stores flat field values (GeneratedFields) and dynamic child fields (DynamicFields). The process hierarchy is a fundamentally different structure — processes contain activities which contain rules/fields/messages — and cannot be shoehorned into the flat field model. New tables with FK relationships preserve the existing wizard flow for non-process sections while adding dedicated storage for the complex process hierarchy.

**Alternatives considered**:
- Storing process data as JSON blobs in GeneratedFields: Rejected because it loses queryability, makes partial updates expensive, and prevents relational integrity.
- Replacing the existing FieldValues model entirely with a unified hierarchical model: Rejected due to massive rework of working features (brief-to-document, versioning, quality scoring) and high risk.

## R2: Enhanced Prompts Storage — New Columns vs. Separate Table

**Decision**: Add columns to the existing SectionFields table (EnhancedPrompt, ModelHint, ValidationRules, ExampleOutput, OutputFormat) rather than creating a separate prompts table.

**Rationale**: There is a 1:1 relationship between a field and its enhanced prompt. The existing Fields table already has a Prompt column, ContentTemplate, and ProcessingInstructions. Adding columns keeps the relationship obvious, avoids JOINs, and aligns with the existing Dapper patterns that hydrate full field definitions in a single query.

**Alternatives considered**:
- Separate FieldPrompts table with FK to Fields: Rejected because the 1:1 relationship makes a separate table unnecessarily complex and adds a JOIN to every field load query.
- Storing prompts in a NoSQL/document store: Rejected as overkill; SQL Server JSON columns already serve flexible schema needs in this project.

## R3: Process Editor UI — Separate Views vs. Integrated Wizard Step

**Decision**: Implement the process editor as a dedicated section within the existing wizard flow, accessible when the analyst reaches the "Business Processes" section. The editor opens inline within the wizard (not a separate page) using partial views and AJAX, consistent with the current _MainDocument.cshtml approach.

**Rationale**: The existing wizard uses a section rail (_Sidebar) with progress tracking. Making the process editor a wizard section keeps the navigation model consistent. The existing DynamicFields pattern shows how complex sub-structures are already handled within the wizard flow. A completely separate page would break the linear document-building experience.

**Alternatives considered**:
- Standalone /ProcessEditor page with its own navigation: Rejected because it would break the wizard metaphor and require duplicating session/context management.
- Modal-based process editing: Rejected because the process hierarchy is too deep for modal UIs (process → activity → rules/fields/messages).

## R4: Mermaid Diagram Rendering — Client-Side vs. Server-Side

**Decision**: Use Mermaid.js for client-side rendering in the editor, and a Mermaid-to-image conversion service (Mermaid.ink or a self-hosted mermaid-cli) for DOCX export.

**Rationale**: Client-side rendering provides instant preview feedback as the analyst edits flow diagrams. For DOCX export, images must be embedded since Word doesn't support Mermaid natively. The two approaches serve different needs and are complementary.

**Alternatives considered**:
- Server-side only (render to PNG for both preview and export): Rejected because it adds latency to the preview cycle and requires server-side headless browser.
- SVG embedding in DOCX: Rejected because Word's SVG support is inconsistent, especially for complex diagrams.

## R5: DOCX Import Parsing Strategy

**Decision**: Use OpenXml (already referenced as Syncfusion DocIO in the project) to parse uploaded .docx files. Build a two-pass parser: (1) structural pass to identify sections by heading styles and table patterns, (2) content extraction pass to populate the data model. Ambiguous or unrecognized content is flagged for analyst review rather than silently dropped.

**Rationale**: BRS documents follow a semi-standardized template with recognizable patterns (numbered headings, activity tables with specific columns like "Activity Code", "Business Rules"). A rule-based parser targeting these patterns is more reliable than AI-based extraction for structured tables. AI can assist with classifying ambiguous free-text sections.

**Alternatives considered**:
- Pure AI-based extraction (send full document to n8n): Rejected because structured tables require precise extraction that LLMs handle unreliably (row/column misalignment). Also exceeds token limits for large documents.
- Manual mapping (user tags each section during import): Rejected as too labor-intensive and defeats the purpose of import automation.

## R6: Quality Audit — Client-Side Checks vs. AI-Powered Audit

**Decision**: Hybrid approach. Implement deterministic checks locally (code uniqueness, sequential numbering, Mermaid syntax validation, mandatory field completeness) and use n8n AI for semantic checks (objective-process alignment, contradiction detection, consistency analysis).

**Rationale**: Deterministic checks are fast, reliable, and don't consume AI tokens. Semantic checks require understanding natural language relationships between document sections, which AI excels at. The hybrid approach keeps the audit fast (local checks return instantly) while still catching subtle issues.

**Alternatives considered**:
- All-AI audit: Rejected because simple checks (duplicate codes, empty fields) don't need AI and would be slower and less reliable.
- All-local audit: Rejected because semantic consistency (e.g., "does this process fulfill objective #3?") requires NLU capabilities.

## R7: API Design — REST Controllers vs. SignalR Extension

**Decision**: Use REST API controllers for CRUD operations (processes, activities, rules, fields, messages) and SignalR for real-time AI processing notifications (enhancement progress, generation status). This matches the existing pattern where ChatController handles REST and ChatHub handles real-time events.

**Rationale**: The existing codebase already establishes this pattern. REST is appropriate for synchronous CRUD (create/update/delete a process), while SignalR handles the asynchronous AI processing lifecycle. Adding SignalR events for process-related AI operations integrates naturally with the existing ChatHub.

**Alternatives considered**:
- All-SignalR (like the current field processing flow): Rejected for CRUD because SignalR lacks built-in HTTP semantics (status codes, content negotiation) and makes debugging harder.
- Separate ProcessHub: Rejected because it would require additional connection management; extending ChatHub with process events is simpler.

## R8: Concurrency Model for AI Processing in Process Builder

**Decision**: Reuse the existing BackgroundAiProcessor pattern with SemaphoreSlim(3) for activity generation. Queue AI requests (activity generation, field enhancement, diagram generation) through the existing AiProcessingQueue table with priority ordering.

**Rationale**: The existing BackgroundAiProcessor already handles concurrent AI requests with retry logic, progress tracking via SignalR, and database persistence. Activity generation is analogous to field enhancement — it sends context to n8n and receives structured JSON. Reusing the pattern reduces code duplication and maintains consistent behavior.

**Alternatives considered**:
- Dedicated background service with its own queue: Rejected as unnecessary duplication of the existing processing pipeline.
- Synchronous processing (await AI response inline): Rejected because activity generation uses the heavy model and can take 30+ seconds, which would block the UI.

## R9: Auto-Save Strategy

**Decision**: Implement client-side debounced save (2-second delay after last keystroke) for individual field edits, plus periodic full-save every 30 seconds matching the existing AutoSaveInterval configuration. Use the existing GeneratedFields update endpoints for field saves and new process-specific endpoints for process data.

**Rationale**: The existing config already defines a 30-second AutoSaveInterval. Field-level saves are already implemented for the wizard. Extending this to process editor fields with debouncing prevents data loss without excessive API calls.

**Alternatives considered**:
- Server-sent save triggers (SignalR push to save): Rejected as overly complex and backwards; the client knows when data changes.
- Local storage with batch sync: Rejected because the existing pattern is direct DB persistence, and mixing storage strategies adds complexity.

## R10: DOCX Export — Template-Based vs. Programmatic Generation

**Decision**: Template-based generation using Syncfusion DocIO (already a project dependency). Maintain a .docx template file with placeholder bookmarks/content controls that the export service populates. For dynamic content (variable number of processes/activities), use programmatic table/section insertion within the template structure.

**Rationale**: The project already uses Syncfusion DocIO and has a template at Templates/brd-template.docx. Template-based generation ensures the output matches the organization's exact formatting standards. Programmatic insertion handles the variable-length sections (processes, activities) that templates alone can't cover.

**Alternatives considered**:
- Pure programmatic generation (build DOCX from scratch): Rejected because matching complex formatting (headers, footers, styles, logos) programmatically is error-prone and harder to maintain.
- HTML-to-DOCX conversion: Rejected because HTML → DOCX converters produce inconsistent formatting, especially for RTL Arabic content and complex tables.
