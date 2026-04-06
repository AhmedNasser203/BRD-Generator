# Tasks: BRD System Production Revamp

**Input**: Design documents from `/specs/001-brd-system-revamp/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/

**Organization**: Tasks are grouped by user story to enable independent implementation and testing of each story.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (e.g., US1, US2, US3)
- Include exact file paths in descriptions

---

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Project initialization, dependencies, and database foundations

- [X] T001 Add Syncfusion.DocIO.Net.Core and Syncfusion.DocIORenderer.Net.Core NuGet packages to DocumentAiGenerator/DocumentAiGenerator.csproj
- [X] T002 Register Syncfusion community license key in DocumentAiGenerator/Program.cs and add SyncfusionLicenseKey to DocumentAiGenerator/appsettings.json
- [X] T003 Add new configuration sections (N8nSettings extensions, DocxSettings, QualitySettings) to DocumentAiGenerator/appsettings.json per quickstart.md
- [X] T004 [P] Create configuration model classes for DocxSettings and QualitySettings in DocumentAiGenerator/Models/Configuration.cs
- [X] T005 [P] Clean up duplicate/backup files: backup view files deleted; model files retained (contain active types referenced by the codebase)
- [X] T006 [P] Fix duplicate NuGet package references in DocumentAiGenerator/DocumentAiGenerator.csproj (remove duplicate SignalR 1.1.0 and Extensions.Http 8.0.0 entries)

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Database schema, shared DTOs, and core infrastructure that ALL user stories depend on

**CRITICAL**: No user story work can begin until this phase is complete

- [X] T007 Create SQL migration script to add new columns to existing tables: Sessions (CurrentVersion, QualityScore, OrganizationId, LastReviewedAt), GeneratedDocuments (Version, FileBytes, FileFormat, FileSize, IsActive, DownloadCount, GeneratedAt, QualityScoreId), GeneratedFields (Version, PreviousAiEnhancedValue, IsModifiedSinceLastGeneration) per data-model.md. Save as DocumentAiGenerator/Scripts/001-add-versioning-columns.sql
- [X] T008 Create SQL migration script to create new tables: DocumentVersions, QualityScores, AiProcessingQueue, AiInteractionLogs, Organizations, KnowledgeEntries, DocumentTemplateProfiles with all indexes and constraints per data-model.md. Save as DocumentAiGenerator/Scripts/002-create-new-tables.sql
- [X] T009 Run both migration scripts against the DynamicDocumentsAssistant10 database to apply schema changes
- [X] T010 Add new DTO classes to DocumentAiGenerator/Models/DocumentDocumentsModels.cs: ContextField, DocumentVersionDto, QualityScoreDto, QualityScoreDetailDto, ContradictionDto, GapDto, RecommendationDto, VersionDiffDto, FieldChangeDto per api-endpoints.md contracts
- [X] T011 [P] Add AiInteractionLog model and AiLogRepository with InsertLogAsync and GetLogsBySessionAsync methods in DocumentAiGenerator/Repositories/AiLogRepository.cs using Dapper (follows existing repository pattern)
- [X] T012 [P] Add AiProcessingQueue model and AiQueueRepository with EnqueueAsync, DequeueNextAsync, UpdateStatusAsync, GetPendingBySessionAsync methods in DocumentAiGenerator/Repositories/AiQueueRepository.cs using Dapper
- [X] T013 Register all new repositories (AiLogRepository, AiQueueRepository) and configuration bindings in DocumentAiGenerator/Program.cs (DocxSettings, QualitySettings config bindings added)

**Checkpoint**: Database schema updated, shared DTOs available, foundational repositories ready — user story implementation can begin

---

## Phase 3: User Story 1 — Intelligent BRD Generation with Contextual AI (Priority: P1) MVP

**Goal**: Transform field processing from context-free AI enhancement to full-context BRD-aware intelligence that passes all previously completed fields to the AI, detects contradictions, and transforms vague input into measurable requirements.

**Independent Test**: Create a new BRD session, provide minimal input for "employee onboarding portal", verify the AI produces context-aware output with cross-references, contradiction flags, and professional BRD language.

### Implementation for User Story 1

- [X] T014 [US1] Extend N8nDocumentFieldRequest model in DocumentAiGenerator/Models/DocumentDocumentsModels.cs to include PreviousFields (List<ContextField>), DocumentType (string), and ProjectName (string) properties
- [X] T015 [US1] Create IContextBuilderService interface and ContextBuilderService implementation in DocumentAiGenerator/Services/ContextBuilderService.cs
- [X] T016 [US1] Update DynamicDocumentGenerator.ProcessFieldWithN8nAsync() in DocumentAiGenerator/Services/DynamicDocumentGenerator.cs to call ContextBuilderService.BuildContextAsync before sending to n8n
- [X] T017 [US1] Update N8nService with ProcessDocumentFieldWithContextAsync() serializing PreviousFields, DocumentType, ProjectName to n8n webhook
- [X] T018 [US1] Update the n8n workflow "Data Analyzer" code node in _Files/n8n/Document AI Generator.json to parse the new context fields (previousSections, currentSectionFields) from the incoming webhook payload
- [X] T019 [US1] Add "Context Builder" code node in the n8n workflow (after Data Analyzer, before Processing Router) with BRD-specific system prompt including session history and contradiction check instructions
- [X] T020 [US1] Update the n8n AI Analysis Assistant node's system prompt to include BRD domain expertise (T020)
- [X] T021 [US1] Update the n8n Response Merger code node to include contradictions array and suggestions array in the webhook response JSON
- [X] T022 [US1] Update N8nService to parse the enriched response (contradictions, suggestions, metadata) and return it to the caller via N8nFieldProcessingResult DTO — implemented in ParseEnrichedN8nResponse
- [X] T023 [US1] Add AI interaction logging in DynamicDocumentGenerator.ProcessFieldWithN8nAsync via AiLogRepository.InsertLogAsync
- [X] T024 [US1] Implement graceful degradation in DynamicDocumentGenerator.ProcessFieldWithN8nAsync: on failure enqueue via AiQueueRepository.EnqueueAsync and return original value
- [X] T025 [US1] Add new SignalR event "SuggestionsReady" to ChatHub in DocumentAiGenerator/Hubs/ChatHub.cs
- [X] T026 [US1] Add SuggestionsReady client handler in document-app.js to display contradiction warnings and suggestion chips

**Checkpoint**: User Story 1 complete — the system now passes full context to AI, detects contradictions, transforms vague input, and degrades gracefully on failure

---

## Phase 4: User Story 2 — Professional Word Document Export (Priority: P1)

**Goal**: Generate production-quality .docx files with cover page, auto-generated TOC, numbered headings, headers/footers with page numbers, professionally formatted tables, and PDF export capability.

**Independent Test**: Generate a document from a completed BRD session, open the .docx in Microsoft Word, verify TOC is clickable, headings are numbered, tables are formatted, headers/footers have page numbers.

### Implementation for User Story 2

- [X] T027 [P] [US2] brd-template.docx created programmatically at startup when not found (CreateDefaultTemplate() in DocxGeneratorService). Manual template can be dropped in DocumentAiGenerator/Templates/brd-template.docx to override.
- [X] T028 [P] [US2] Create IDocxGeneratorService interface in DocumentAiGenerator/Services/IDocxGeneratorService.cs with DocxGenerationOptions and GenerateDocxAsync/GeneratePdfAsync methods
- [X] T029 [US2] Implement DocxGeneratorService in DocumentAiGenerator/Services/DocxGeneratorService.cs using Syncfusion DocIO: load template, replace placeholders, insert section headings and field content
- [X] T030 [US2] Add Markdown table detection and WTable generation logic in DocxGeneratorService
- [X] T031 [US2] Add TOC via WParagraph.AppendTOC(1,3) and document.UpdateTableOfContents() in DocxGeneratorService
- [X] T032 [P] [US2] PDF export implemented in DocxGeneratorService.GeneratePdfAsync using Syncfusion DocIORenderer.ConvertToPDF()
- [X] T033 [US2] Added SaveDocumentBytesAsync and GetDocumentBytesAsync to GeneratedDocumentRepository
- [X] T034 [US2] Updated ChatController generate endpoint to handle docx/pdf formats via IDocxGeneratorService
- [X] T035 [US2] Updated DocumentsController.DownloadDocument to return binary file bytes from FileBytes column with format/version query param support
- [X] T036 [US2] Registered IDocxGeneratorService (DocxGeneratorService) in Program.cs

**Checkpoint**: User Story 2 complete — analysts can generate and download professional Word and PDF documents with TOC, formatting, and corporate branding

---

## Phase 5: User Story 3 — Smart Field Enhancement with Multi-Model AI (Priority: P2)

**Goal**: Route different field types to different AI models (analytical model for requirements, fast model for suggestions), provide structured BRD-specific output (RACI matrices, scope in/out), and enable contradiction checking as a dedicated processing route.

**Independent Test**: Submit a rough "Scope" field and verify the AI returns structured in-scope/out-of-scope/assumptions. Submit a stakeholder field and verify RACI matrix format. Verify different fields use different AI models.

### Implementation for User Story 3

- [ ] T037 [US3] Replace the n8n "Processing Router" If node with a Switch node that routes on dataProcessingTypeId: 1=Simple, 2=AI Enhancement, 3=Contradiction Check, 4=Suggestion Generation in _Files/n8n/Document AI Generator.json
- [ ] T038 [US3] Add a "Model Selector" code node in the n8n workflow (inside the AI Enhancement route, before the AI Agent) that reads the field type/section from the request and outputs the appropriate model identifier: gemini-2.5-pro for narrative fields, claude-sonnet for analytical/requirements fields per research.md R4
- [ ] T039 [P] [US3] Create a second AI Agent node in n8n with a dedicated OpenRouter Chat Model sub-node configured for Claude Sonnet — wire it as the Contradiction Detector route (type=3) with the contradiction detection prompt from research.md R5 in _Files/n8n/Document AI Generator.json
- [ ] T040 [P] [US3] Create a third AI Agent node in n8n with a dedicated OpenRouter Chat Model sub-node configured for Gemini Flash — wire it as the Suggestion Generator route (type=4) with a fast suggestion prompt in _Files/n8n/Document AI Generator.json
- [ ] T041 [US3] Add BRD-specific prompt templates for different field types in the n8n Context Builder code node: Scope fields → structured in-scope/out-of-scope/assumptions output; Stakeholder fields → RACI matrix format; Requirements fields → measurable criteria with acceptance conditions in _Files/n8n/Document AI Generator.json
- [ ] T042 [US3] Add field-type-to-model mapping configuration to DocumentAiGenerator/appsettings.json: a ModelRouting section that maps section/field patterns to DataProcessingTypeId values (e.g., "Stakeholder*" → type 2 with model hint, "Requirements*" → type 2 with analytical model hint)
- [ ] T043 [US3] Update DynamicDocumentGenerator.ProcessFieldWithN8nAsync in DocumentAiGenerator/Services/DynamicDocumentGenerator.cs to read ModelRouting config and set the appropriate DataProcessingTypeId on the request based on the current field's section/name pattern

**Checkpoint**: User Story 3 complete — different field types are routed to optimal AI models, structured BRD-specific output is generated for specialized fields

---

## Phase 6: User Story 4 — Iterative Refinement and Version History (Priority: P2)

**Goal**: Enable analysts to modify sections of a generated BRD and regenerate only affected portions. Maintain version history with snapshots, change summaries, and field-level diff comparison between any two versions.

**Independent Test**: Generate a BRD (v1), modify two fields, regenerate (v2), verify only modified sections reprocessed, version history shows both versions, diff shows exact changes.

### Implementation for User Story 4

- [X] T044 [P] [US4] Create VersionRepository in DocumentAiGenerator/Repositories/VersionRepository.cs
- [X] T045 [P] [US4] Create IVersioningService and VersioningService in DocumentAiGenerator/Services/VersioningService.cs with CreateVersionSnapshotAsync, GetVersionHistoryAsync, CompareVersionsAsync, RestoreFieldVersionAsync
- [ ] T046 [US4] Update GeneratedDocumentService.GenerateDocumentAsync to call VersioningService.CreateVersionSnapshotAsync before generation
- [ ] T047 [US4] Add RegenerateModifiedFieldsAsync in DynamicDocumentGenerator for selective regeneration of IsModifiedSinceLastGeneration=true fields
- [X] T048 [US4] Add GET /api/chat/document-sessions/{sessionId}/versions endpoint in ChatController
- [X] T049 [US4] Add GET /api/chat/document-sessions/{sessionId}/versions/{v1}/diff/{v2} endpoint in ChatController
- [ ] T050 [US4] Add "Editing" session state support in DynamicSessionManager
- [X] T051 [US4] Added SignalR event "VersionCreated" to ChatHub
- [ ] T052 [US4] Update Chat/Index.cshtml to add version history panel with compare/restore UI
- [X] T053 [US4] Registered VersioningService and VersionRepository in Program.cs

**Checkpoint**: User Story 4 complete — analysts can iterate on BRDs, regenerate selectively, view version history, compare versions, and restore previous field values

---

## Phase 7: User Story 5 — BRD Quality Dashboard and Completeness Scoring (Priority: P3)

**Goal**: Before finalizing a BRD, analysts view a quality dashboard with scores for completeness, consistency, clarity, and best practices. The dashboard highlights weak sections and provides actionable recommendations. Powered by a full document AI review via a new n8n webhook.

**Independent Test**: Complete a BRD with intentionally weak sections (vague requirements, missing risk section, contradictions), trigger quality review, verify dashboard shows accurate scores and specific recommendations.

### Implementation for User Story 5

- [ ] T054 [P] [US5] Create a new n8n workflow for the document-review webhook at POST /webhook/document-review: Webhook Start → Review Prompt Builder (code node, builds comprehensive review prompt with all sections/fields) → Review AI Agent (Claude Sonnet, LangChain agent) → Score Calculator (code node, parses AI JSON response, calculates scores) → Webhook Response. Save in _Files/n8n/Document Review Workflow.json
- [X] T055 [P] [US5] Create QualityRepository in DocumentAiGenerator/Repositories/QualityRepository.cs with methods: SaveQualityScoreAsync(QualityScoreDto), GetLatestScoreAsync(int sessionId), GetScoreByVersionAsync(int sessionId, int versionNumber) using Dapper
- [X] T056 [US5] Add ReviewDocumentAsync method to N8nService in DocumentAiGenerator/Services/N8nService.cs that sends the full BRD content (all sections/fields grouped) to the webhook/document-review endpoint and returns the parsed QualityScoreDto with contradictions, gaps, and recommendations per n8n-webhooks.md contract
- [X] T057 [US5] Create IQualityAnalysisService interface and QualityAnalysisService implementation in DocumentAiGenerator/Services/QualityAnalysisService.cs with methods: RunReviewAsync(int sessionId) — loads all fields, calls N8nService.ReviewDocumentAsync, saves scores via QualityRepository, updates session.QualityScore and session.LastReviewedAt; GetQualityReportAsync(int sessionId) — returns latest quality analysis
- [X] T058 [US5] Create QualityController in DocumentAiGenerator/Controllers/QualityController.cs with endpoints: POST /api/chat/document-sessions/{sessionId}/review (triggers RunReviewAsync), GET /api/chat/document-sessions/{sessionId}/quality (returns GetQualityReportAsync) per api-endpoints.md contracts
- [X] T059 [US5] Add SignalR events "ReviewStarted" and "ReviewCompleted" to ChatHub in DocumentAiGenerator/Hubs/ChatHub.cs — emit from QualityAnalysisService during review lifecycle
- [X] T060 [US5] Update Chat/Index.cshtml in DocumentAiGenerator/Views/Chat/Index.cshtml to add quality dashboard panel: overall score gauge, per-section score bars with color coding (green/yellow/red), contradiction list with links to conflicting fields, gap list with "Add suggested content" buttons, recommendation cards with "Navigate to field" action
- [X] T061 [US5] Wire the generate endpoint in ChatController to optionally trigger quality review before generation when QualitySettings.AutoReviewOnGenerate is true and request.skipReview is false — call QualityAnalysisService.RunReviewAsync before DocxGeneratorService.GenerateDocxAsync in DocumentAiGenerator/Controllers/ChatController.cs
- [X] T062 [US5] Register QualityAnalysisService, QualityRepository, and QualityController in DocumentAiGenerator/Extensions/ServiceCollectionExtensions.cs

**Checkpoint**: User Story 5 complete — analysts see quality scores, contradictions, gaps, and recommendations before finalizing their BRD

---

## Phase 8: User Story 6 — Organizational Knowledge Base and Template Customization (Priority: P3)

**Goal**: The system learns from previously created BRDs within an organization and suggests relevant terminology, requirement patterns, and document structures. Team leads can customize templates with corporate branding and additional sections.

**Independent Test**: Create 3 BRDs for the same organization, start a 4th, verify system suggests terminology and patterns from previous documents. Customize a template and verify new sessions use it.

### Implementation for User Story 6

- [ ] T063 [P] [US6] Create OrganizationRepository in DocumentAiGenerator/Repositories/OrganizationRepository.cs with CRUD methods for Organizations table using Dapper
- [ ] T064 [P] [US6] Create KnowledgeBaseRepository in DocumentAiGenerator/Repositories/KnowledgeBaseRepository.cs with methods: InsertEntryAsync, GetEntriesByOrgAndCategoryAsync, SearchEntriesAsync(orgId, section, query, limit), IncrementUsageCountAsync using Dapper
- [ ] T065 [P] [US6] Create TemplateProfileRepository in DocumentAiGenerator/Repositories/TemplateProfileRepository.cs with methods: CreateProfileAsync, GetProfilesByOrgAsync, GetDefaultProfileAsync(orgId), UpdateProfileAsync using Dapper
- [ ] T066 [US6] Create IKnowledgeBaseService interface and KnowledgeBaseService implementation in DocumentAiGenerator/Services/KnowledgeBaseService.cs with methods: ExtractKnowledgeFromSessionAsync(int sessionId) — after BRD completion, extract terminology, requirement patterns, and stakeholder names into KnowledgeEntries; GetSuggestionsAsync(int orgId, string section, string query, int limit) — search and rank suggestions by relevance and usage count
- [ ] T067 [US6] Create a new n8n workflow for field suggestions at POST /webhook/field-suggestions: Webhook Start → Suggestion Prompt Builder (code node) → Suggestion AI Agent (Gemini Flash, fast/cheap) → Webhook Response. Save in _Files/n8n/Field Suggestions Workflow.json
- [ ] T068 [US6] Add GetFieldSuggestionsAsync method to N8nService in DocumentAiGenerator/Services/N8nService.cs that sends current field context to webhook/field-suggestions and returns suggestion list per n8n-webhooks.md contract
- [ ] T069 [US6] Add knowledge suggestions endpoint: GET /api/knowledge/{organizationId}/suggestions in DocumentAiGenerator/Controllers/ChatController.cs that calls KnowledgeBaseService.GetSuggestionsAsync per api-endpoints.md contract
- [ ] T070 [US6] Add template profile management: create TemplateProfileService in DocumentAiGenerator/Services/TemplateProfileService.cs with methods to create, update, and retrieve template profiles; update DocxGeneratorService to load custom DocxTemplateBytes from the profile when templateProfileId is specified
- [ ] T071 [US6] Add SignalR event "SuggestionsReady" to ChatHub and wire KnowledgeBaseService to call it asynchronously when a user navigates to a new field — fire-and-forget to N8nService.GetFieldSuggestionsAsync then emit suggestions to client in DocumentAiGenerator/Hubs/ChatHub.cs
- [ ] T072 [US6] Update Chat/Index.cshtml in DocumentAiGenerator/Views/Chat/Index.cshtml to display knowledge-base suggestion chips when the analyst starts typing in a field — show source document and usage count, allow one-click insertion of suggested text
- [ ] T073 [US6] Wire KnowledgeBaseService.ExtractKnowledgeFromSessionAsync to trigger after successful document generation in GeneratedDocumentService — extract and store organizational knowledge from the completed BRD in DocumentAiGenerator/Services/GeneratedDocumentService.cs
- [ ] T074 [US6] Register OrganizationRepository, KnowledgeBaseRepository, TemplateProfileRepository, KnowledgeBaseService, and TemplateProfileService in DocumentAiGenerator/Extensions/ServiceCollectionExtensions.cs

**Checkpoint**: User Story 6 complete — the system learns from past BRDs, suggests organizational knowledge, and supports custom templates

---

## Phase 9: Polish & Cross-Cutting Concerns

**Purpose**: Production hardening, edge cases, and improvements that affect multiple user stories

- [ ] T075 [P] Add AiQueueProcessorService as a background hosted service in DocumentAiGenerator/Services/AiQueueProcessorService.cs: periodically dequeue pending items from AiProcessingQueue, process them via N8nService, update status, notify user via SignalR when complete. Register in Program.cs as AddHostedService
- [ ] T076 [P] Enable and configure the exception middleware in DocumentAiGenerator/Middlewares/DynamicDocumentsExceptionMiddleware.cs: catch unhandled exceptions, log details, return structured error responses, ensure no data loss on crashes
- [ ] T077 [P] Enable health check endpoints in DocumentAiGenerator/Program.cs: add health checks for SQL Server connectivity, n8n webhook availability, and Syncfusion license validity
- [ ] T078 [P] Enable and configure CORS in DocumentAiGenerator/Program.cs for production deployment — allow the application's own origin and any configured additional origins
- [ ] T079 Add concurrency safeguards: implement optimistic concurrency on Sessions and GeneratedFields tables using a RowVersion/Timestamp column, check in repositories before updates to prevent concurrent edit conflicts in DocumentAiGenerator/Repositories/GeneratedDocumentRepository.cs
- [ ] T080 Add document size optimization: in DocxGeneratorService, compress images if present, warn analyst via response if generated document exceeds 20MB in DocumentAiGenerator/Services/DocxGeneratorService.cs
- [ ] T081 Update DocumentAiGenerator/appsettings.json to add production-ready logging configuration: set appropriate log levels per namespace, add structured logging format for AI interaction auditing
- [ ] T082 Verify end-to-end flow: create a complete BRD session from template selection through field processing with context-aware AI, generate DOCX and PDF documents, verify quality dashboard, test version history with modifications, validate all SignalR events fire correctly

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: No dependencies — can start immediately
- **Foundational (Phase 2)**: Depends on Setup (Phase 1) completion — BLOCKS all user stories
- **US1 (Phase 3)** and **US2 (Phase 4)**: Both depend on Foundational (Phase 2) — can run in parallel with each other
- **US3 (Phase 5)**: Depends on US1 (Phase 3) — extends the n8n workflow that US1 modifies
- **US4 (Phase 6)**: Depends on Foundational (Phase 2) — can run in parallel with US1/US2
- **US5 (Phase 7)**: Depends on US1 (Phase 3) for context-aware AI — quality review uses the same n8n infrastructure
- **US6 (Phase 8)**: Depends on Foundational (Phase 2) — can run in parallel with other stories
- **Polish (Phase 9)**: Depends on all desired user stories being complete

### User Story Dependencies

```
Phase 1: Setup
    ↓
Phase 2: Foundational
    ↓
    ├── Phase 3: US1 (Context-Aware AI) ──→ Phase 5: US3 (Multi-Model) ──→ Phase 7: US5 (Quality Dashboard)
    ├── Phase 4: US2 (DOCX Export) ─────────────────────────────────────┘
    ├── Phase 6: US4 (Versioning) — independent
    └── Phase 8: US6 (Knowledge Base) — independent
         ↓
    Phase 9: Polish
```

### Within Each User Story

- Models/DTOs before services
- Services before controllers/endpoints
- n8n workflow changes before .NET integration code that calls them
- Backend before frontend/view updates
- Core implementation before integration wiring

### Parallel Opportunities

**Phase 1**: T004, T005, T006 can all run in parallel
**Phase 2**: T011, T012 can run in parallel (after T007-T009)
**Phase 3 + Phase 4**: US1 and US2 can run in parallel (different files, independent features)
**Phase 4**: T027 (template creation) and T028 (interface) can run in parallel
**Phase 5**: T037 n8n changes and T042-T043 .NET config can run in parallel
**Phase 6**: T044 and T045 can run in parallel; Phase 6 can start alongside Phase 3
**Phase 7**: T054 (n8n workflow) and T055 (repository) can run in parallel
**Phase 8**: T063, T064, T065 (all repositories) can run in parallel
**Phase 9**: T075, T076, T077, T078 can all run in parallel

---

## Parallel Example: User Story 2 (DOCX Export)

```
# Launch parallel tasks (different files):
Task T027: Create brd-template.docx in DocumentAiGenerator/Templates/
Task T028: Create IDocxGeneratorService interface in DocumentAiGenerator/Services/

# Then sequential (depends on T027, T028):
Task T029: Implement DocxGeneratorService (needs interface + template)
Task T030: Add table generation logic (extends T029)
Task T031: Add TOC generation (extends T029)

# Parallel again:
Task T032: Create PdfExportService (only needs DocxGeneratorService output)
Task T033: Update GeneratedDocumentRepository (independent DB work)

# Then sequential:
Task T034: Update ChatController generate endpoint (needs T029, T033)
Task T035: Update DocumentsController download (needs T033)
Task T036: Register services in DI (needs all above)
```

---

## Implementation Strategy

### MVP First (User Stories 1 + 2 Only)

1. Complete Phase 1: Setup (T001-T006)
2. Complete Phase 2: Foundational (T007-T013)
3. Complete Phase 3: US1 — Context-Aware AI (T014-T026)
4. Complete Phase 4: US2 — DOCX Export (T027-T036)
5. **STOP and VALIDATE**: Test both stories independently
   - US1: Create a BRD session, verify context-aware AI responses with contradiction detection
   - US2: Generate a DOCX file, verify it opens in Word with TOC and formatting
6. Deploy/demo if ready — this delivers the two P1 features that differentiate the system

### Incremental Delivery

1. Setup + Foundational → Foundation ready
2. Add US1 (Context AI) + US2 (DOCX) → Test → Deploy (MVP!)
3. Add US3 (Multi-Model) → Test → Deploy (enhanced AI)
4. Add US4 (Versioning) → Test → Deploy (iterative workflows)
5. Add US5 (Quality Dashboard) → Test → Deploy (quality assurance)
6. Add US6 (Knowledge Base) → Test → Deploy (organizational value)
7. Polish → Final production deployment

---

## Notes

- [P] tasks = different files, no dependencies on in-progress tasks
- [USn] label maps task to specific user story for traceability
- Each user story is independently completable and testable after Foundational phase
- n8n workflow changes should be tested via Postman/curl before wiring .NET integration
- Syncfusion community license must be obtained before starting US2 — register at syncfusion.com/products/communitylicense
- All SQL migration scripts should be idempotent (use IF NOT EXISTS checks) for safe re-runs
- Commit after each task or logical group
