# Feature Specification: BRS Agent Revamp

**Feature Branch**: `004-brs-agent-revamp`  
**Created**: 2026-04-07  
**Status**: Draft  
**Input**: User description: "Revamp the BRS document builder into a true BA Agent with hierarchical process data model, field-by-field AI enhancement, process builder editor, BRS import/export, and quality audit capabilities across 4 phases"

## User Scenarios & Testing *(mandatory)*

### User Story 1 - AI-Enhanced Field Editing in Wizard (Priority: P1)

A business analyst opens the document wizard and fills in each BRS section field (business need, objectives, glossary, etc.). For each field, the analyst can request AI enhancement which returns a professional-grade suggestion based on the field's specialized prompt and the context of all previously completed fields. The analyst reviews the AI suggestion in a side panel and chooses to accept, accept with modifications, or reject it. Accepted values are saved and become part of the context for subsequent fields.

**Why this priority**: This is the foundational interaction model that transforms the tool from a dumb form into a collaborative AI assistant. Without field-by-field AI enhancement, the remaining features have no value. It also upgrades the existing wizard rather than building entirely new UI, making it the lowest-risk starting point.

**Independent Test**: Can be fully tested by creating a new BRS document, entering text into the "Business Need" field, clicking "Enhance with AI", and verifying the AI returns a contextually relevant, professionally written suggestion that the analyst can accept or modify.

**Acceptance Scenarios**:

1. **Given** an analyst is editing the "Business Need" field in the wizard, **When** they enter a rough description and click the AI enhance button, **Then** the system displays a professional suggestion in the side panel within a reasonable time, following BRS writing standards.
2. **Given** an AI suggestion is displayed for a field, **When** the analyst clicks "Accept", **Then** the field value is replaced with the suggestion and the value is persisted.
3. **Given** an AI suggestion is displayed, **When** the analyst clicks "Accept with Edit", **Then** the suggestion is placed in the field as editable text that the analyst can modify before saving.
4. **Given** an AI suggestion is displayed, **When** the analyst clicks "Reject", **Then** the original text is preserved and the suggestion panel is dismissed.
5. **Given** the analyst has completed the "Business Need" field, **When** they move to the "Objectives" field and request AI enhancement, **Then** the AI uses the previously completed business need as context to generate relevant objectives.
6. **Given** the AI service is temporarily unavailable, **When** the analyst requests enhancement, **Then** the system displays a clear error message and preserves the original field value.

---

### User Story 2 - Business Process Builder (Priority: P1)

A business analyst creates and manages business processes within a BRS document using a dedicated process editor. For each process, the analyst provides a title, description, and flow diagram. For each activity within a process, the analyst provides basic information (title, role) and the AI generates the complete activity data including business rules, screen fields table, and system messages. The analyst reviews and edits each generated component in specialized sub-editors.

**Why this priority**: Business processes are the most complex and valuable part of a BRS document. The current system treats them as flat text, which is the core problem identified in the plan. This is equally critical as P1 because it addresses the hardest structural limitation.

**Independent Test**: Can be tested by adding a new process titled "Submit a Violation Report", providing a brief description, generating a flow diagram, then adding an activity with title and role, and verifying the AI generates a complete activity with business rules, screen fields, and system messages.

**Acceptance Scenarios**:

1. **Given** an analyst is editing a BRS document, **When** they navigate to the processes section, **Then** they see a list of existing processes with the ability to add, reorder, edit, or delete processes.
2. **Given** an analyst adds a new process, **When** they enter a title, **Then** the AI suggests a professional process title and the analyst can accept or modify it.
3. **Given** a process exists with a title and description, **When** the analyst requests a flow diagram, **Then** the system generates a valid Mermaid diagram and renders it visually in the editor.
4. **Given** an analyst adds a new activity to a process with a title and role, **When** they request AI generation, **Then** the system produces a complete activity including description, inputs/outputs, business rules (5-15 rules), screen fields (4-15 fields), and system messages (6+ messages).
5. **Given** a generated activity is displayed, **When** the analyst edits a business rule in the rules editor, **Then** the change is saved and rule codes remain sequential.
6. **Given** multiple processes exist, **When** the analyst drags a process to a new position, **Then** the sort order is updated and persisted.

---

### User Story 3 - Hierarchical Process Data Storage (Priority: P1)

The system stores business processes as structured hierarchical data rather than flat text. Each document contains multiple processes, each process contains multiple activities, and each activity contains business rules, screen fields, and system messages as separate structured records. All data is persisted and can be individually queried, edited, and referenced.

**Why this priority**: This is the data foundation required by both the process builder (Story 2) and the export/audit features (Stories 5-6). Without structured storage, none of the higher-level features can function correctly.

**Independent Test**: Can be tested by creating a document, adding a process with two activities (each having business rules, screen fields, and messages), then verifying all data is persisted correctly and can be retrieved with its full hierarchy intact.

**Acceptance Scenarios**:

1. **Given** a new BRS document is created, **When** the analyst adds a process with activities, rules, fields, and messages, **Then** all data is stored in its proper hierarchical structure and can be retrieved as a complete tree.
2. **Given** an activity has business rules, screen fields, and system messages, **When** any individual record is updated, **Then** only that record changes while the rest of the hierarchy remains intact.
3. **Given** a process is deleted, **When** the deletion is confirmed, **Then** all child activities, rules, fields, and messages are also removed.
4. **Given** multiple activities exist in a process, **When** activities are reordered, **Then** the sort order is updated and activity codes are renumbered accordingly.

---

### User Story 4 - Enhanced AI Prompts with Context Injection (Priority: P2)

Each field in the BRS template has a specialized AI prompt stored in the system that follows a 5-layer structure: role, context, rules, example, and format. When the AI processes a field, the system dynamically injects the context of all previously completed fields into the prompt, enabling the AI to produce contextually aware and consistent content across the entire document.

**Why this priority**: While the basic AI enhancement works without sophisticated prompts, the quality difference between generic and specialized prompts is dramatic. This story elevates the AI output from "helpful suggestion" to "professional BRS content" but requires the field infrastructure (P1) to be in place first.

**Independent Test**: Can be tested by configuring a specialized prompt for the "Objectives" field, completing the "Business Need" field with specific content, then requesting AI enhancement for "Objectives" and verifying the generated objectives directly reference and align with the stated business need.

**Acceptance Scenarios**:

1. **Given** a field has an enhanced prompt configured, **When** AI enhancement is requested, **Then** the system uses the enhanced prompt (not a generic one) to generate the suggestion.
2. **Given** three fields have been completed in sequence, **When** the fourth field is enhanced, **Then** the AI prompt includes context from all three previous fields.
3. **Given** a prompt specifies a particular output format (list, table, Mermaid), **When** the AI returns a response, **Then** the response conforms to the specified format.
4. **Given** an administrator updates an enhanced prompt in the system, **When** the next analyst uses that field, **Then** the updated prompt is used without requiring any code changes.

---

### User Story 5 - BRS Document Import (Priority: P3)

A business analyst uploads an existing BRS Word document (.docx) and the system parses it into the structured data model. The system extracts sections, field values, processes, activities, business rules, screen fields tables, and system messages from the document and populates the editor. The analyst can then review, correct, and enhance the imported content using all the AI-powered editing tools.

**Why this priority**: Many organizations have existing BRS documents that need to be updated. Import capability makes the tool immediately useful for document revision workflows, not just new document creation. However, it depends on the structured data model and editor being complete first.

**Independent Test**: Can be tested by uploading a sample BRS .docx file containing at least one complete process with activities, verifying the system extracts the process hierarchy, and confirming the analyst can navigate and edit the imported content in the process editor.

**Acceptance Scenarios**:

1. **Given** an analyst has a BRS .docx file, **When** they upload it to the system, **Then** the system creates a new document instance populated with the extracted content.
2. **Given** a .docx file contains processes with activity tables, **When** it is imported, **Then** each process, activity, business rule, screen field, and system message is extracted into the correct hierarchical structure.
3. **Given** the parser cannot determine a field's content with certainty, **When** the import completes, **Then** ambiguous fields are flagged for analyst review.
4. **Given** a .docx file has an unsupported format or is corrupted, **When** import is attempted, **Then** the system displays a clear error message indicating what went wrong.

---

### User Story 6 - Document Quality Audit (Priority: P3)

Before submitting a BRS document, the analyst runs a quality audit that checks the entire document for completeness, consistency, and professional standards. The audit verifies that every objective has a corresponding process, all codes (BR/MSG/FLD) are sequential and unique, there are no contradictions between sections, every activity has an assigned role, and all Mermaid diagrams are syntactically valid. The result is a categorized report with severity levels.

**Why this priority**: Quality assurance is the final step before document delivery. It catches errors that manual review might miss and ensures professional standards. It requires all content creation features to be complete to be meaningful.

**Independent Test**: Can be tested by creating a complete BRS document with intentional issues (missing process for an objective, duplicate rule codes, invalid Mermaid syntax), running the audit, and verifying the report identifies all planted issues with correct severity levels.

**Acceptance Scenarios**:

1. **Given** a complete BRS document, **When** the analyst triggers a quality audit, **Then** the system produces a categorized report within a reasonable time.
2. **Given** an objective has no corresponding business process, **When** the audit runs, **Then** it flags this as a high-severity issue.
3. **Given** two business rules share the same code, **When** the audit runs, **Then** it flags the duplicate codes as a medium-severity issue.
4. **Given** a Mermaid diagram has syntax errors, **When** the audit runs, **Then** it identifies the specific diagram and the nature of the syntax error.
5. **Given** all checks pass, **When** the audit completes, **Then** the report confirms the document meets professional BRS standards.

---

### User Story 7 - BRS Document Export to Word (Priority: P3)

The analyst exports the completed BRS document as a professionally formatted Word (.docx) file ready for stakeholder review and approval. The exported document follows the standard BRS template format with proper tables for activities, screen fields, business rules, and messages. Mermaid diagrams are rendered as images embedded in the document.

**Why this priority**: Export is the final deliverable — without it, the tool produces no tangible output for stakeholders. However, it is the last step in the workflow and depends on all content creation features being complete.

**Independent Test**: Can be tested by creating a BRS document with at least one complete process (with activities, rules, fields, messages, and a Mermaid diagram), exporting to .docx, and opening the file to verify all content is present with proper formatting.

**Acceptance Scenarios**:

1. **Given** a complete BRS document, **When** the analyst clicks "Export to Word", **Then** a .docx file is generated and downloaded.
2. **Given** the document contains business processes with activities, **When** exported, **Then** each activity is rendered as a properly formatted table matching the standard BRS template.
3. **Given** a process has a Mermaid flow diagram, **When** exported, **Then** the diagram is rendered as an image embedded in the correct location in the document.
4. **Given** the document contains Arabic text, **When** exported, **Then** the text direction, fonts, and formatting are correct for Arabic content.

---

### Edge Cases

- What happens when the AI returns malformed JSON for an activity generation request? The system should display an error and allow retry while preserving any user input.
- What happens when a document has no processes defined and the analyst requests a quality audit? The audit should flag "no processes defined" as a high-severity finding rather than crashing.
- How does the system handle very long documents with 20+ processes and 100+ activities? The interface should remain responsive with pagination or virtual scrolling.
- What happens when an imported .docx has processes but no recognizable activity tables? The system should import what it can parse and flag the rest for manual entry.
- What happens when the analyst reorders activities that have cross-references in business rules (e.g., "as defined in ACT-002")? The system should warn about potential broken references.
- What happens when two analysts edit the same document simultaneously? The system should prevent data loss through optimistic concurrency or real-time collaboration.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: System MUST store business processes as hierarchical structured data with parent-child relationships (Document > Process > Activity > Rules/Fields/Messages)
- **FR-002**: System MUST provide a dedicated process editor with the ability to create, read, update, delete, and reorder processes within a document
- **FR-003**: System MUST provide activity management within each process, including creation, editing, deletion, and reordering of activities
- **FR-004**: System MUST support AI enhancement for individual document fields, sending the field value along with the field's specialized prompt and accumulated context from previously completed fields
- **FR-005**: System MUST display AI suggestions in a side panel with accept, accept-with-edit, and reject options for every enhanceable field
- **FR-006**: System MUST store specialized AI prompts for each field type with a multi-layer structure (role, context, rules, example, format) that can be updated without code changes
- **FR-007**: System MUST dynamically build and inject context from previously completed fields into each AI request
- **FR-008**: System MUST generate complete activity data (description, inputs/outputs, business rules, screen fields, system messages) from minimal input (title + role) using AI
- **FR-009**: System MUST render Mermaid flow diagrams visually within the process editor
- **FR-010**: System MUST generate Mermaid flow diagrams from textual process descriptions using AI
- **FR-011**: System MUST provide inline editors for business rules, screen fields tables, and system messages within each activity
- **FR-012**: System MUST maintain sequential and unique codes for all coded entities (ACT-XXX, BR-XXX, FLD-XXX, MSG-XXX) within their respective scopes
- **FR-013**: System MUST auto-save document content periodically to prevent data loss
- **FR-014**: System MUST import existing BRS .docx files by parsing their content into the structured data model
- **FR-015**: System MUST export completed BRS documents as professionally formatted .docx files with embedded diagram images
- **FR-016**: System MUST perform a quality audit that checks for completeness, consistency, code uniqueness, objective-process alignment, and diagram validity
- **FR-017**: System MUST produce an audit report categorized by severity level (Low/Medium/High)
- **FR-018**: System MUST log all AI processing requests with model used, token counts, processing time, and success/failure status
- **FR-019**: System MUST support both lightweight and heavyweight AI model routing based on field complexity (configurable per field)
- **FR-020**: System MUST preserve the original field value when AI enhancement fails, displaying a user-friendly error message
- **FR-021**: System MUST support Arabic language content throughout the entire document workflow including AI prompts, field content, and exported documents

### Key Entities

- **Document**: A BRS document instance containing all sections and metadata. Has basic info, general introduction fields, and contains multiple processes. Each document is based on a template.
- **Process**: A business process within a document. Has a title, description, flow diagram (Mermaid), status, and sort order. Contains multiple activities.
- **Activity**: A single step or action within a process. Has a code (ACT-XXX), title, responsible role, inputs, outputs, description, integration points, reporting requirements, and notes. Contains business rules, screen fields, and system messages.
- **Business Rule**: A specific rule governing an activity's behavior. Has a code (BR-XXX) and rule text. Belongs to a single activity.
- **Screen Field**: A UI field definition for an activity's screen/form. Has a code (FLD-XXX), title, field type, mandatory flag, notes, and linked message codes. Belongs to a single activity.
- **System Message**: A message shown to users during an activity. Has a code (MSG-XXX), text, type (success/error/warning/info), and delivery channel (screen/email/SMS). Belongs to a single activity.
- **AI Prompt**: A specialized multi-layer prompt configuration for a field type. Has the enhanced prompt text, example output, validation rules, model hint (light/heavy), and output format.
- **AI Processing Log**: A record of each AI invocation. Has entity type, model used, token counts, processing time, and success status. Used for monitoring and cost tracking.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A business analyst can create a complete BRS document (including at least one process with 3+ activities, each having business rules, screen fields, and messages) in under 2 hours
- **SC-002**: AI-generated activity content (business rules, screen fields, system messages) requires less than 30% manual corrections on average to meet professional BRS standards
- **SC-003**: 90% of AI field enhancement requests return a usable suggestion on the first attempt
- **SC-004**: An existing BRS .docx file can be imported and parsed into the structured model with at least 80% of content correctly extracted without manual intervention
- **SC-005**: The quality audit identifies 95% of planted consistency and completeness issues in test documents
- **SC-006**: Exported .docx files match the standard BRS template format and require no reformatting before stakeholder delivery
- **SC-007**: The process editor supports documents with up to 15 processes and 50 total activities without noticeable interface degradation
- **SC-008**: Working with the BA Agent tool is measurably faster than manually editing a BRS document in Word for equivalent content quality

## Assumptions

- The existing n8n infrastructure is available and can be extended with new workflows for activity generation and quality auditing
- AI models (light: Gemini Flash, heavy: Gemini Pro or equivalent) are accessible through n8n with sufficient quota for typical document creation workflows
- The existing database schema (DocumentTemplates, DocumentSections, SectionFields, DocumentInstances, FieldValues) remains in place and new tables extend rather than replace it
- The Mermaid.js library is available for client-side diagram rendering, and a Mermaid-to-image service is available for DOCX export
- BRS documents follow a consistent template structure that can be reliably parsed during import
- The primary user interface language is Arabic, with the system supporting right-to-left (RTL) text throughout
- The application is used by business analysts who have domain knowledge of BRS documentation standards
- Concurrent editing by multiple analysts on the same document is not required for the initial release; single-user editing with auto-save is sufficient

## Scope Boundaries

### In Scope

- New hierarchical data model for processes, activities, rules, fields, and messages
- Field-by-field AI enhancement with specialized prompts and context injection
- Process builder with visual flow diagram editing
- Activity generation with business rules, screen fields, and messages
- BRS .docx import and parsing
- Quality audit with severity-based reporting
- Professional .docx export with embedded diagrams
- AI processing logging and monitoring
- Configurable AI prompts stored outside of code
- Arabic language support throughout

### Out of Scope

- Real-time multi-user collaborative editing (future consideration)
- Version control or revision history within the application (use external version control)
- AI model training or fine-tuning on organization-specific BRS documents
- Integration with project management tools (Jira, Azure DevOps, etc.)
- Mobile-optimized interface
- Workflow approval routing (document approval happens outside the tool)
- Template designer for creating new BRS template structures
- Non-Arabic language support for BRS content (UI chrome may be bilingual)

## Dependencies

- n8n workflow engine for AI orchestration
- AI model provider (Gemini Flash / Gemini Pro) accessible through n8n
- Mermaid.js for client-side diagram rendering
- Mermaid-to-image conversion service for DOCX export
- OpenXml-compatible library for .docx parsing and generation
- Existing application infrastructure (SignalR, SQL Server, ASP.NET Core MVC)
