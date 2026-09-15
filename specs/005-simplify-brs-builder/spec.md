# Feature Specification: Simplified BRS Builder with Field-by-Field AI Enrichment

**Feature Branch**: `005-simplify-brs-builder`  
**Created**: 2026-04-08  
**Status**: Draft  
**Input**: User description: "Simplify BRS building: remove starter generation, field-by-field AI enrichment with DB-stored system prompts, handle complex BUSINESS_PROCESSES section with nested activities/fields/rules"

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Quick BRS Creation Without Brief Generation (Priority: P1)

A business analyst wants to start building a new BRS document. Instead of being forced to write a brief description and wait for the system to auto-generate all fields (the current "starter generation" step), they simply enter the BRS project name and are immediately taken to the wizard where they can begin filling in sections field by field.

**Why this priority**: This is the foundation change — removing the bottleneck of the brief generation step. Every other improvement depends on the wizard being the primary entry point. Users currently wait for AI generation of the entire document before they can start editing, which is slow and often produces content that needs heavy revision anyway.

**Independent Test**: Can be fully tested by creating a new BRS, entering only a project name, and confirming the wizard opens immediately with empty fields ready for input.

**Acceptance Scenarios**:

1. **Given** a user is on the document creation screen, **When** they enter a project name and select a template, **Then** the wizard opens directly at the first section with empty fields ready for input (no brief input step, no generation wait time).
2. **Given** a user has opened the wizard for a new BRS, **When** they view the wizard, **Then** all sections from the template are listed in the sidebar with "not started" status and no pre-populated content.
3. **Given** a user has selected sections for their BRS, **When** the wizard initializes, **Then** the first section's fields are displayed with labels, help text, and input controls appropriate to each field type.

---

### User Story 2 - Field-by-Field AI Enrichment (Priority: P1)

A business analyst fills in a field (e.g., "Project Scope" or "Stakeholders") with their rough input. Upon submitting that field, the system sends the user's input along with a strong, field-specific system prompt (stored in the database) to the AI workflow. The AI returns a refined, enriched, and well-structured version of the content. The user sees both their original input and the AI-enhanced version, and can accept, edit, or re-generate.

**Why this priority**: This is the core value proposition — each field gets individually enriched rather than bulk-generating the entire document. This produces higher-quality output because each prompt is tailored to its specific field's requirements and context.

**Independent Test**: Can be fully tested by entering rough text into any single field, submitting it, and verifying the AI returns an enriched version using the field's dedicated system prompt.

**Acceptance Scenarios**:

1. **Given** a user enters rough text into a field and submits it, **When** the AI processes the field, **Then** the system sends the user's input together with the field's dedicated system prompt and context from previously completed fields to the AI workflow.
2. **Given** the AI has returned an enriched result for a field, **When** the user views the result, **Then** they see the AI-enhanced content displayed in a preview panel alongside their original input.
3. **Given** an AI-enriched result is displayed, **When** the user is not satisfied, **Then** they can edit the enhanced content directly, re-submit for another enrichment pass, or revert to their original input.
4. **Given** the AI is processing a field, **When** the user views the wizard, **Then** they see a real-time progress indicator for that field and can continue working on other fields in parallel.
5. **Given** a field has been AI-enriched, **When** context is built for enriching subsequent fields, **Then** the enriched value of previously completed fields is included as context to maintain document consistency.

---

### User Story 3 - Building Business Processes with Nested Activities (Priority: P1)

A business analyst reaches the "Business Processes" (إجراءات العمل) section — the most complex part of the BRS. They need to define multiple business processes, each containing: a title (عنوان الاجراء), description (وصف الإجراء), workflow diagram (مخطط سير عمل الإجراء), and detailed activities (تفاصيل أنشطة الإجراء). Each activity in turn contains its own data table, business rules (قواعد العمل), and screen field definitions (حقول النشاط/جدول الحقول). The system guides them through this hierarchy step by step, with AI enrichment at each level.

**Why this priority**: The business processes section is the heart of any BRS and the most complex to build. If this section cannot be handled well, the entire BRS builder loses its value. The nested structure (Process → Activities → Fields/Rules) requires a purpose-built guided flow.

**Independent Test**: Can be fully tested by creating a single business process with 2-3 activities, each having business rules and screen fields, and verifying the AI enriches each level appropriately.

**Acceptance Scenarios**:

1. **Given** the user is in the Business Processes section, **When** they start a new process, **Then** they are guided through a sub-wizard that collects: process title, process description, and initial activity outline — each enriched by AI individually.
2. **Given** a user has entered a process title and description, **When** the AI enriches the description, **Then** it produces a structured, professional description that aligns with BRS standards and the project context.
3. **Given** a user has defined activities for a process, **When** they submit the activity list, **Then** the AI generates a workflow diagram that visualizes the flow between those activities.
4. **Given** a user is defining a specific activity, **When** they provide activity details, **Then** the system presents sub-sections for: activity data (role, inputs, outputs), business rules, and screen field definitions.
5. **Given** a user enters screen field definitions for an activity, **When** the AI enriches the field table (جدول الحقول), **Then** it produces a structured table with field code, field title, data type, mandatory flag, validation rules, and linked system messages — effectively defining the screen that this activity represents.
6. **Given** a user enters business rules for an activity, **When** the AI enriches them, **Then** each rule is coded (BR-XXX), clearly worded, testable, and cross-referenced with the activity's screen fields where applicable.

---

### User Story 4 - System Prompt Management and Visibility (Priority: P2)

A business analyst or administrator wants to view and enhance the system prompts that are attached to each field in the database. They can see which prompt is associated with each field, understand what instructions the AI receives, and optionally suggest improvements. Strong, well-crafted prompts are the backbone of output quality.

**Why this priority**: The quality of AI output is entirely dependent on prompt quality. Making prompts visible and manageable ensures continuous improvement of the system's output. This is secondary to core building functionality but essential for long-term quality.

**Independent Test**: Can be fully tested by navigating to a prompt management view, viewing any field's system prompt, and confirming it shows the full prompt text with metadata.

**Acceptance Scenarios**:

1. **Given** an administrator accesses the prompt management interface, **When** they select a template and section, **Then** they see all fields with their associated system prompts displayed.
2. **Given** a user is filling in a field in the wizard, **When** they click a "View AI Instructions" option, **Then** they can see a read-only preview of the system prompt that will be used to enrich their input.
3. **Given** an administrator edits a system prompt, **When** they save the changes, **Then** all future AI enrichment requests for that field use the updated prompt.

---

### User Story 5 - Progressive Document Assembly and Review (Priority: P2)

A business analyst has completed all sections of their BRS through the field-by-field wizard. They navigate to a review screen where all sections are assembled into a cohesive document preview. They can see a summary of completion status, revisit any section to make changes, and generate the final document output.

**Why this priority**: Review and final assembly is the culmination of the wizard flow. While important, it builds on the existing review infrastructure and is secondary to the core building experience.

**Independent Test**: Can be fully tested by completing at least 2 sections with AI enrichment, navigating to review, and verifying all content appears assembled correctly.

**Acceptance Scenarios**:

1. **Given** a user has completed multiple sections, **When** they navigate to the review screen, **Then** they see all sections assembled in order with both original and AI-enriched content, plus completion percentages.
2. **Given** a user is reviewing the document, **When** they click on any section, **Then** they are taken back to that section's wizard step where they can edit and re-enrich fields.
3. **Given** all sections are complete and reviewed, **When** the user requests final document generation, **Then** the system produces the BRS document in the requested format with all enriched content properly formatted.

---

### Edge Cases

- What happens when the AI enrichment service is unavailable? The user should be able to continue filling in fields manually and queue enrichment for when the service recovers.
- What happens when a user adds a new activity to a process after the workflow diagram has already been generated? The diagram should be flagged as potentially stale with an option to regenerate.
- What happens when the user provides minimal or empty input for a field? The system should validate that minimum input is provided before attempting AI enrichment, with clear guidance on what input is expected.
- What happens when AI enrichment produces content that contradicts previously enriched fields? The system should detect and surface contradictions (using the existing contradiction detection mechanism) so the user can resolve them.
- What happens when a business process has more than 15 activities? The system should handle large activity lists with pagination or grouping without degrading the user experience.
- What happens when the user wants to reorder activities within a process? The system should support drag-and-drop or move controls, and prompt the user to regenerate the workflow diagram after reordering.

## Requirements *(mandatory)*

### Functional Requirements

**BRS Creation Flow:**
- **FR-001**: System MUST allow users to create a new BRS by providing only a project name and selecting a template, without any brief generation or auto-population step.
- **FR-002**: System MUST open the wizard immediately after BRS creation with all selected sections in "not started" state and empty fields.
- **FR-003**: System MUST remove the brief-to-document generation flow from the BRS creation process entirely.

**Field-by-Field AI Enrichment:**
- **FR-004**: System MUST send user input for each field to the AI workflow along with the field's dedicated system prompt stored in the database.
- **FR-005**: System MUST include context from previously completed and enriched fields when processing any new field, maintaining document-wide consistency.
- **FR-006**: System MUST display both the user's original input and the AI-enriched output for each field, allowing the user to accept, edit, or regenerate.
- **FR-007**: System MUST allow users to continue filling other fields while AI enrichment is in progress for a submitted field.
- **FR-008**: System MUST provide real-time progress indication for fields currently being enriched by AI.

**Business Processes Section:**
- **FR-009**: System MUST support creating multiple business processes within a single BRS, each with: title, description, workflow diagram, and activity details.
- **FR-010**: System MUST provide a guided sub-flow within the Business Processes section that walks users through: (1) process-level details, then (2) activity-level details for each activity within the process.
- **FR-011**: System MUST support defining activities within a business process, where each activity contains: activity code, title, role, inputs, outputs, description, integration points, and notes.
- **FR-012**: System MUST support defining business rules for each activity, with each rule having a code (BR-XXX format), rule text, and linkage to relevant screen fields.
- **FR-013**: System MUST support defining screen fields (جدول الحقول) for each activity, with each field having: field code (FLD-XXX), title, data type, mandatory flag, validation rules, and linked system messages.
- **FR-014**: System MUST support defining system messages for each activity, with each message having: message code (MSG-XXX), message text, message type (Error/Warning/Success/Info), and delivery channel.
- **FR-015**: System MUST generate workflow diagrams (visual flowcharts) for each business process based on its defined activities and their sequence.
- **FR-016**: System MUST AI-enrich each level of the business process hierarchy independently: process description, activity details, business rules, screen fields, and system messages each have their own dedicated prompt and enrichment pass.

**System Prompt Infrastructure:**
- **FR-017**: System MUST store a dedicated system prompt for every enrichable field in the database, including separate prompts for each sub-element of the Business Processes section (activity enrichment, business rules generation, screen field table generation, etc.).
- **FR-018**: System MUST provide visibility into which system prompt is associated with each field, accessible to administrators.
- **FR-019**: System MUST allow administrators to view and update system prompts, with changes taking effect for all subsequent enrichment requests.

**Wizard UI Quality:**
- **FR-022**: System MUST present the wizard with a clean, professional, light-only visual theme suitable for enterprise business users. Dark mode is removed.
- **FR-023**: System MUST use modern, polished form components (inputs, buttons, cards, tables, progress indicators) with consistent spacing, typography, and visual hierarchy throughout the wizard.
- **FR-024**: System MUST ensure the wizard sidebar, section navigation, field forms, and preview panels all follow a cohesive, professional visual design language.

**Document Output Quality:**
- **FR-025**: Generated Word documents MUST match the formatting standard of reference BRS documents, including: professional cover page with project name/date/version, properly numbered sections and sub-sections, styled table headers with colored backgrounds, consistent RTL formatting, and professional headers/footers with page numbers.
- **FR-026**: Generated tables MUST have proper column widths, aligned headers, alternating row styling or clear borders, and RTL text alignment matching the reference BRS format.
- **FR-027**: Business process sections in the generated document MUST render activity cards, business rules tables, and screen field tables (جدول الحقول) with the same structured format as the reference BRS documents — including numbered rows, coded identifiers (ACT-XXX, BR-XXX, FLD-XXX, MSG-XXX), and properly nested sub-headings.
- **FR-028**: Generated documents MUST include a table of contents that correctly links to all sections and sub-sections.
- **FR-029**: System MUST use a pre-designed Word template file (based on reference BRS documents) with defined placeholder regions. Document generation populates these placeholders with enriched content rather than building formatting from scratch in code.
- **FR-030**: The Word template MUST be replaceable by administrators without code changes — uploading a new template file with the same placeholder conventions updates the output format for all future documents.

**Document Assembly:**
- **FR-020**: System MUST assemble all enriched sections into a cohesive document preview during the review phase.
- **FR-021**: System MUST allow users to navigate back to any section from the review screen to make edits and re-enrich.

### Key Entities

- **BRS Session**: Represents a single BRS document being built. Contains the project name, selected template, selected sections, and overall completion status.
- **Template**: Defines the structure of a BRS document type, including its sections and their ordering.
- **Section**: A top-level grouping within a template (e.g., "Executive Summary", "Business Processes"). Contains fields.
- **Field**: An individual data point within a section. Has a type (text, structured list, etc.), a dedicated system prompt for AI enrichment, and processing instructions.
- **System Prompt**: The AI instructions attached to each field, defining how user input should be refined and enriched. Stored in the database per field.
- **Business Process**: A process definition within the Business Processes section. Contains title, description, workflow diagram, and a list of activities.
- **Activity**: A step within a business process. Represents an action (potentially with a screen/form). Contains: code, title, role, inputs, outputs, description.
- **Business Rule**: A testable rule associated with an activity. Coded as BR-XXX. Defines constraints and validations.
- **Screen Field (Activity Field)**: A form field definition associated with an activity. Coded as FLD-XXX. Defines the data captured in that activity's screen — including field name, type, mandatory flag, and validation.
- **System Message**: A message associated with an activity. Coded as MSG-XXX. Defines user-facing messages triggered by business rules or field validations.
- **Enriched Content**: The AI-generated enhanced version of a field's content. Stored alongside the original user input for comparison and editing.

## Clarifications

### Session 2026-04-08

- Q: Should we redesign both light/dark themes or force light-only with Bootstrap 5? → A: Force light-only professional theme using Bootstrap 5 components; drop dark mode entirely.
- Q: What DOCX formatting quality standard should generated documents meet? → A: Match reference BRS document formatting exactly — cover page, numbered sections, styled tables, headers/footers, professional typography — using the existing reference documents as the benchmark.
- Q: Should we use the reference .docx as a physical template or recreate formatting in code? → A: Use a reference .docx file as a physical template with placeholder regions that get populated with generated content.

## Assumptions

- The existing AI workflow infrastructure for per-field processing will continue to be used. The bulk brief-to-document generation flow will no longer be needed.
- The existing data model for business processes, activities, business rules, screen fields, and system messages already supports the required nested structure and will be reused.
- System prompts are already stored per field in the database and will be leveraged as-is, with quality improvements applied to prompt content.
- The existing real-time update infrastructure for field processing notifications will continue to be used.
- The model complexity selection system (light/heavy) for choosing AI processing intensity per field will be retained.
- Users are business analysts with domain knowledge — they provide meaningful input for each field rather than expecting the AI to generate content from nothing.
- A pre-designed Word template will be created based on the reference BRS documents (e.g., وثيقة تحليل نظام المخالفات). This template defines all visual formatting (styles, headers, footers, cover page, table styles) with placeholder regions for content injection.
- The application will use a light-only theme built with Bootstrap 5 components. The existing dark mode CSS and auto-dark-mode media queries will be removed.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Users can start building a new BRS within 10 seconds of entering a project name (no generation wait time).
- **SC-002**: Each individual field enrichment completes and displays results within 30 seconds of submission.
- **SC-003**: 90% of AI-enriched field outputs require only minor edits (less than 20% content change) before user acceptance, indicating high prompt quality.
- **SC-004**: Users can complete a full BRS with 3 business processes (each having 5+ activities with rules and screen fields) within a single working session.
- **SC-005**: The Business Processes section's nested workflow (process → activities → rules → fields) can be navigated without confusion, with users able to locate any specific activity or rule within 3 clicks from the process list.
- **SC-006**: All AI-enriched content maintains consistency across sections — contradictions detected by the system are surfaced to the user before final document generation.
- **SC-007**: Generated workflow diagrams accurately reflect the defined activities and their sequence for 95% of processes without manual correction.
- **SC-008**: The wizard UI is visually perceived as professional and modern by business users, with consistent component styling, proper spacing, and clear visual hierarchy — no raw/unstyled HTML elements visible.
- **SC-009**: Generated Word documents are visually indistinguishable in formatting quality from the reference BRS documents — a side-by-side comparison shows matching cover page layout, section numbering, table styling, and typography.
