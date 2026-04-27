# Tasks: BRS Agent Revamp

**Input**: Design documents from `/specs/004-brs-agent-revamp/`
**Prerequisites**: plan.md, spec.md, data-model.md, contracts/api-endpoints.md, contracts/signalr-events.md, research.md

**Tests**: Tests are OPTIONAL - this feature uses manual integration testing via n8n and browser per spec.

**Organization**: Tasks are grouped by user story to enable independent implementation and testing of each story.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (e.g., [US1], [US2], [US3])
- Include exact file paths in descriptions

## Path Conventions

Single ASP.NET Core MVC project at repository root:
- `DocumentAiGenerator/Controllers/`
- `DocumentAiGenerator/Models/`
- `DocumentAiGenerator/Services/`
- `DocumentAiGenerator/Repositories/`
- `DocumentAiGenerator/Hubs/`
- `DocumentAiGenerator/Views/Chat/Partials/`
- `DocumentAiGenerator/wwwroot/js/`
- `DocumentAiGenerator/Scripts/`

---

## Phase 1: Setup (Project Initialization)

**Purpose**: Verify project structure and dependencies per plan.md

- [x] T001 Verify .NET 8.0 SDK and existing DocumentAiGenerator project structure
- [x] T002 [P] Add Mermaid.js NuGet/package reference for client-side diagram rendering
- [x] T003 [P] Verify Syncfusion DocIO reference for DOCX import/export
- [x] T004 [P] Update appsettings.json with new n8n webhook endpoints (ActivityGeneratorEndpoint, QualityAuditEndpoint)

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Core infrastructure that MUST be complete before ANY user story can be implemented

**⚠️ CRITICAL**: No user story work can begin until this phase is complete

- [x] T005 [P] Create database migration Scripts/Migration_004_ProcessTables.sql with DocumentProcesses and ProcessActivities tables
- [x] T006 [P] Create database migration Scripts/Migration_005_ActivityChildTables.sql with ActivityBusinessRules, ActivityScreenFields, ActivitySystemMessages tables
- [x] T007 [P] Create database migration Scripts/Migration_006_AiProcessingLog.sql with AiProcessingLog table
- [x] T008 [P] Create database migration Scripts/Migration_007_SectionFieldsEnhancedColumns.sql adding EnhancedPrompt, ModelHint, ValidationRules, ExampleOutput, OutputFormat columns
- [x] T009 [P] Create database migration Scripts/Migration_008_ProcessStoredProcedures.sql with CRUD stored procedures
- [x] T010 [P] Create Models/Enums/ProcessStatus.cs enum (Draft, InProgress, Complete)
- [x] T011 [P] Create Models/DocumentProcess.cs entity with all data-model.md properties
- [x] T012 [P] Create Models/ProcessActivity.cs entity with all data-model.md properties
- [x] T013 [P] Create Models/ActivityBusinessRule.cs entity
- [x] T014 [P] Create Models/ActivityScreenField.cs entity
- [x] T015 [P] Create Models/ActivitySystemMessage.cs entity
- [x] T016 Create Repositories/ProcessRepository.cs with Dapper CRUD operations for all process entities
- [x] T017 [P] Extend DocumentAiGenerator/Hubs/ChatHub.cs with process editor SignalR events (ProcessAiEnhancing, ProcessAiEnhanced, ActivityGenerating, ActivityGenerated, ActivityGenerationFailed, FlowDiagramGenerating, FlowDiagramGenerated)

**Checkpoint**: Foundation ready - user story implementation can now begin in parallel

---

## Phase 3: User Story 1 - Hierarchical Process Data Storage (Priority: P1) 🎯 MVP Foundation

**Goal**: Store business processes as structured hierarchical data with parent-child relationships (Document > Process > Activity > Rules/Fields/Messages)

**Independent Test**: Create a document, add a process with two activities (each having business rules, screen fields, and messages), verify all data is persisted correctly and can be retrieved with full hierarchy intact.

### Implementation for User Story 1

- [x] T018 [P] [US1] Extend DocumentAiGenerator/Models/DocumentDocumentsModels.cs with process view models for API responses
- [x] T019 [P] [US1] Create DocumentAiGenerator/Controllers/ProcessController.cs with REST endpoints: GET /api/processes/{documentInstanceId}, POST /api/processes, PUT /api/processes/{id}, DELETE /api/processes/{id}, PUT /api/processes/{documentInstanceId}/reorder
- [x] T020 [P] [US1] Add activity endpoints to ProcessController: GET /api/processes/{processId}/activities, POST /api/processes/{processId}/activities, PUT /api/activities/{id}, DELETE /api/activities/{id}, PUT /api/processes/{processId}/activities/reorder
- [x] T021 [P] [US1] Add batch sub-entity endpoints to ProcessController: PUT /api/activities/{activityId}/business-rules, PUT /api/activities/{activityId}/screen-fields, PUT /api/activities/{activityId}/system-messages
- [x] T022 [US1] Create Services/DocumentProcessService.cs with business logic for process CRUD, activity management, code auto-generation (ACT-XXX, BR-XXX, FLD-XXX, MSG-XXX)
- [x] T023 [US1] Extend DocumentAiGenerator/Models/DocumentDocumentsModels.cs with view models for activity detail responses including nested rules, fields, messages
- [x] T024 [US1] Add process management UI section to DocumentAiGenerator/Views/Chat/_MainDocument.cshtml for process list display and management
- [x] T025 [P] [US1] Create DocumentAiGenerator/wwwroot/js/process-editor.js for process/activity CRUD JavaScript logic
- [x] T026 [US1] Add process editor styles to DocumentAiGenerator/wwwroot/css/styles.css for process list, activity cards, RTL support
- [x] T027 [US1] Wire up auto-save for process/activity edits using existing auto-save pattern
- [x] T028 [US1] Test: Create document with process hierarchy, verify cascade delete works correctly

**Checkpoint**: At this point, User Story 1 should be fully functional and testable independently - processes can be created, edited, deleted with full hierarchy

---

## Phase 4: User Story 2 - AI-Enhanced Field Editing in Wizard (Priority: P1) 🎯 MVP

**Goal**: AI enhancement for individual document fields with specialized prompts and accumulated context from previously completed fields

**Independent Test**: Create a new BRS document, enter text into "Business Need" field, click "Enhance with AI", verify AI returns contextually relevant, professionally written suggestion that can be accepted or modified.

### Implementation for User Story 2

- [x] T029 [P] [US2] Create Repositories/PromptRepository.cs with methods to load enhanced prompts from SectionFields table (EnhancedPrompt, ModelHint, ExampleOutput, OutputFormat columns)
- [x] T030 [P] [US2] Create Services/ContextBuilderService.cs extension to dynamically build context from previously completed fields
- [x] T031 [P] [US2] Extend DocumentAiGenerator/Services/N8nService.cs with field enhancement method that sends enhanced prompt + context to n8n
- [x] T032 [P] [US2] Add AI field enhancement endpoint to DocumentAiGenerator/Controllers/ChatController.cs: POST /api/ai/enhance-field
- [x] T033 [US2] Create DocumentAiGenerator/Views/Chat/Partials/_FieldWithAi.cshtml component with AI enhance button and field input
- [x] T034 [US2] Create DocumentAiGenerator/Views/Chat/Partials/_AiSuggestionPanel.cshtml for accept/accept-with-edit/reject UI
- [x] T035 [P] [US2] Create DocumentAiGenerator/wwwroot/js/field-ai.js for field enhancement logic and SignalR event handling
- [x] T036 [US2] Extend FieldAiEnhancing and FieldAiEnhanced SignalR events in ChatHub.cs with modelHint and context metadata
- [x] T037 [US2] Integrate _FieldWithAi.cshtml component into existing wizard flow for standard fields (Business Need, Objectives, Glossary, etc.)
- [x] T038 [US2] Wire up accept/reject handlers in field-ai.js to update field values and trigger auto-save
- [x] T039 [US2] Add error handling for AI service unavailable scenarios with user-friendly messages
- [x] T040 [US2] Test: Complete Business Need field, move to Objectives, verify AI uses Business Need as context

**Checkpoint**: At this point, User Story 2 should be fully functional - AI field enhancement works with specialized prompts and context injection

---

## Phase 5: User Story 3 - Business Process Builder (Priority: P1) 🎯 MVP Complete

**Goal**: Dedicated process editor with AI generation of complete activity data (description, inputs/outputs, business rules, screen fields, system messages) from minimal input (title + role)

**Independent Test**: Add a new process titled "تقديم بلاغ عن مخالفة", provide brief description, generate flow diagram, add an activity with title and role, verify AI generates complete activity with business rules, screen fields, and system messages.

### Implementation for User Story 3

- [x] T041 [P] [US3] Extend N8nService.cs with GenerateActivity method for calling n8n process-activity-generator webhook
- [x] T042 [P] [US3] Add /api/ai/generate-activity endpoint to ChatController.cs or ProcessController.cs
- [x] T043 [P] [US3] Extend N8nService.cs with GenerateFlowDiagram method for calling n8n flow diagram generation
- [x] T044 [P] [US3] Add /api/ai/generate-flow-diagram endpoint to controller
- [x] T045 [US3] Create Services/AiOrchestrationService.cs to coordinate field/activity AI calls with concurrency control (SemaphoreSlim(3))
- [x] T046 [US3] Create DocumentAiGenerator/Views/Chat/Partials/_ProcessEditor.cshtml for process list and management UI
- [x] T047 [US3] Create DocumentAiGenerator/Views/Chat/Partials/_ActivityCard.cshtml for activity detail editor
- [x] T048 [US3] Create DocumentAiGenerator/Views/Chat/Partials/_BusinessRulesEditor.cshtml for inline business rules editing
- [x] T049 [US3] Create DocumentAiGenerator/Views/Chat/Partials/_ScreenFieldsEditor.cshtml for screen fields table editor
- [x] T050 [US3] Create DocumentAiGenerator/Views/Chat/Partials/_MessagesEditor.cshtml for system messages inline editor
- [x] T051 [P] [US3] Create DocumentAiGenerator/wwwroot/js/mermaid-renderer.js for Mermaid diagram rendering in editor
- [x] T052 [US3] Create DocumentAiGenerator/Views/Chat/Partials/_MermaidPreview.cshtml for diagram preview panel
- [x] T053 [US3] Add process editor section to _MainDocument.cshtml that loads _ProcessEditor.cshtml when navigating to Business Processes section
- [x] T054 [US3] Wire up activity generation button in _ActivityCard.cshtml to call /api/ai/generate-activity and display results
- [x] T055 [US3] Wire up flow diagram generation button in _ProcessEditor.cshtml to call /api/ai/generate-flow-diagram and render in _MermaidPreview.cshtml
- [x] T056 [US3] Handle ActivityGenerating, ActivityGenerated, ActivityGenerationFailed SignalR events in process-editor.js
- [x] T057 [US3] Handle FlowDiagramGenerating, FlowDiagramGenerated SignalR events in process-editor.js
- [x] T058 [US3] Add RTL styling for Arabic content in process editor components
- [x] T059 [US3] Test: Create process, add activity with title+role, trigger AI generation, verify all child entities are created with correct codes

**Checkpoint**: At this point, User Story 3 should be fully functional - process builder with AI activity generation is complete

---

## Phase 6: User Story 4 - Enhanced AI Prompts with Context Injection (Priority: P2)

**Goal**: Specialized multi-layer AI prompts (role, context, rules, example, format) stored per field, dynamically injected with context from completed fields

**Independent Test**: Configure specialized prompt for "Objectives" field, complete "Business Need" field with specific content, request AI enhancement for "Objectives", verify generated objectives directly reference the stated business need.

### Implementation for User Story 4

- [ ] T060 [P] [US4] Create Scripts/Migration_007_SeedEnhancedPrompts.sql with initial enhanced prompts for all standard BRS fields (Business Need, Objectives, Glossary, General Rules, Roles, Processes)
- [ ] T061 [P] [US4] Extend PromptRepository.cs with method to get enhanced prompt by fieldCode with fallback to default prompt
- [ ] T062 [US4] Extend ContextBuilderService.cs to format context as structured JSON payload for n8n with field metadata
- [ ] T063 [US4] Update enhance-field endpoint to use PromptRepository to load field-specific enhanced prompt
- [ ] T064 [US4] Extend n8n process-activity-generator workflow to accept and utilize context from previous fields
- [ ] T065 [US4] Add output format validation in field-ai.js based on field's OutputFormat setting (text, list, table, mermaid)
- [ ] T066 [US4] Test: Update prompt for a field in database, verify next enhancement uses updated prompt without code deploy

**Checkpoint**: At this point, User Story 4 should be fully functional - AI uses specialized prompts with context injection

---

## Phase 7: User Story 5 - BRS Document Import (Priority: P3)

**Goal**: Import existing BRS .docx files by parsing content into structured data model

**Independent Test**: Upload a sample BRS .docx file containing at least one complete process with activities, verify system extracts process hierarchy and analyst can navigate and edit imported content.

### Implementation for User Story 5

- [ ] T067 [P] [US5] Create Services/BrsImportService.cs with DOCX parsing using Syncfusion DocIO
- [ ] T068 [US5] Implement two-pass parser in BrsImportService: structural pass (identify sections by heading styles), content extraction pass
- [ ] T069 [US5] Add table pattern recognition for activity tables (Activity Code, Business Rules, Screen Fields, Messages columns)
- [ ] T070 [P] [US5] Add /api/documents/import endpoint to new DocumentImportController.cs or existing controller with multipart/form-data support
- [ ] T071 [US5] Extend ChatHub.cs with ImportProgress, ImportCompleted, ImportFailed SignalR events
- [ ] T072 [US5] Wire up import progress events in JavaScript to show parsing status
- [ ] T073 [US5] Add import UI to wizard start page or dedicated import button
- [ ] T074 [US5] Handle ambiguous content by flagging for analyst review rather than silent drop
- [ ] T075 [US5] Test: Import sample BRS .docx, verify 80%+ content extraction accuracy

**Checkpoint**: At this point, User Story 5 should be fully functional - BRS import works

---

## Phase 8: User Story 6 - Document Quality Audit (Priority: P3)

**Goal**: Quality audit checking completeness, consistency, code uniqueness, objective-process alignment, diagram validity with severity-based reporting

**Independent Test**: Create complete BRS document with intentional issues (missing process for objective, duplicate rule codes, invalid Mermaid), run audit, verify report identifies all planted issues with correct severity.

### Implementation for User Story 6

- [ ] T076 [P] [US6] Create Services/BrsQualityAuditService.cs with hybrid local + AI audit logic
- [ ] T077 [P] [US6] Implement local checks in BrsQualityAuditService: code uniqueness (BR/MSG/FLD sequential), mandatory field completeness, Mermaid syntax validation
- [ ] T078 [P] [US6] Extend N8nService.cs with QualityAudit method for calling n8n document-quality-audit webhook
- [ ] T079 [P] [US6] Add /api/audit/{documentInstanceId} POST endpoint to new AuditController.cs
- [ ] T080 [P] [US6] Add /api/audit/{documentInstanceId}/report GET endpoint to retrieve audit results
- [ ] T081 [US6] Extend ChatHub.cs with AuditStarted, AuditProgress, AuditCompleted SignalR events
- [ ] T082 [US6] Implement AI semantic checks in n8n workflow: objective-process alignment, contradiction detection, consistency analysis
- [ ] T083 [US6] Create audit results UI component in _MainDocument.cshtml or partial view
- [ ] T084 [US6] Wire up audit events in JavaScript to display progress and results
- [ ] T085 [US6] Test: Create document with planted issues, run audit, verify 95%+ detection rate

**Checkpoint**: At this point, User Story 6 should be fully functional - quality audit produces categorized report

---

## Phase 9: User Story 7 - BRS Document Export to Word (Priority: P3)

**Goal**: Export completed BRS documents as professionally formatted .docx files with embedded Mermaid diagram images

**Independent Test**: Create BRS document with at least one complete process (with activities, rules, fields, messages, Mermaid diagram), export to .docx, verify all content is present with proper formatting.

### Implementation for User Story 7

- [ ] T086 [P] [US7] Create Services/BrsExportService.cs with DOCX generation using Syncfusion DocIO and existing brd-template.docx
- [ ] T087 [US7] Implement Mermaid-to-image conversion in BrsExportService using Mermaid.ink API or mermaid-cli
- [ ] T088 [US7] Implement process/activity table rendering with proper Arabic RTL formatting
- [ ] T089 [US7] Implement business rules, screen fields, messages table rendering matching BRS template format
- [ ] T090 [P] [US7] Add /api/documents/{documentInstanceId}/export GET endpoint to DocumentExportController.cs
- [ ] T091 [US7] Add export button to wizard completion page or document actions menu
- [ ] T092 [US7] Test: Export document with Arabic content, verify RTL, fonts, formatting are correct in output .docx

**Checkpoint**: At this point, User Story 7 should be fully functional - BRS export produces stakeholder-ready .docx

---

## Phase 10: Polish & Cross-Cutting Concerns

**Purpose**: Improvements that affect multiple user stories

- [ ] T093 [P] Extend AiLogRepository.cs to log AI processing for new entity types (Process, Activity, ScreenField, BusinessRule, Message)
- [ ] T094 [US3] Implement optimistic concurrency check for activity edits to prevent data loss on concurrent edits
- [ ] T095 [P] Add logging for all new API endpoints with correlation IDs
- [ ] T096 [P] Update quickstart.md with deployment and testing instructions
- [ ] T097 [P] Verify all new UI components follow existing Bootstrap styling patterns
- [ ] T098 [P] Run integration test: Create full BRS document from brief to export
- [ ] T099 [P] Verify SemaphoreSlim(3) concurrency limits are respected under load

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: No dependencies - can start immediately
- **Foundational (Phase 2)**: Depends on Setup completion - BLOCKS all user stories
- **User Stories (Phases 3-9)**: All depend on Foundational phase completion
  - User stories can proceed in parallel after Foundational (if staffed)
  - Or sequentially in priority order (US1 → US2 → US3 → US4 → US5 → US6 → US7)
- **Polish (Phase 10)**: Depends on all desired user stories being complete

### User Story Dependencies

- **US1 (T018-T028)**: Data storage foundation - can start after Foundational, no dependencies on other stories
- **US2 (T029-T040)**: Field AI enhancement - can start after Foundational, independent of US1
- **US3 (T041-T059)**: Process builder UI - depends on US1 (data storage), should start after US1
- **US4 (T060-T066)**: Enhanced prompts - depends on US2 (field enhancement endpoints)
- **US5 (T067-T075)**: Import - depends on US1 (data model) and US3 (process structures)
- **US6 (T076-T085)**: Audit - depends on US1, US2, US3 (needs content to audit)
- **US7 (T086-T092)**: Export - depends on US1, US3 (needs complete process data)

### Within Each User Story

- Models before services
- Services before endpoints
- Backend before frontend integration
- Core implementation before SignalR events
- Story complete before moving to next priority

### Parallel Opportunities

- **Setup phase**: T002, T003, T004 can run in parallel
- **Foundational phase**: T005-T015 (all migrations and models) can run in parallel; T016 and T017 can run in parallel after models complete
- **US1**: T018, T019, T020, T021 (all endpoints) can run in parallel after models complete
- **US2**: T029, T030, T031 (repositories and services) can run in parallel; T033, T034, T035 (UI components) can run in parallel
- **US3**: T041, T042, T043, T044 (AI service extensions) can run in parallel; T046-T050 (partial views) can run in parallel
- **US5, US6, US7**: Can run in parallel after US1 and US3 are complete (different services and controllers)

---

## Parallel Example: User Story 1

```bash
# Launch all migrations in parallel (different files):
Task: "T005 Create Migration_004_ProcessTables.sql"
Task: "T006 Create Migration_005_ActivityChildTables.sql"
Task: "T007 Create Migration_006_AiProcessingLog.sql"
Task: "T008 Create Migration_007_SectionFieldsEnhancedColumns.sql"
Task: "T009 Create Migration_008_ProcessStoredProcedures.sql"

# Launch all model creation in parallel (different files):
Task: "T011 Create Models/DocumentProcess.cs"
Task: "T012 Create Models/ProcessActivity.cs"
Task: "T013 Create Models/ActivityBusinessRule.cs"
Task: "T014 Create Models/ActivityScreenField.cs"
Task: "T015 Create Models/ActivitySystemMessage.cs"

# Launch all process endpoints in parallel (different methods in same controller):
Task: "T019 Add GET/POST/PUT/DELETE /api/processes endpoints"
Task: "T020 Add activity endpoints"
Task: "T021 Add batch sub-entity endpoints"
```

---

## Parallel Example: User Story 2

```bash
# Launch all repositories and services in parallel:
Task: "T029 Create PromptRepository.cs"
Task: "T030 Extend ContextBuilderService.cs"
Task: "T031 Extend N8nService.cs"

# Launch all UI components in parallel:
Task: "T033 Create _FieldWithAi.cshtml"
Task: "T034 Create _AiSuggestionPanel.cshtml"
Task: "T035 Create field-ai.js"
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Complete Phase 1: Setup
2. Complete Phase 2: Foundational (CRITICAL - blocks all stories)
3. Complete Phase 3: User Story 1 (hierarchical data storage)
4. **STOP and VALIDATE**: Test process CRUD with full hierarchy
5. Deploy/demo if ready

### Incremental Delivery

1. Complete Setup + Foundational → Foundation ready
2. Add US1 (data storage) → Test independently → MVP for data layer
3. Add US2 (field AI) → Test independently → AI enhancement working
4. Add US3 (process builder) → Test independently → Full process editor working
5. Add US4 (enhanced prompts) → Better AI quality
6. Add US5 (import) → Import existing docs
7. Add US6 (audit) → Quality assurance
8. Add US7 (export) → Complete workflow

### Parallel Team Strategy

With multiple developers:

1. Team completes Setup + Foundational together
2. Once Foundational is done:
   - Developer A: User Story 1 (data layer + ProcessController)
   - Developer B: User Story 2 (field AI enhancement)
   - Developer C: User Story 3 (process editor UI + AI generation)
3. After US1+US3 complete:
   - Developer A: User Story 5 (import)
   - Developer B: User Story 6 (audit)
   - Developer C: User Story 7 (export)
4. Stories complete and integrate independently

---

## Task Summary

| Phase | Story | Task Count | Description |
| ----- | ----- | ---------- | ----------- |
| 1 | Setup | 4 | Project initialization |
| 2 | Foundational | 13 | Database + models + repository + hub |
| 3 | US1 (P1) | 11 | Hierarchical data storage |
| 4 | US2 (P1) | 11 | AI field enhancement |
| 5 | US3 (P1) | 19 | Process builder UI |
| 6 | US4 (P2) | 7 | Enhanced prompts with context |
| 7 | US5 (P3) | 9 | BRS import |
| 8 | US6 (P3) | 10 | Quality audit |
| 9 | US7 (P3) | 7 | BRS export |
| 10 | Polish | 7 | Cross-cutting concerns |
| **Total** | | **99** | |

---

## Notes

- [P] tasks = different files, no dependencies
- [Story] label maps task to specific user story for traceability
- Each user story should be independently completable and testable
- Commit after each task or logical group
- Stop at any checkpoint to validate story independently
- Tests are manual integration tests per project conventions
- All new content must support Arabic RTL

---

## Format Validation

All tasks follow the required checklist format:
- ✅ Checkbox: `- [ ]`
- ✅ Task ID: T001, T002, T003... in execution order
- ✅ [P] marker for parallelizable tasks
- ✅ [Story] label for user story phases (e.g., [US1], [US2])
- ✅ File paths in descriptions
