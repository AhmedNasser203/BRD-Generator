# Feature Specification: Wizard Document Builder

**Feature Branch**: `002-wizard-document-builder`
**Created**: 2026-03-21
**Status**: Draft
**Input**: User description: "Make document building easier and clearer with section visibility, inline editing, background AI processing with live preview, and intuitive inputs — currently for BRDs, extensible to any document type."

## Clarifications

### Session 2026-03-21

- Q: Should there be a final document overview/review screen before finalization? → A: Yes — a "Preview" tab is always available showing the full document as it builds, AND a dedicated "Review & Finalize" step appears after all sections are complete with a summary checklist (sections complete, AI processing status, word count) before the user confirms finalization.
- Q: How should the wizard navigation, field input, and preview be arranged on screen? → A: Two-panel layout with tabs — wizard navigation rail on the left side, and the main content area on the right switches between an "Input" tab (for filling fields) and a "Preview" tab (for viewing the full document). Only one tab is visible at a time.
- Q: Should fields within a section be shown all at once or one at a time? → A: All fields in a section displayed simultaneously on a scrollable form. Users can fill them in any order and submit the whole section at once.
- Q: When navigating back to a completed section, what is the default view mode? → A: Read-only summary view by default — shows all field labels and values in a clean format, with an "Edit" button per field or an "Edit Section" button to switch to editable mode. Prevents accidental changes.
- Q: Should the Preview tab notify the user when new AI content arrives while they're on the Input tab? → A: Yes — a notification badge (dot or "3 new" count) appears on the Preview tab when AI-enhanced content arrives while the user is on the Input tab. Badge clears when the user switches to Preview.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Step-by-Step Wizard with Section Overview (Priority: P1)

As a document author, I want to see a clear step-by-step wizard that shows me all sections of my document upfront, highlights which section I'm currently working on, and lets me see which sections are complete — so I always know where I am in the process and how much is left.

Currently, the system presents fields one-by-one with only a progress bar percentage. The user has no visibility into the overall document structure, which sections exist, or which are done. This makes the process feel like filling out an endless form with no end in sight.

The layout uses a two-panel design: a vertical wizard navigation rail on the left listing all selected sections, and a main content area on the right that switches between an "Input" tab and a "Preview" tab. Each section in the rail shows its completion status (not started, in progress, complete). Clicking a section name in the rail switches to the Input tab and loads that section's fields. The current section is visually highlighted. The user can fill fields within a section and click "Next Section" to advance, or click any section in the rail to jump directly to it.

**Why this priority**: This is the foundational UX change that transforms the experience from "filling a mystery form" to "building a structured document." Every other improvement depends on users understanding where they are and what they're building.

**Independent Test**: Can be fully tested by creating a new document session with 3+ sections and verifying the section rail displays, navigation works, and completion status updates correctly. Delivers immediate value by giving users a map of their document.

**Acceptance Scenarios**:

1. **Given** a user has selected a template with 5 sections, **When** the session starts, **Then** the wizard displays all 5 section names in a navigation rail with "not started" status indicators.
2. **Given** a user is on Section 2, **When** they complete all fields in Section 2, **Then** Section 2's status changes to "complete" with a checkmark and the wizard auto-advances to Section 3.
3. **Given** a user is on Section 4, **When** they click Section 1 in the navigation rail, **Then** the wizard navigates back to Section 1 showing all previously entered values.
4. **Given** a user has completed 3 of 5 sections, **When** they view the wizard, **Then** the progress indicator shows "3/5 sections complete" along with the section-level completion badges.

---

### User Story 2 - Live Document Preview with Background AI Processing (Priority: P1)

As a document author, I want the system to call the AI workflow in the background immediately after I submit each field (when I click "Next"), so I can see a live preview of my document building up section by section — instead of waiting until the very end for the entire document to generate.

Currently, AI enhancement happens only after ALL fields are collected, creating a long wait at the end. Instead, each field should be sent to the AI workflow in the background as soon as the user submits it. The live preview panel updates in real-time as AI-enhanced content comes back, showing the document taking shape progressively.

**Why this priority**: This is the core innovation that makes the app feel "like a piece of cake." Users see immediate results for their input, which builds confidence and allows early course correction. It also eliminates the painful end-of-process wait.

**Independent Test**: Can be fully tested by filling 3 fields in sequence, verifying that the AI workflow is called after each field submission, and confirming the preview panel updates with enhanced content within seconds of each submission.

**Acceptance Scenarios**:

1. **Given** a user fills all fields in a section and clicks "Next Section," **When** the section is saved, **Then** the system immediately sends all fields in that section to the AI workflow in the background and advances the user to the next section without waiting for AI responses.
2. **Given** the AI workflow finishes processing a field, **When** the enhanced content is returned, **Then** the Preview tab updates in real-time to show the AI-enhanced version of that field within its section context.
3. **Given** a user has submitted 2 sections and the first section's AI processing is complete but the second is still in progress, **When** the user switches to the Preview tab, **Then** they see the first section with AI-enhanced content and the second section with "processing..." placeholders for pending fields.
4. **Given** the AI workflow fails for a specific field, **When** the error occurs, **Then** the preview shows the user's original input for that field with a subtle indicator that AI enhancement is pending, and the user can continue working on other sections.
5. **Given** a user is filling fields in any section, **When** they click the "Preview" tab, **Then** they see the full document assembled so far (all sections, with AI-enhanced content where available and raw input as fallback) and can switch back to the Input tab to continue editing.

---

### User Story 3 - Inline Section Review and Edit (Priority: P2)

As a document author, I want to review what I've already entered for any completed section and edit individual field values — so I can refine my document as I go rather than having to start over or wait until the end.

Currently, once a field is submitted, there is no way to go back and see or modify the entered value. Users must complete the entire document and then make changes, which is frustrating for iterative refinement.

**Why this priority**: Editing capability is essential for producing quality documents. Without it, users are forced into a rigid linear flow that doesn't match how people actually write — they revise, refine, and rethink as they go. This directly addresses the user's request to "see what I already added on sections and edit it."

**Independent Test**: Can be fully tested by completing a section, navigating back to it, viewing entered values, editing one field, and confirming the updated value is reflected in both the section view and the live preview.

**Acceptance Scenarios**:

1. **Given** a user has completed Section 1 with 3 fields, **When** they click Section 1 in the wizard navigation, **Then** they see a read-only summary view showing all 3 field labels with their entered values in a clean, non-editable format.
2. **Given** a user is viewing a completed section in read-only mode, **When** they click "Edit" on a specific field, **Then** that field switches to editable mode with its current value pre-filled while other fields remain read-only.
3. **Given** a user is viewing a completed section in read-only mode, **When** they click "Edit Section," **Then** all fields in the section switch to editable form mode simultaneously.
4. **Given** a user edits a field value in a completed section, **When** they save the edit, **Then** the system re-sends that field to the AI workflow for re-enhancement, the field returns to read-only mode, and the Preview tab updates when the new result returns.
5. **Given** a user edits a field that has dynamic child fields, **When** they change the parent field value, **Then** the system prompts them that child fields may need to be regenerated and offers the option to update or keep existing children.

---

### User Story 4 - Smart Input Forms with Contextual Guidance (Priority: P2)

As a document author, I want each field to present clear, user-friendly input forms with helpful descriptions, examples, and appropriate input controls — so I understand exactly what information is expected and can provide it easily without confusion.

Currently, fields are rendered with minimal guidance. Users see a field label and an input box, but don't know what kind of content is expected, how detailed it should be, or what format to use. This is especially confusing for structured fields (lists, structured lists, terms).

**Why this priority**: Even with a great wizard and live preview, users will struggle if they don't understand what to type in each field. Clear input guidance reduces cognitive load and produces better initial content, which leads to better AI-enhanced output.

**Independent Test**: Can be fully tested by loading a template with diverse field types and verifying each field displays appropriate guidance, placeholder text, examples, and input controls.

**Acceptance Scenarios**:

1. **Given** a field of type "Textarea" with a prompt defined, **When** the field is rendered, **Then** the user sees a description of what content is expected, a placeholder example, and a character count indicator.
2. **Given** a field of type "List" with dynamic fields enabled, **When** the field is rendered, **Then** the user sees clear instructions like "Enter each item on a separate line. Each item will become its own sub-section for detailed input," along with an example of good input.
3. **Given** a field of type "StructuredList," **When** the field is rendered, **Then** the system provides a structured entry form (e.g., table rows with labeled columns) rather than a plain textarea, making it clear what data goes where.
4. **Given** a field with validation rules, **When** the user types content, **Then** validation feedback appears inline (e.g., "Minimum 50 characters — you have 23") rather than as an error after submission.

---

### User Story 5 - Section-Level Summary Cards (Priority: P3)

As a document author, I want to see a summary card for each completed section in the wizard navigation — showing a brief snapshot of what I entered (e.g., first 2-3 key fields) — so I can quickly assess my document's content without opening each section.

**Why this priority**: Summary cards provide at-a-glance visibility into the document's completeness and content quality. This complements the wizard navigation (US1) by adding content context to the structural overview.

**Independent Test**: Can be fully tested by completing 2+ sections and verifying that summary cards appear in the navigation rail with truncated content from key fields.

**Acceptance Scenarios**:

1. **Given** a user completes a section with a "Project Name" field set to "HR System Upgrade," **When** they view the wizard navigation, **Then** the section's summary card shows "HR System Upgrade" as the lead content.
2. **Given** a section has 8 completed fields, **When** the summary card is displayed, **Then** it shows the first 2-3 most important fields (based on field order) with truncated values, plus a "and 5 more fields" indicator.
3. **Given** a user edits a field in a completed section, **When** the edit is saved, **Then** the summary card updates to reflect the new value.

---

### User Story 6 - Review & Finalize with Document Overview (Priority: P2)

As a document author, when all sections are complete, I want to see a dedicated "Review & Finalize" screen that shows the entire assembled document in a clean read-only view, along with a summary checklist (all sections complete, AI processing status, total word count) — so I can do a final quality check before confirming and downloading.

Since AI processing happens progressively (US2), the final generation step should be near-instant — it just assembles the already-processed sections into the final document format. The Review step gives the user confidence that everything is in order before committing.

**Why this priority**: Elevated to P2 because the user explicitly requested a final overview of the overall document. This is the critical checkpoint between "building" and "done" — without it, users may finalize a document with issues they didn't catch in the incremental preview.

**Independent Test**: Can be fully tested by completing all sections, verifying the Review screen appears with the full document and summary checklist, going back to edit a section, and then finalizing to confirm the document is assembled and downloadable within 2 seconds.

**Acceptance Scenarios**:

1. **Given** all sections are complete and all AI processing has finished, **When** the wizard advances past the last section, **Then** the system presents a "Review & Finalize" screen showing the full document in a clean, scrollable read-only view.
2. **Given** the user is on the Review screen, **When** they view the summary checklist, **Then** it shows: all sections marked complete, AI processing status for each field (all complete / N pending), and total word count of the document.
3. **Given** the user spots an issue on the Review screen, **When** they click a section heading or a "Go back to edit" link, **Then** they are taken back to that section's edit view and can return to Review after making changes.
4. **Given** the user is satisfied with the review, **When** they click "Finalize Document," **Then** the final document is assembled and ready for download within 2 seconds.
5. **Given** some fields are still being AI-processed when the user reaches the Review screen, **When** the system detects pending processing, **Then** it shows a progress indicator for remaining items, disables the "Finalize" button until all processing is complete, and updates the view in real-time as results arrive.

---

### Edge Cases

- What happens when the user closes the browser mid-session? The wizard state (all entered field values and their AI-enhanced results) should be persisted so the user can resume where they left off.
- How does the system handle an AI workflow timeout for a specific field? The system uses the user's original input as fallback content in the preview and retries the AI call once. If the retry also fails, the original value is used in the final document with a subtle indicator.
- What happens when a user edits a field that was already AI-enhanced? The system re-submits the edited value to the AI workflow, shows a "re-processing..." state in the preview for that field, and updates once the new result arrives.
- What happens when the user deselects a section during document creation? If a section has no entered data, it is removed cleanly. If a section has data, the user is warned that entered data will be discarded and must confirm.
- How does the system handle large documents with 30+ fields across 10+ sections? The wizard navigation scrolls if needed, and the live preview uses collapsible sections to remain manageable. Background AI calls are queued to avoid overwhelming the workflow.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: System MUST display a wizard navigation showing all selected sections with their completion status (not started, in progress, complete) at all times during document creation.
- **FR-002**: System MUST allow users to navigate freely between sections by clicking section names in the wizard navigation — both forward and backward.
- **FR-003**: System MUST display all fields within a section simultaneously on a single scrollable form, allowing the user to fill them in any order and submit the entire section at once rather than one field at a time.
- **FR-004**: System MUST send all fields in a section to the AI workflow in the background when the user submits the section (on "Next Section" click), without blocking the user from proceeding to the next section. Each field is processed independently in parallel where possible.
- **FR-005**: System MUST provide a "Preview" tab in the main content area that shows the full document structure with sections and their content, updating in real-time as AI-enhanced content is returned from background processing. Users switch between "Input" and "Preview" tabs in the same content area.
- **FR-006**: System MUST display a read-only summary view when a user navigates back to a completed section, showing all field labels and their entered values in a clean format. The user can switch to edit mode per field (via an "Edit" button) or for the entire section (via an "Edit Section" button).
- **FR-007**: System MUST allow users to edit any previously submitted field value and re-trigger AI processing for that field upon saving the edit.
- **FR-008**: System MUST display contextual guidance for each field, including a description of expected content, placeholder examples, and input-type-appropriate controls (e.g., structured tables for StructuredList fields, multi-line entry for List fields).
- **FR-009**: System MUST show inline validation feedback as the user types, displaying progress toward validation requirements (e.g., character count, format match) rather than post-submission error alerts.
- **FR-010**: System MUST persist all entered field values and AI-enhanced results to the session so users can resume a partially completed document after closing and reopening the browser.
- **FR-011**: System MUST assemble the final document from already-processed AI-enhanced content when the user clicks "Finalize," making the final step near-instant rather than requiring a full re-processing pass.
- **FR-012**: System MUST display summary cards in the wizard navigation for completed sections, showing truncated content from the first 2-3 key fields.
- **FR-013**: System MUST handle AI workflow failures gracefully by showing the user's original input as fallback content in the preview and attempting one automatic retry.
- **FR-014**: System MUST queue background AI processing calls to prevent overwhelming the workflow when multiple fields are submitted in rapid succession.
- **FR-015**: System MUST provide an always-available "Preview" tab in the main content area (alongside the "Input" tab) that shows the full document assembled so far (all sections with AI-enhanced content where available, raw input as fallback), accessible at any point during document creation.
- **FR-016**: System MUST present a dedicated "Review & Finalize" screen after all sections are complete, showing the full document in a clean read-only view with a summary checklist (section completion status, AI processing status per field, total word count).
- **FR-017**: System MUST allow users to navigate from the Review screen back to any section for editing, and return to the Review screen after changes are made.
- **FR-018**: System MUST display a notification badge on the "Preview" tab when new AI-enhanced content arrives while the user is on the "Input" tab. The badge shows the count of newly processed fields and clears when the user switches to the Preview tab.

### Key Entities

- **Wizard Session**: Represents the active document-building session. Tracks which sections are selected, which are complete, and the current active section. Extends the existing Session concept with section-level progress tracking.
- **Section State**: Represents the completion state of a section within a wizard session. Contains the list of fields, their entered values, their AI-enhanced values, and the section's overall status (not started, in progress, complete).
- **Field Entry**: Represents a single field's data within a section. Holds the user's raw input, the AI-enhanced output (if available), the processing status (pending, processing, complete, failed), and timestamps.
- **Preview Document**: Represents the live-assembled document that updates progressively. Contains ordered sections with their latest content (AI-enhanced where available, raw input as fallback).

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Users can complete a full document (template selection through finalized output) with 80% fewer perceived wait moments compared to the current sequential flow — measured by eliminating the end-of-process generation wait.
- **SC-002**: 90% of users can navigate to any previously completed section and view their entered content within 2 clicks from any point in the wizard.
- **SC-003**: Users can see the first AI-enhanced content appear in the live preview within 10 seconds of submitting their first field.
- **SC-004**: Document finalization (assembling the final output after all sections are complete) takes less than 3 seconds.
- **SC-005**: 85% of users can complete a document without needing to ask for help about what to enter in any field — validated through contextual guidance reducing ambiguity.
- **SC-006**: Users can resume an interrupted session and see all previously entered data intact, with the wizard positioned at the correct section.
- **SC-007**: The wizard interface clearly communicates document progress — users can identify how many sections are complete, in progress, and remaining at a glance.

## Assumptions

- The existing n8n workflow endpoint and AI processing logic remain unchanged; this feature changes when and how fields are sent, not the processing itself.
- The existing template/section/field data model in the database supports all needed metadata (descriptions, examples, field types) — additional guidance content may need to be added to field records.
- The SignalR hub connection is reliable enough for real-time preview updates; the existing infrastructure handles bidirectional communication.
- Users work on one document at a time per session; multi-document parallel editing is out of scope.
- The "any document type" extensibility is supported by the existing template system — no structural changes are needed to support document types beyond BRDs, only new template data.
