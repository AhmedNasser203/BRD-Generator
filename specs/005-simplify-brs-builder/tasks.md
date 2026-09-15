# Tasks: Simplified BRS Builder with Field-by-Field AI Enrichment

**Input**: Design documents from `/specs/005-simplify-brs-builder/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/

**Tests**: Manual integration testing only (no test framework configured). No test tasks included.

**Organization**: Tasks are grouped by user story to enable independent implementation and testing of each story.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (e.g., US1, US2, US3)
- Include exact file paths in descriptions

## Phase 1: Setup (Code Cleanup)

**Purpose**: Remove dead code and files that are no longer needed before any feature work begins.

- [X] T001 [P] Delete brief generation service file entirely: DocumentAiGenerator/Services/BriefToDocumentService.cs
- [X] T002 [P] Delete theme toggle script file entirely: DocumentAiGenerator/wwwroot/js/theme-toggle.js
- [X] T003 [P] Remove `BriefGeneratorEndpoint` from `N8nSettings` section in DocumentAiGenerator/appsettings.json

---

## Phase 2: Foundational (Bootstrap 5 Activation + UI Shell)

**Purpose**: Activate Bootstrap 5, remove dark mode, and rebuild the core wizard UI shell. ALL user stories depend on this phase.

**CRITICAL**: No user story work can begin until this phase is complete.

- [X] T004 Add Bootstrap 5 RTL CSS reference (`/lib/bootstrap/dist/css/bootstrap.rtl.min.css`) in DocumentAiGenerator/Views/Chat/_Head.cshtml; remove animations.css link if unused
- [X] T005 Add Bootstrap 5 JS bundle reference (`/lib/bootstrap/dist/js/bootstrap.bundle.min.js`) in DocumentAiGenerator/Views/Chat/_Scripts.cshtml; remove theme-toggle.js script tag and inline theme initialization code
- [X] T006 Remove dark mode CSS variables (`[data-theme="dark"]` block and `@media (prefers-color-scheme: dark)` block) and component styles that Bootstrap replaces from DocumentAiGenerator/wwwroot/css/styles.css; keep BRS-specific overrides only
- [X] T007 Rebuild wizard layout shell with Bootstrap 5 components: `list-group` for sidebar items, `nav-tabs` for input/preview tabs, `card` for field wrappers, `form-control`/`form-label`/`form-text` for fields, `btn` variants for actions, `progress` for completion bars in DocumentAiGenerator/Views/Chat/_MainDocument.cshtml
- [X] T008 [P] Rebuild sidebar with Bootstrap `list-group`, `badge`, `progress`, `text-muted` utilities in DocumentAiGenerator/Views/Chat/_Sidebar.cshtml
- [X] T009 [P] Convert modals to Bootstrap modal pattern (`modal`, `modal-dialog`, `modal-content`) in DocumentAiGenerator/Views/Chat/_ModalsAndContextMenus.cshtml
- [X] T010 Update DOM references for changed class names and replace custom toast/modal logic with Bootstrap APIs (`bootstrap.Modal`, `bootstrap.Toast`) in DocumentAiGenerator/wwwroot/js/document-app.js

**Checkpoint**: Bootstrap 5 UI shell active, light-only theme, no dark mode. All components render with consistent Bootstrap styling, RTL Arabic layout works.

---

## Phase 3: User Story 1 - Quick BRS Creation Without Brief Generation (Priority: P1) MVP

**Goal**: User enters project name and selects template -> wizard opens immediately with empty fields. No brief generation step.

**Independent Test**: Create a new BRS, enter only a project name and select a template, confirm the wizard opens immediately with all sections in "not started" state and no pre-populated content.

### Implementation for User Story 1

- [X] T011 [US1] Remove `GenerateFromBrief()` method and brief-related SignalR event emissions (`BriefGenerationProgress`, `BriefGenerationComplete`) from DocumentAiGenerator/Hubs/ChatHub.cs; modify `StartSession()` to create session, initialize wizard state, and emit `SessionStarted` + `WizardStateUpdated` immediately without brief step
- [X] T012 [US1] Remove `GenerateFromBrief()` endpoint (POST `/document-sessions/{sessionId}/generate-from-brief`) from DocumentAiGenerator/Controllers/ChatController.cs; modify `CreateSession()` to return wizard state in response body per api-endpoints.md contract
- [X] T013 [P] [US1] Remove `GenerateFromBriefAsync()` method and `TemplateStructurePayload` class from DocumentAiGenerator/Services/N8nService.cs
- [X] T014 [P] [US1] Remove brief-related DTOs (`GenerateFromBriefRequest`, `BriefGenerationResult`, `TemplateStructurePayload`, and any related models) from DocumentAiGenerator/Models/DocumentDocumentsModels.cs
- [X] T015 [US1] Remove brief input modal/form, `generateFromBrief()` method, `onBriefGenerationComplete()` handler, and brief generation progress indicators from DocumentAiGenerator/wwwroot/js/document-app.js
- [X] T016 [US1] Ensure `InitializeWizardStateAsync()` works standalone without brief pre-population — verify it creates empty wizard state with all selected sections in "not_started" status in DocumentAiGenerator/Services/WizardStateService.cs

**Checkpoint**: New BRS creation -> wizard opens instantly, all sections "not started", no brief UI visible. Matches FR-001, FR-002, FR-003.

---

## Phase 4: User Story 2 - Field-by-Field AI Enrichment (Priority: P1)

**Goal**: Each field independently enriched with strong prompts, showing original vs AI output with accept/edit/regenerate/revert controls.

**Independent Test**: Enter rough text into any single field, submit it, verify the AI returns an enriched version; see original vs enhanced side-by-side; accept, edit, or revert.

### Implementation for User Story 2

- [X] T017 [US2] Add split-view UI for each field: left panel shows user's original input, right panel shows AI-enriched output; add accept/edit/regenerate/revert action buttons per field in DocumentAiGenerator/wwwroot/js/document-app.js
- [X] T018 [US2] Add per-field Bootstrap `spinner-border` progress indicator during AI processing; ensure field remains editable while AI processes in background in DocumentAiGenerator/wwwroot/js/document-app.js
- [X] T019 [US2] Add supporting CSS for split-view layout, field action button group, AI processing state indicators, and accepted/pending visual states in DocumentAiGenerator/wwwroot/css/styles.css
- [X] T020 [P] [US2] Verify `ContextBuilderService` includes AI-enriched values (from `GeneratedFields.AiEnhancedValue`) from previously completed fields when building context for new field enrichment in DocumentAiGenerator/Services/ContextBuilderService.cs
- [X] T021 [P] [US2] Verify `BackgroundAiProcessor` uses `EnhancedPrompt` from field definition (not basic `Prompt`) and passes full context from `ContextBuilderService` correctly in DocumentAiGenerator/Services/BackgroundAiProcessor.cs

**Checkpoint**: Enter text in field -> AI enriches -> see original vs enhanced side-by-side -> accept/edit/revert works. Matches FR-004 through FR-008.

---

## Phase 5: User Story 3 - Business Process Sub-Wizard (Priority: P1)

**Goal**: Guided nested wizard for Process -> Activity -> Business Rules -> Screen Fields -> System Messages, with AI enrichment at each level.

**Independent Test**: Create a single business process with 2-3 activities, each having business rules and screen fields; verify AI enriches each level; flow diagram generates; breadcrumb navigation works.

### Implementation for User Story 3

- [X] T022 [US3] Add HTML template regions for process list view, process detail view, and activity detail view (with tabbed sub-sections) in DocumentAiGenerator/Views/Chat/_MainDocument.cshtml
- [X] T023 [US3] Build process list view component: renders `DocumentProcesses` with add/edit/delete/reorder controls using Bootstrap `list-group`, `card`, `btn-group` in DocumentAiGenerator/wwwroot/js/process-editor.js
- [X] T024 [US3] Build process detail form: title input, description textarea with AI enrich button, activity list with add/edit/delete/reorder, flow diagram preview area using Bootstrap `card`, `form-control`, `accordion` in DocumentAiGenerator/wwwroot/js/process-editor.js
- [X] T025 [US3] Build activity detail form with Bootstrap `nav-tabs`: Tab 1 Details (code, title, role, inputs, outputs, description), Tab 2 Business Rules (table editor with BR-XXX codes), Tab 3 Screen Fields (table editor with FLD-XXX codes, type, mandatory, validation, linked messages), Tab 4 System Messages (table editor with MSG-XXX codes, type, channel) in DocumentAiGenerator/wwwroot/js/process-editor.js
- [X] T026 [US3] Add AI enrich button at each hierarchy level — process description, activity details, business rules, screen fields, system messages — each calling n8n with the level's dedicated prompt via existing endpoints (`/webhook/process-activity-generator`, `/webhook/document-field-processor`) in DocumentAiGenerator/wwwroot/js/process-editor.js
- [X] T027 [US3] Add flow diagram generation: after activities are defined, call `/webhook/flow-diagram-generator`, render returned Mermaid syntax in a preview panel using Mermaid.js 10 in DocumentAiGenerator/wwwroot/js/mermaid-renderer.js
- [X] T028 [US3] Add breadcrumb navigation component: Processes -> [Process Name] -> [Activity Name] for sub-wizard hierarchy navigation in DocumentAiGenerator/wwwroot/js/process-editor.js
- [X] T029 [US3] Add supporting CSS for process list cards, activity tabs, breadcrumb styling, flow diagram container, and table editor components in DocumentAiGenerator/wwwroot/css/styles.css

**Checkpoint**: Create process with 3 activities -> each with rules and screen fields -> all levels AI-enrichable -> flow diagram generated -> breadcrumb navigation works. Matches FR-009 through FR-016.

---

## Phase 6: User Story 4 - System Prompt Management and Visibility (Priority: P2)

**Goal**: Admins can view and edit field prompts; users can see what AI instructions are used for each field.

**Independent Test**: Navigate to prompt management view, view any field's system prompt, edit one, confirm next AI enrichment uses the updated prompt.

### Implementation for User Story 4

- [X] T030 [US4] Create `AdminController` with `GetTemplatePrompts()` (GET `/admin/templates/{templateId}/prompts`), `GetFieldPrompt()` (GET `/admin/fields/{fieldId}/prompt`), and `UpdateFieldPrompt()` (PUT `/admin/fields/{fieldId}/prompt`) endpoints per api-endpoints.md contract in DocumentAiGenerator/Controllers/AdminController.cs
- [X] T031 [US4] Add methods to existing `PromptRepository` for reading all field prompts by template (with section grouping) and updating `Fields.EnhancedPrompt`, `ModelHint`, `ExampleOutput`, `OutputFormat` via Dapper in DocumentAiGenerator/Repositories/PromptRepository.cs
- [X] T032 [US4] Create prompt management UI: tree view of Template -> Sections -> Fields, each showing prompt text with inline edit capability in DocumentAiGenerator/Views/Admin/Prompts.cshtml (new view) or as a section within the existing wizard
- [X] T033 [US4] Add "View AI Instructions" button on each field form that opens a read-only Bootstrap modal showing the field's `EnhancedPrompt`, `ModelHint`, `ExampleOutput`, and `OutputFormat` in DocumentAiGenerator/wwwroot/js/document-app.js

**Checkpoint**: Navigate to prompt admin -> view all prompts -> edit one -> next AI enrichment uses updated prompt. Matches FR-017 through FR-019.

---

## Phase 7: User Story 5 - Progressive Document Assembly & DOCX Generation (Priority: P2)

**Goal**: Review screen assembles all sections; generated DOCX matches reference BRS formatting using a pre-designed Word template.

**Independent Test**: Complete at least 2 sections with AI enrichment, navigate to review screen, verify all content appears assembled; generate DOCX and compare side-by-side with reference BRS documents.

### Implementation for User Story 5

- [X] T034 [US5] Create professional Word template based on reference BRS documents (`_Files/documents/`) with: cover page ({{ProjectName}}, {{Date}}, {{Version}} placeholders), revision history page, TOC placeholder, pre-styled Heading1/Heading2/Heading3, table styles for different content types, RTL formatting, headers/footers with page numbers in DocumentAiGenerator/Templates/brs-template.docx
- [X] T035 [US5] Rewrite `GenerateDocxAsync()` to: (1) load template from `Templates/brs-template.docx`, (2) replace cover page placeholders, (3) navigate to body section and inject content using template's heading/paragraph styles, (4) clone template table styles for structured data in DocumentAiGenerator/Services/DocxGeneratorService.cs
- [X] T036 [US5] Rewrite `AppendMarkdownTable()`, `AppendObjectArrayAsTable()`, `AppendActivityCards()` to use template-defined table styles instead of programmatic styling in DocumentAiGenerator/Services/DocxGeneratorService.cs
- [X] T037 [US5] Rewrite `AppendProcedureInstances()` to render business processes with Heading2 for process title, Heading3 for activities, numbered activity cards, BR-XXX coded rules tables, FLD-XXX screen field tables, MSG-XXX system message tables in DocumentAiGenerator/Services/DocxGeneratorService.cs
- [X] T038 [US5] Implement TOC generation using template's pre-defined TOC field; ensure heading styles trigger correct TOC entries in DocumentAiGenerator/Services/DocxGeneratorService.cs
- [X] T039 [P] [US5] Add `DocxSettings.TemplatePath` configuration pointing to `Templates/brs-template.docx` in DocumentAiGenerator/appsettings.json
- [X] T040 [US5] Enhance review screen to show all sections assembled in order with completion percentages, original vs enriched content, and click-to-navigate back to any section for editing in DocumentAiGenerator/wwwroot/js/document-app.js

**Checkpoint**: Generate DOCX from test session -> compare side-by-side with reference BRS document -> formatting matches. Review screen shows full document assembly with navigation. Matches FR-020, FR-021, FR-025 through FR-030.

---

## Phase 8: Polish & Cross-Cutting Concerns

**Purpose**: Strengthen AI prompt quality, clean up CSS, and validate end-to-end flow.

- [X] T041 [P] Review and strengthen `EnhancedPrompt` for all standard BRS fields (BUSINESS_NEED, OBJECTIVES, DOCUMENT_SCOPE, OUT_OF_SCOPE, ASSUMPTIONS, TERMS_DEFINITIONS, USER_ROLES_TABLE) with clear role definitions, output format specifications, quality criteria, example outputs, and cross-field consistency rules via SQL migration script in DocumentAiGenerator/Scripts/
- [X] T042 [P] Add/improve prompts for business process sub-elements (process description enrichment, activity detail enrichment, business rules generation, screen field table generation, system messages generation) via SQL migration script in DocumentAiGenerator/Scripts/
- [X] T043 [P] Update `Templates.SystemPrompt` with stronger template-level context that frames the overall BRS document purpose and quality expectations via SQL migration script in DocumentAiGenerator/Scripts/
- [X] T044 Clean up unused CSS rules from DocumentAiGenerator/wwwroot/css/styles.css using browser DevTools coverage analysis; remove custom component styles fully replaced by Bootstrap
- [X] T045 Run quickstart.md validation: verify full end-to-end flow per specs/005-simplify-brs-builder/quickstart.md verification criteria

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: No dependencies - can start immediately. Pure file deletions and config cleanup.
- **Foundational (Phase 2)**: Depends on Setup completion - BLOCKS all user stories.
- **User Story 1 (Phase 3)**: Depends on Foundational (Phase 2) completion.
- **User Story 2 (Phase 4)**: Depends on US1 (Phase 3) — needs wizard with fields active.
- **User Story 3 (Phase 5)**: Depends on US1 (Phase 3) — needs wizard working, independent of US2.
- **User Story 4 (Phase 6)**: Depends on Foundational (Phase 2) only — independent of US1/US2/US3.
- **User Story 5 (Phase 7)**: Depends on US1 (Phase 3) and benefits from US3 (Phase 5) for business process rendering.
- **Polish (Phase 8)**: Depends on all user stories being complete.

### User Story Dependencies

- **US1 (P1)**: Foundation only. MVP target. No other story dependencies.
- **US2 (P1)**: Depends on US1 (wizard must be open with fields to enrich).
- **US3 (P1)**: Depends on US1 (wizard must be open). Independent of US2.
- **US4 (P2)**: Foundation only. Can run in parallel with US1/US2/US3.
- **US5 (P2)**: Depends on US1. Best done after US3 (needs business process content for DOCX testing).

### Dependency Graph

```
Phase 1 (Setup)
    |
Phase 2 (Foundational)
    |
    +---> Phase 3 (US1 - Quick Creation) [MVP]
    |         |
    |         +---> Phase 4 (US2 - Field Enrichment)
    |         |
    |         +---> Phase 5 (US3 - Business Processes)
    |         |         |
    |         +---------+---> Phase 7 (US5 - Assembly & DOCX)
    |
    +---> Phase 6 (US4 - Prompt Management) [independent]
    |
    All -----> Phase 8 (Polish)
```

### Within Each User Story

- HTML template regions before JavaScript component code
- Backend changes (Hub/Controller/Service) before frontend changes
- Core functionality before polish (CSS, edge cases)
- Verify tasks ([P] marked) can run alongside implementation tasks

### Parallel Opportunities

- All Phase 1 tasks (T001-T003) can run in parallel
- T008 and T009 (sidebar + modals) can run in parallel within Phase 2
- T013 and T014 (N8nService + DTOs cleanup) can run in parallel within US1
- T020 and T021 (verify context + verify processor) can run in parallel within US2
- US4 (Phase 6) can run entirely in parallel with US2 and US3
- T041, T042, T043 (prompt SQL migrations) can all run in parallel within Polish phase

---

## Parallel Example: User Story 1

```bash
# After Phase 2 completes, launch parallel cleanup:
Task T013: "Remove GenerateFromBriefAsync() from N8nService.cs"
Task T014: "Remove brief DTOs from DocumentDocumentsModels.cs"

# Then sequential backend changes:
Task T011: "Modify ChatHub.cs StartSession() and remove GenerateFromBrief()"
Task T012: "Modify ChatController.cs CreateSession() and remove brief endpoint"

# Then frontend:
Task T015: "Remove brief UI from document-app.js"
Task T016: "Verify WizardStateService standalone initialization"
```

## Parallel Example: User Story 3

```bash
# After US1 completes, start with HTML regions:
Task T022: "Add HTML template regions in _MainDocument.cshtml"

# Then build JS components sequentially (each depends on prior):
Task T023: "Process list view"
Task T024: "Process detail form"
Task T025: "Activity detail form with tabs"
Task T026: "AI enrich buttons at each level"
Task T027: "Flow diagram generation"
Task T028: "Breadcrumb navigation"

# CSS can run in parallel once components are defined:
Task T029: "Supporting CSS for process sub-wizard"
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Complete Phase 1: Setup (delete dead files)
2. Complete Phase 2: Foundational (Bootstrap 5 + UI shell)
3. Complete Phase 3: User Story 1 (remove brief, direct wizard)
4. **STOP and VALIDATE**: Create new BRS -> wizard opens instantly with empty fields
5. Deploy/demo if ready — users can now start building BRS documents immediately

### Incremental Delivery

1. Setup + Foundational -> Bootstrap 5 UI active, clean codebase
2. US1 -> Direct BRS creation works (MVP!)
3. US2 -> Field enrichment with split view + accept/revert (core value)
4. US3 -> Business process sub-wizard with full hierarchy (most complex section)
5. US4 -> Prompt management for admins (quality improvement enabler)
6. US5 -> Professional DOCX output + review screen (final delivery quality)
7. Polish -> Prompt quality + cleanup (ongoing improvement)

Each increment adds value without breaking previous stories.

---

## Notes

- [P] tasks = different files, no dependencies on incomplete tasks
- [Story] label maps task to specific user story for traceability
- No test tasks included — manual integration testing per quickstart.md
- Existing stored procedures and n8n webhooks are reused; no new backend infrastructure needed
- Existing PromptRepository.cs and ProcessRepository.cs provide data access patterns
- Bootstrap 5.1.0 is already installed locally at `/wwwroot/lib/bootstrap/dist/` — just needs activation
- Reference BRS documents in `_Files/documents/` are the formatting benchmark for DOCX generation
