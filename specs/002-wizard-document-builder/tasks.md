# Tasks: Wizard Document Builder

**Input**: Design documents from `/specs/002-wizard-document-builder/`
**Prerequisites**: plan.md (required), spec.md (required), research.md, data-model.md, contracts/

**Tests**: No automated test framework in place. Tests are NOT included. Manual testing via browser per quickstart.md checklist.

**Organization**: Tasks are grouped by user story to enable independent implementation and testing of each story.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Can run in parallel (different files, no dependencies)
- **[Story]**: Which user story this task belongs to (e.g., US1, US2, US3)
- Include exact file paths in descriptions

---

## Phase 1: Setup

**Purpose**: Database migration and new model/service scaffolding

- [X] T001 Run database migration script to add `WizardState` column to Sessions table, `AiProcessingStatus` and `ProcessedAt` columns to GeneratedFields table, and create index `IX_GeneratedFields_SessionId_AiProcessingStatus` per `specs/002-wizard-document-builder/data-model.md` migration section
- [X] T002 Add new DTO classes (`WizardStateDto`, `WizardSectionDto`, `SubmitSectionRequest`, `UpdateFieldRequest`, `SectionFieldsDto`, `FieldWithValueDto`, `ReviewSummaryDto`, `ReviewSectionDto`, `PreviewDocumentDto`) to `DocumentAiGenerator/Models/DocumentDocumentsModels.cs` per data-model.md entity definitions
- [X] T003 Register `WizardStateService` and `BackgroundAiProcessor` as scoped services in `DocumentAiGenerator/Program.cs` DI container

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Core services that ALL user stories depend on — wizard state management and repository extensions

**WARNING**: No user story work can begin until this phase is complete

- [X] T004 Create `DocumentAiGenerator/Services/WizardStateService.cs` with methods: `InitializeWizardStateAsync(string sessionId, List<SectionDto> sections)` to create initial WizardState JSON; `GetWizardStateAsync(string sessionId)` to parse and return `WizardStateDto`; `UpdateSectionStatusAsync(string sessionId, int sectionId, string status)` to update section status; `SetCurrentSectionAsync(string sessionId, int sectionIndex)` to navigate wizard; `IsAllSectionsCompleteAsync(string sessionId)` to check completion. Use `SessionRepository` for DB access, serialize/deserialize WizardState JSON column
- [X] T005 Extend `DocumentAiGenerator/Repositories/GeneratedDocumentRepository.cs` with methods: `GetFieldsBySectionAsync(string sessionId, int sectionId)` returning `IEnumerable<GeneratedDocumentFieldDto>` with AiProcessingStatus; `SaveSectionFieldsAsync(string sessionId, int sectionId, Dictionary<int, object> fieldValues)` to bulk-insert field values; `UpdateFieldValueAsync(int generatedFieldId, string newValue)` to update single field; `UpdateFieldAiStatusAsync(int generatedFieldId, int status, DateTime? processedAt)` to set AiProcessingStatus; `GetAiProcessingCountsAsync(string sessionId)` returning counts by status for review summary
- [X] T006 Extend `DocumentAiGenerator/Repositories/SessionRepository.cs` with methods: `GetWizardStateAsync(string sessionId)` returning WizardState JSON string; `UpdateWizardStateAsync(string sessionId, string wizardStateJson)` to persist WizardState JSON column
- [X] T007 Create `DocumentAiGenerator/Services/BackgroundAiProcessor.cs` with method `ProcessSectionFieldsAsync(string sessionId, int sectionId, List<GeneratedDocumentFieldDto> fields, string userId)`. Implementation: use `Task.Run` to process fields asynchronously; use `SemaphoreSlim(3)` to limit concurrent n8n calls; for each field with `DataProcessingTypeId == 2`: set status to 1 (processing), call `DynamicDocumentGenerator.ProcessFieldWithN8nAsync`, update DB with enhanced value and status 2 (complete) or 3 (failed), push `FieldProcessingComplete` or `FieldProcessingFailed` event via `IHubContext<ChatHub>` to user group `user_{userId}`; after all fields done, push `SectionAiComplete` event. Inject: `IHubContext<ChatHub>`, `DynamicDocumentGenerator`, `GeneratedDocumentRepository`, `IServiceScopeFactory` (for scoped DB access in background task)

**Checkpoint**: Foundation ready — user story implementation can now begin

---

## Phase 3: User Story 1 — Step-by-Step Wizard with Section Overview (Priority: P1) MVP

**Goal**: Transform the UI from single-field-at-a-time to a two-panel wizard layout with section navigation rail, section-level forms, and section submission

**Independent Test**: Create a new session with 3+ sections. Verify the wizard rail displays all sections with "not started" status. Fill all fields in section 1, click "Next Section". Verify section 1 shows "complete" with checkmark, wizard advances to section 2. Click section 1 in the rail — verify it shows entered values. Complete all sections — verify "3/3 sections complete" in progress.

### Implementation for User Story 1

- [X] T008 [US1] Extend `DocumentAiGenerator/Services/ChatService.cs` with method `SubmitSectionAsync(string sessionId, string userId, int sectionId, Dictionary<int, object> fieldValues)`: validate all field values against their `ValidationRules` (parse JSON, check minLength/maxLength/required); save field values to GeneratedFields via repository; call `WizardStateService.UpdateSectionStatusAsync` to set section as "complete"; call `WizardStateService.SetCurrentSectionAsync` to advance to next section index; return updated `WizardStateDto`. Also add `GetSectionFieldsAsync(string sessionId, int sectionId)` returning `SectionFieldsDto` with all fields and their current values
- [X] T009 [US1] Extend `DocumentAiGenerator/Services/DynamicSessionManager.cs` — in `StartSessionAsync` method, after session creation, call `WizardStateService.InitializeWizardStateAsync` passing the selected sections (fetched from `DynamicTemplateService.GetSectionsAsync`). Set the initial `currentSectionIndex` to 0
- [X] T010 [US1] Add new SignalR hub methods to `DocumentAiGenerator/Hubs/ChatHub.cs`: `SubmitSection(string sessionId, int sectionId, string fieldValuesJson)` — parse fieldValues JSON to `Dictionary<int, object>`, call `ChatService.SubmitSectionAsync`, send `WizardStateUpdated` event to caller; `GetSectionFields(string sessionId, int sectionId)` — call `ChatService.GetSectionFieldsAsync`, send `SectionFieldsReceived` event; `GetWizardState(string sessionId)` — call `WizardStateService.GetWizardStateAsync`, send `WizardStateUpdated` event. Add error handling wrapping each method with try/catch sending `Error` event on failure
- [X] T011 [US1] Add new API endpoints to `DocumentAiGenerator/Controllers/ChatController.cs`: `POST /api/chat/document-sessions/{sessionId}/sections/{sectionId}/submit` calling `ChatService.SubmitSectionAsync`; `GET /api/chat/document-sessions/{sessionId}/sections/{sectionId}/fields` calling `ChatService.GetSectionFieldsAsync`; `GET /api/chat/document-sessions/{sessionId}/wizard-state` calling `WizardStateService.GetWizardStateAsync`
- [X] T012 [US1] Restructure `DocumentAiGenerator/Views/Chat/_MainDocument.cshtml` — replace existing `#documentCreation` section with new wizard layout: `#wizardContainer` div containing `#wizardRail` (left panel, 280px fixed width) and `#wizardContent` (right panel, flex-grow). Inside `#wizardRail`: section list `#sectionList` with section items showing status badges. Inside `#wizardContent`: tab bar with "Input" tab (active by default) and "Preview" tab, `#inputTabPanel` div, `#previewTabPanel` div (hidden), `#reviewScreen` div (hidden). Keep existing `#welcomeContent` for landing state and `#documentPreview` + `#qualityDashboard` for post-finalization
- [X] T013 [US1] Add wizard CSS styles to `DocumentAiGenerator/Views/Chat/_MainDocument.cshtml` (inline styles or linked stylesheet): `#wizardContainer` as `display:flex; height:100%`; `#wizardRail` as `width:280px; flex-shrink:0; overflow-y:auto; border-right:1px solid #e0e0e0; padding:16px`; `#wizardContent` as `flex-grow:1; display:flex; flex-direction:column`; tab bar styling; `.section-item` with status indicators (circle icons: gray=not_started, blue=in_progress, green=complete); `.tab-panel` with `display:none` default and `.tab-panel.active` with `display:block`; RTL support matching existing app direction
- [X] T014 [US1] Major refactor of `DocumentAiGenerator/wwwroot/js/document-app.js` — add new properties: `wizardState` (WizardStateDto mirror), `activeTab` ('input'|'preview'), `sectionFieldValues` (cache per section). Add new method `renderWizard(wizardState)`: render section rail items from `wizardState.sections` array, each showing `displayName`, status badge icon, click handler calling `navigateToSection(index)`. Add method `navigateToSection(sectionIndex)`: update `wizardState.currentSectionIndex`, highlight active section in rail, load section fields via `GetSectionFields` hub call, render section form or read-only view based on section status. Add method `renderSectionForm(sectionId, fields)`: build HTML form with all fields rendered simultaneously (using existing field type rendering logic adapted from `updateProgress` — input/textarea/select/checkbox/radio based on `fieldType`), add "Next Section" button calling `submitSection(sectionId)`
- [X] T015 [US1] Add `submitSection(sectionId)` method to `DocumentAiGenerator/wwwroot/js/document-app.js`: collect all field values from the form into a `Dictionary<fieldId, value>`, validate required fields client-side, invoke `SubmitSection` SignalR hub method with sessionId, sectionId, and JSON-serialized fieldValues. Add SignalR event handler for `WizardStateUpdated`: update `this.wizardState`, call `renderWizard()` to refresh rail, auto-navigate to next section. Add handler for `SectionFieldsReceived`: render section form or read-only view. Modify `SessionStarted` handler: call `GetWizardState` to initialize wizard, then call `renderWizard` and `navigateToSection(0)` instead of existing single-field flow
- [X] T016 [US1] Update `DocumentAiGenerator/Views/Chat/_Scripts.cshtml` — in the `DocumentGeneratorApp` initialization section, register new SignalR event handlers: `WizardStateUpdated`, `SectionFieldsReceived`, `FieldProcessingComplete`, `FieldProcessingFailed`, `SectionAiComplete`, `PreviewDocumentReady`, `ReviewSummaryReady`. Add `switchTab(tabName)` global function to toggle `#inputTabPanel` and `#previewTabPanel` visibility

**Checkpoint**: At this point, the wizard layout is functional — users can see sections, fill forms, submit sections, and navigate between them. No AI processing or preview yet.

---

## Phase 4: User Story 2 — Live Document Preview with Background AI Processing (Priority: P1)

**Goal**: AI processing fires in the background per section on submit, and a Preview tab shows the document building up in real-time

**Independent Test**: Fill section 1 fields and click "Next Section". Switch to Preview tab within 10 seconds. Verify section 1 content appears (AI-enhanced or "processing..." placeholders). Wait for AI to complete — verify preview updates in real-time. Check notification badge on Preview tab while on Input tab.

### Implementation for User Story 2

- [X] T017 [US2] Wire background AI processing into section submission flow in `DocumentAiGenerator/Services/ChatService.cs` — in `SubmitSectionAsync`, after saving field values and updating wizard state, call `BackgroundAiProcessor.ProcessSectionFieldsAsync` (fire-and-forget via `Task.Run` wrapping the call, passing `IServiceScopeFactory` for scoped service resolution in the background task). Pass the saved `GeneratedDocumentFieldDto` list, sessionId, sectionId, and userId
- [X] T018 [US2] Add preview assembly method to `DocumentAiGenerator/Services/GeneratedDocumentService.cs`: `GetPreviewDocumentAsync(string sessionId)` returning `PreviewDocumentDto`. Implementation: get all `GeneratedFields` for session grouped by section; for each field, use `AiEnhancedValue` if `AiProcessingStatus == 2`, otherwise use `FieldValue`; for fields with `AiProcessingStatus == 1`, insert `<!-- processing:fieldId -->` placeholder; assemble markdown using same logic as `DynamicDocumentGenerator.GenerateDocumentAsync` (section headers, field formatting); count total/processed/pending fields; return `PreviewDocumentDto` with content, counts, and pending field IDs
- [X] T019 [US2] Add `GetPreviewDocumentAsync(string sessionId)` to `DocumentAiGenerator/Services/ChatService.cs` delegating to `GeneratedDocumentService.GetPreviewDocumentAsync`. Add `GetPreviewDocument(string sessionId)` hub method to `DocumentAiGenerator/Hubs/ChatHub.cs` sending `PreviewDocumentReady` event. Add `GET /api/chat/document-sessions/{sessionId}/preview` endpoint to `DocumentAiGenerator/Controllers/ChatController.cs`
- [X] T020 [US2] Implement Preview tab rendering in `DocumentAiGenerator/wwwroot/js/document-app.js`: add `renderPreviewTab()` method that invokes `GetPreviewDocument` SignalR hub call; add `PreviewDocumentReady` event handler that renders the returned markdown content as HTML in `#previewTabPanel` (implement lightweight `markdownToHtml(md)` function handling: `#`→h1, `##`→h2, `**`→bold, `-`→list items, `\n\n`→paragraphs, `<!-- processing:X -->`→spinning indicator span); replace processing placeholders with a subtle "Processing..." animated indicator
- [X] T021 [US2] Implement tab switching in `DocumentAiGenerator/wwwroot/js/document-app.js`: update `switchTab(tabName)` to toggle `active` class on tab panels and tab buttons; when switching to 'preview': reset `previewNewCount = 0`, call `updatePreviewBadge()`, call `renderPreviewTab()` to fetch latest content; when switching to 'input': no special action. Wire tab button click handlers in `renderWizard()`
- [X] T022 [US2] Implement notification badge in `DocumentAiGenerator/wwwroot/js/document-app.js`: add `previewNewCount` property (initialized to 0); in `FieldProcessingComplete` event handler: if `this.activeTab === 'input'`, increment `previewNewCount` and call `updatePreviewBadge()`; add `updatePreviewBadge()` method that shows/hides a `<span class="preview-badge">` element on the Preview tab button with the count (hide when 0). Add CSS for `.preview-badge`: small red circle with white text, positioned top-right of the Preview tab button

**Checkpoint**: Wizard with section submission + background AI processing + live Preview tab with notification badge. Core document building experience is functional.

---

## Phase 5: User Story 3 — Inline Section Review and Edit (Priority: P2)

**Goal**: Users can navigate back to completed sections, see their entered values in read-only mode, and edit individual fields or the entire section

**Independent Test**: Complete section 1. Click section 1 in the rail. Verify read-only summary view with field labels and values. Click "Edit" on one field — verify it becomes editable. Save the edit — verify AI re-processing triggers and Preview tab updates.

### Implementation for User Story 3

- [X] T023 [US3] Add `UpdateFieldAsync(string sessionId, string userId, int fieldId, object newValue)` to `DocumentAiGenerator/Services/ChatService.cs`: validate new value against field's ValidationRules; update `FieldValue` in GeneratedFields via repository; clear `AiEnhancedValue`; set `AiProcessingStatus = 0`; trigger `BackgroundAiProcessor` for this single field; return success. Add `UpdateField(string sessionId, int fieldId, string newValue)` hub method to `DocumentAiGenerator/Hubs/ChatHub.cs`. Add `PUT /api/chat/document-sessions/{sessionId}/fields/{fieldId}` endpoint to `DocumentAiGenerator/Controllers/ChatController.cs`
- [X] T024 [US3] Implement `renderSectionReadonly(sectionId, fields)` method in `DocumentAiGenerator/wwwroot/js/document-app.js`: render a card layout showing each field as a label-value pair (`<div class="field-summary"><span class="field-label">DisplayName</span><span class="field-value">currentValue</span><button class="edit-field-btn" data-field-id="X">Edit</button></div>`); add "Edit Section" button at the top; style with clean read-only formatting (gray background, no input borders)
- [X] T025 [US3] Implement field-level and section-level edit mode in `DocumentAiGenerator/wwwroot/js/document-app.js`: `editField(fieldId)` method — replace the read-only field display with the appropriate input control (pre-filled with current value), show "Save" and "Cancel" buttons; `saveFieldEdit(fieldId)` method — get new value from input, invoke `UpdateField` hub method, revert field to read-only display with updated value; `editSection(sectionId)` method — re-render the entire section using `renderSectionForm()` with current values pre-filled, change "Next Section" button to "Save Section"; `cancelFieldEdit(fieldId)` — revert to read-only display without saving
- [X] T026 [US3] Update `navigateToSection(sectionIndex)` in `DocumentAiGenerator/wwwroot/js/document-app.js` to check section status: if status is `complete`, call `renderSectionReadonly(sectionId, fields)`; if status is `not_started` or `in_progress`, call `renderSectionForm(sectionId, fields)`. This ensures the correct view mode when clicking sections in the rail

**Checkpoint**: Users can now review completed sections in read-only mode and edit individual fields or entire sections with AI re-processing

---

## Phase 6: User Story 4 — Smart Input Forms with Contextual Guidance (Priority: P2)

**Goal**: Each field displays clear guidance, examples, placeholder text, and inline validation feedback based on its type and configuration

**Independent Test**: Load a template with diverse field types (Textarea, List, StructuredList, Select). Verify each field shows its HelpText as a description, PlaceholderText as placeholder, and appropriate input controls. Type in a Textarea field with minLength=50 — verify inline character count shows "12/50 characters".

### Implementation for User Story 4

- [X] T027 [US4] Implement `renderFieldWithGuidance(field)` method in `DocumentAiGenerator/wwwroot/js/document-app.js`: wrap each field in a `<div class="field-wrapper">` with: `<label>` with DisplayName + required indicator (`*` if IsRequired); `<p class="field-help">` with HelpText content (if available); appropriate input control based on FieldType enum (Text→input[type=text], Textarea→textarea with rows=5, Number→input[type=number], Date→input[type=date], Boolean→toggle checkbox, Select→select with options from parsed FieldOptions JSON, List→textarea with guidance "Enter each item on a separate line", StructuredList→dynamic table with add/remove rows and labeled columns parsed from FieldOptions, Email→input[type=email], Checkbox→checkbox group from FieldOptions, Radio→radio group from FieldOptions); PlaceholderText as the HTML placeholder attribute; character count indicator for Textarea fields showing `currentLength / maxLength`
- [X] T028 [US4] Implement `renderInlineValidation(field, inputElement)` in `DocumentAiGenerator/wwwroot/js/document-app.js`: attach `input` event listener to the field's input element; on each keystroke: parse `ValidationRules` JSON (minLength, maxLength, pattern); show real-time feedback below the field in a `<span class="validation-feedback">` — green checkmark when valid, orange warning with progress text (e.g., "Minimum 50 characters — you have 23") when below minimum, red warning when exceeding maximum or pattern mismatch; for required fields: show "Required" indicator if empty on blur
- [X] T029 [US4] Update `renderSectionForm()` in `DocumentAiGenerator/wwwroot/js/document-app.js` to use `renderFieldWithGuidance(field)` for each field instead of basic input rendering. Wire `renderInlineValidation()` to each rendered field's input element. Add CSS styles for `.field-wrapper`, `.field-help`, `.validation-feedback`, `.required-indicator` — help text in muted color, validation feedback with colored left border (green/orange/red)

**Checkpoint**: All form fields now display with contextual guidance, appropriate input controls, and real-time inline validation

---

## Phase 7: User Story 6 — Review & Finalize with Document Overview (Priority: P2)

**Goal**: After all sections are complete, show a dedicated Review & Finalize screen with full document view, summary checklist, and instant finalization

**Independent Test**: Complete all sections in a document. Verify the Review & Finalize screen appears automatically showing the full document and summary checklist (all sections complete, AI processing counts, word count). Click a section heading — verify navigation back to that section for editing. Click "Finalize Document" — verify document is assembled and downloadable within 2 seconds.

### Implementation for User Story 6

- [X] T030 [US6] Add `GetReviewSummaryAsync(string sessionId)` to `DocumentAiGenerator/Services/WizardStateService.cs`: build `ReviewSummaryDto` by querying wizard state for section statuses, querying `GeneratedDocumentRepository.GetAiProcessingCountsAsync` for field-level AI status counts, calculating word count from all field values (raw + enhanced), and setting `IsReadyToFinalize = true` when all sections complete and no fields have `AiProcessingStatus == 1` (processing). Add `GetReviewSummary(string sessionId)` hub method to `DocumentAiGenerator/Hubs/ChatHub.cs` sending `ReviewSummaryReady` event. Add `GET /api/chat/document-sessions/{sessionId}/review-summary` endpoint to `DocumentAiGenerator/Controllers/ChatController.cs`
- [X] T031 [US6] Implement `renderReviewScreen()` in `DocumentAiGenerator/wwwroot/js/document-app.js`: invoke `GetPreviewDocument` and `GetReviewSummary` hub calls; render `#reviewScreen` div with: full document content (markdown-to-HTML, same as Preview tab), summary checklist panel showing section completion badges, AI processing status bar (X of Y fields processed, with pending/failed counts), total word count, "Finalize Document" button (disabled if `isReadyToFinalize == false` with tooltip "Waiting for AI processing to complete"); add click handlers on section headings in the review document to call `navigateToSection()` for quick editing
- [X] T032 [US6] Auto-trigger Review screen in `DocumentAiGenerator/wwwroot/js/document-app.js`: in `WizardStateUpdated` handler, after updating wizard state, check if `wizardState.sections.every(s => s.status === 'complete')` — if all sections complete and `currentSectionIndex` has advanced past the last section, automatically call `renderReviewScreen()` and hide the tab bar. Add "Back to Editing" button on Review screen that restores the tab bar and navigates to the last section. Wire "Finalize Document" button to existing `generateDocument()` method (which calls `GenerateDocument` on the hub)
- [X] T033 [US6] Handle real-time AI completion on the Review screen in `DocumentAiGenerator/wwwroot/js/document-app.js`: in `FieldProcessingComplete` handler, if Review screen is active, update the document content inline (replace the "processing..." indicator for that field with the enhanced value) and update the summary checklist counts; in `SectionAiComplete` handler, if all fields are now processed, enable the "Finalize Document" button

**Checkpoint**: Complete document building experience — wizard → section forms → preview → review → finalize

---

## Phase 8: User Story 5 — Section-Level Summary Cards (Priority: P3)

**Goal**: Completed sections in the wizard rail show a summary card with truncated content from key fields

**Independent Test**: Complete section 1 with a "Project Name" field set to "HR System Upgrade". Verify the section's summary card in the rail shows "HR System Upgrade" as lead content. Complete section 2 with 8 fields — verify card shows first 2-3 fields with truncated values plus "and 5 more fields".

### Implementation for User Story 5

- [X] T034 [US5] Implement `renderSummaryCard(sectionId, fields)` in `DocumentAiGenerator/wwwroot/js/document-app.js`: take the section's field list (from cached `sectionFieldValues`); select the first 2-3 fields that have values (by `sortOrder`); render a compact card below the section name in the rail: field label in muted small text, field value truncated to 60 characters with "..." suffix; if more than 3 fields have values, add "and N more fields" in muted text; add CSS for `.summary-card`: small font, muted colors, compact padding, max-height with overflow hidden
- [X] T035 [US5] Wire summary cards into wizard flow in `DocumentAiGenerator/wwwroot/js/document-app.js`: in `renderWizard()`, for each section with status `complete`, call `renderSummaryCard(sectionId, cachedFields)` below the section item in the rail; in `WizardStateUpdated` handler, refresh summary cards for newly completed sections; in `FieldProcessingComplete` handler, if the field's section is complete, update the summary card to reflect AI-enhanced values (use enhanced value if available for preview in card)

**Checkpoint**: Full wizard experience with summary cards providing at-a-glance content visibility

---

## Phase 9: Polish & Cross-Cutting Concerns

**Purpose**: Edge cases, session persistence, error handling, and backward compatibility

- [X] T036 Session resume support in `DocumentAiGenerator/wwwroot/js/document-app.js`: update `SessionContinued` handler — if the session has a `WizardState` (non-null), call `GetWizardState` and `renderWizard()` to restore wizard at the correct section position; if `WizardState` is null, fall back to existing legacy single-field flow. Ensure `sectionFieldValues` cache is repopulated by calling `GetSectionFields` for each completed section
- [X] T037 [P] AI failure handling and retry in `DocumentAiGenerator/Services/BackgroundAiProcessor.cs`: on `ProcessFieldWithN8nAsync` failure, set `AiProcessingStatus = 3` (failed), push `FieldProcessingFailed` event, then attempt one automatic retry after 5 seconds using existing `N8nService` retry config; if retry succeeds, update status to 2 and push `FieldProcessingComplete`; if retry also fails, leave status at 3. In `DocumentAiGenerator/wwwroot/js/document-app.js`, `FieldProcessingFailed` handler: show subtle warning icon next to the field in Preview tab with tooltip "AI enhancement failed — using original input"
- [X] T038 [P] Large document handling in `DocumentAiGenerator/wwwroot/js/document-app.js`: for wizard rail with 10+ sections, add `overflow-y: auto` with max-height and scrollbar styling; for Preview tab with long content, add collapsible section headers (click `##` header to expand/collapse section content); for BackgroundAiProcessor in `DocumentAiGenerator/Services/BackgroundAiProcessor.cs`, queue fields sequentially when section has 10+ fields to avoid overwhelming n8n (reduce `SemaphoreSlim` to 2 for large sections)
- [X] T039 [P] Dynamic fields support within section forms in `DocumentAiGenerator/wwwroot/js/document-app.js`: when rendering a field with `includeDynamicFields == true`, show the List/Textarea input with clear guidance ("Enter each item on a separate line"); on section submission, if parent field has dynamic children, create dynamic field entries via existing `GetDynamicFields` hub method; render dynamic child fields below the parent field in the section form. When editing a parent field with existing children, show confirmation prompt before clearing children
- [X] T040 Backward compatibility guard in `DocumentAiGenerator/Hubs/ChatHub.cs`: in `StartSession`, check if session was created via legacy flow (no wizard state) and maintain existing single-field `ProcessDocumentField` behavior; in `ContinueSession`, check `WizardState` column — if null, use existing legacy flow; if populated, send `WizardStateUpdated` event. Ensure all existing SignalR events (`SessionProgress`, `DynamicFieldsProgress`, etc.) continue to fire for legacy sessions
- [X] T041 CSS refinements and RTL polish in `DocumentAiGenerator/Views/Chat/_MainDocument.cshtml`: ensure wizard rail is on the right side for RTL layout (flex-direction: row-reverse or explicit right-side positioning); ensure tab bar reads right-to-left; ensure summary cards and validation messages are RTL-aligned; test all wizard interactions in the existing Arabic UI context
- [ ] T042 Run quickstart.md testing checklist — manual browser testing required — manually verify all 9 test scenarios from `specs/002-wizard-document-builder/quickstart.md` testing section

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: No dependencies — can start immediately
- **Foundational (Phase 2)**: Depends on Phase 1 completion — BLOCKS all user stories
- **US1 (Phase 3)**: Depends on Phase 2 — must complete before US2
- **US2 (Phase 4)**: Depends on US1 (wizard layout must exist for Preview tab)
- **US3 (Phase 5)**: Depends on US1 (section navigation must exist for read-only view)
- **US4 (Phase 6)**: Depends on US1 (section forms must exist for guidance enhancement)
- **US6 (Phase 7)**: Depends on US2 (preview assembly must exist for Review screen)
- **US5 (Phase 8)**: Depends on US1 (wizard rail must exist for summary cards)
- **Polish (Phase 9)**: Depends on all desired user stories being complete

### User Story Dependencies

```
Phase 1 (Setup)
    ↓
Phase 2 (Foundation)
    ↓
Phase 3 (US1 - Wizard) ← MVP
    ├──→ Phase 4 (US2 - Preview + AI) ──→ Phase 7 (US6 - Review)
    ├──→ Phase 5 (US3 - Edit)
    ├──→ Phase 6 (US4 - Smart Forms)
    └──→ Phase 8 (US5 - Summary Cards)
              ↓
        Phase 9 (Polish)
```

### Within Each User Story

- Models/DTOs before services
- Services before hub methods
- Hub methods before API endpoints
- Backend before frontend
- Core rendering before interaction handlers

### Parallel Opportunities

- T002 and T003 (Setup) can run in parallel after T001
- T004, T005, T006 (Foundation) can run in parallel with each other
- T007 depends on T005 (uses repository methods)
- After US1 is complete: US3, US4, US5 can all start in parallel (they modify different parts of document-app.js but focus on different methods)
- US2 and US3 can start in parallel after US1 (US2 adds Preview tab, US3 adds read-only view — different code paths)
- T037, T038, T039 (Polish) can run in parallel

---

## Parallel Example: Foundation Phase

```text
# These can run in parallel (different files):
Task T004: Create WizardStateService.cs (new file)
Task T005: Extend GeneratedDocumentRepository.cs (repository layer)
Task T006: Extend SessionRepository.cs (repository layer)

# Then sequentially:
Task T007: Create BackgroundAiProcessor.cs (depends on T005 repository methods)
```

## Parallel Example: After US1 Complete

```text
# These can all start in parallel (different concerns):
Phase 5 (US3): Read-only view + edit mode (renderSectionReadonly, editField methods)
Phase 6 (US4): Field guidance + validation (renderFieldWithGuidance, renderInlineValidation methods)
Phase 8 (US5): Summary cards (renderSummaryCard method)
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Complete Phase 1: Setup (T001-T003)
2. Complete Phase 2: Foundation (T004-T007)
3. Complete Phase 3: US1 — Wizard (T008-T016)
4. **STOP and VALIDATE**: Test wizard navigation, section forms, section submission
5. Deploy/demo the wizard layout as MVP

### Incremental Delivery

1. Setup + Foundation → Core infrastructure ready
2. Add US1 (Wizard) → Test independently → **MVP deployed**
3. Add US2 (Preview + AI) → Test independently → Background AI + Preview working
4. Add US3 (Edit) + US4 (Smart Forms) in parallel → Review/edit capability + better forms
5. Add US6 (Review) → Full end-to-end flow with finalization
6. Add US5 (Summary Cards) → Polish the navigation experience
7. Polish phase → Edge cases, RTL, backward compatibility

### Single Developer Strategy

1. Phase 1 + 2: Setup + Foundation (T001-T007) — ~1 session
2. Phase 3: US1 Wizard (T008-T016) — ~2 sessions (heaviest phase, major UI refactor)
3. Phase 4: US2 Preview (T017-T022) — ~1 session
4. Phase 5 + 6: US3 Edit + US4 Forms (T023-T029) — ~1 session
5. Phase 7: US6 Review (T030-T033) — ~1 session
6. Phase 8 + 9: US5 Cards + Polish (T034-T042) — ~1 session

---

## Notes

- [P] tasks = different files, no dependencies
- [Story] label maps task to specific user story for traceability
- Each user story should be independently completable and testable
- Commit after each task or logical group
- Stop at any checkpoint to validate story independently
- The existing legacy single-field flow MUST continue to work for sessions without WizardState (backward compatibility)
- All UI changes must respect the existing RTL (Arabic) layout direction
