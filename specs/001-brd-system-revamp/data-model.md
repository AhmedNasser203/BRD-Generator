# Data Model: BRD System Production Revamp

**Branch**: `001-brd-system-revamp` | **Date**: 2026-03-20

## Existing Entities (Modified)

### Sessions (existing table — extended)

Current fields remain unchanged. New fields added:

| Field | Type | Description |
|-------|------|-------------|
| `CurrentVersion` | int | Current version number (incremented on each document generation) |
| `QualityScore` | decimal(5,2) | Latest overall quality score (0-100) |
| `OrganizationId` | int, nullable | Link to organization for knowledge base features |
| `LastReviewedAt` | datetime, nullable | Timestamp of last AI consistency review |

### GeneratedDocuments (existing table — extended)

Current fields remain unchanged. New fields added:

| Field | Type | Description |
|-------|------|-------------|
| `Version` | int | Document version number |
| `FileBytes` | varbinary(max), nullable | Binary DOCX/PDF file content |
| `FileFormat` | varchar(10) | Output format: 'markdown', 'docx', 'pdf' |
| `FileSize` | bigint, nullable | File size in bytes |
| `IsActive` | bit | Whether this is the current active version |
| `DownloadCount` | int | Number of times this version was downloaded |
| `GeneratedAt` | datetime | When this version was generated |
| `QualityScoreId` | int, nullable | FK to QualityScores for this version |

### GeneratedFields (existing table — extended)

Current fields remain unchanged. New fields added:

| Field | Type | Description |
|-------|------|-------------|
| `Version` | int | Version of the session when this field was last modified |
| `PreviousAiEnhancedValue` | nvarchar(max), nullable | Previous AI-enhanced value (for diff comparison) |
| `IsModifiedSinceLastGeneration` | bit | Whether the field was edited since the last document generation |

### N8nDocumentFieldRequest (existing DTO — extended)

Current fields remain. New fields added to the request payload:

| Field | Type | Description |
|-------|------|-------------|
| `PreviousFields` | List&lt;ContextField&gt; | Previously completed fields grouped by section |
| `DocumentType` | string | Template name (e.g., "Business Requirements Specification") |
| `ProjectName` | string | Project name from session metadata |

**ContextField structure:**

| Field | Type | Description |
|-------|------|-------------|
| `SectionName` | string | Name of the section this field belongs to |
| `FieldDisplayName` | string | Display name of the field |
| `FieldValue` | string | Original user input (truncated for non-current sections) |
| `AiEnhancedValue` | string | AI-enhanced value (truncated for non-current sections) |
| `IsSameSection` | bool | Whether this field is in the same section as the current field |

## New Entities

### DocumentVersions

Stores immutable snapshots of document state at each generation point.

| Field | Type | Constraints | Description |
|-------|------|-------------|-------------|
| `Id` | int | PK, identity | Unique version identifier |
| `SessionId` | int | FK → Sessions, not null | Parent session |
| `VersionNumber` | int | not null | Sequential version number (1, 2, 3...) |
| `GeneratedDocumentId` | int | FK → GeneratedDocuments, not null | Link to the generated document for this version |
| `FieldSnapshot` | nvarchar(max) | not null | JSON snapshot of all field values at generation time |
| `ChangeSummary` | nvarchar(max), nullable | AI-generated summary of changes from previous version |
| `CreatedAt` | datetime | not null, default GETDATE() | When this version was created |
| `CreatedByUserId` | int | FK → Users, not null | User who triggered the generation |

**Unique constraint**: `(SessionId, VersionNumber)`

**Relationships**:
- Many-to-one with Sessions (a session has multiple versions)
- One-to-one with GeneratedDocuments (each version has one generated document)

---

### QualityScores

Stores BRD quality analysis results per version.

| Field | Type | Constraints | Description |
|-------|------|-------------|-------------|
| `Id` | int | PK, identity | Unique score identifier |
| `SessionId` | int | FK → Sessions, not null | Parent session |
| `VersionNumber` | int | not null | Version this score applies to |
| `OverallScore` | decimal(5,2) | not null | Overall quality score (0-100) |
| `CompletenessScore` | decimal(5,2) | not null | Section completeness score (0-100) |
| `ConsistencyScore` | decimal(5,2) | not null | Cross-section consistency score (0-100) |
| `ClarityScore` | decimal(5,2) | not null | Requirement clarity/testability score (0-100) |
| `BestPracticeScore` | decimal(5,2) | not null | Adherence to BRD standards score (0-100) |
| `Contradictions` | nvarchar(max), nullable | JSON array of detected contradictions |
| `Gaps` | nvarchar(max), nullable | JSON array of identified gaps |
| `Recommendations` | nvarchar(max), nullable | JSON array of improvement suggestions |
| `ReviewedAt` | datetime | not null, default GETDATE() | When the review was performed |

**Unique constraint**: `(SessionId, VersionNumber)`

**Relationships**:
- Many-to-one with Sessions
- Referenced by GeneratedDocuments via `QualityScoreId`

---

### Organizations

Supports organizational knowledge base and team-level template customization.

| Field | Type | Constraints | Description |
|-------|------|-------------|-------------|
| `Id` | int | PK, identity | Unique organization identifier |
| `Name` | nvarchar(200) | not null, unique | Organization name |
| `Description` | nvarchar(1000), nullable | | Organization description |
| `IsActive` | bit | not null, default 1 | Whether the organization is active |
| `CreatedAt` | datetime | not null, default GETDATE() | When the organization was created |

**Relationships**:
- One-to-many with Users (users belong to an organization)
- One-to-many with Sessions (sessions belong to an organization)
- One-to-many with KnowledgeEntries

---

### KnowledgeEntries

Stores organizational knowledge extracted from completed BRDs.

| Field | Type | Constraints | Description |
|-------|------|-------------|-------------|
| `Id` | int | PK, identity | Unique entry identifier |
| `OrganizationId` | int | FK → Organizations, not null | Parent organization |
| `Category` | varchar(50) | not null | Category: 'terminology', 'requirement_pattern', 'stakeholder', 'section_template' |
| `Key` | nvarchar(200) | not null | Lookup key (e.g., term name, pattern name) |
| `Value` | nvarchar(max) | not null | The knowledge content (definition, pattern text, etc.) |
| `SourceSessionId` | int | FK → Sessions, nullable | Session this was extracted from |
| `UsageCount` | int | not null, default 0 | How many times this entry was suggested and accepted |
| `IsActive` | bit | not null, default 1 | Whether the entry is active |
| `CreatedAt` | datetime | not null, default GETDATE() | When extracted |
| `LastUsedAt` | datetime, nullable | | When last suggested/used |

**Index**: `(OrganizationId, Category, IsActive)` for efficient lookup

**Relationships**:
- Many-to-one with Organizations
- Many-to-one with Sessions (source tracking)

---

### AiProcessingQueue

Queue for failed or deferred AI enhancement requests.

| Field | Type | Constraints | Description |
|-------|------|-------------|-------------|
| `Id` | int | PK, identity | Unique queue entry identifier |
| `SessionId` | int | FK → Sessions, not null | Parent session |
| `FieldCode` | nvarchar(100) | not null | Field identifier |
| `OriginalValue` | nvarchar(max) | not null | User's original input (preserved) |
| `ProcessingTypeId` | int | not null | Type of AI processing needed (2=enhance, 3=contradiction, 4=suggestion) |
| `Status` | varchar(20) | not null, default 'pending' | Status: 'pending', 'processing', 'completed', 'failed' |
| `RetryCount` | int | not null, default 0 | Number of retry attempts |
| `MaxRetries` | int | not null, default 3 | Maximum retry attempts |
| `ErrorMessage` | nvarchar(max), nullable | | Last error message |
| `CreatedAt` | datetime | not null, default GETDATE() | When queued |
| `LastAttemptAt` | datetime, nullable | | When last processing attempt occurred |
| `CompletedAt` | datetime, nullable | | When successfully processed |

**Index**: `(Status, CreatedAt)` for queue processing

**Relationships**:
- Many-to-one with Sessions

---

### DocumentTemplateProfiles

Custom template configurations per organization.

| Field | Type | Constraints | Description |
|-------|------|-------------|-------------|
| `Id` | int | PK, identity | Unique profile identifier |
| `OrganizationId` | int | FK → Organizations, not null | Owning organization |
| `BaseTemplateId` | int | FK → Templates, not null | Base template being customized |
| `Name` | nvarchar(200) | not null | Profile name (e.g., "ACME Corp BRS Template") |
| `CustomSections` | nvarchar(max), nullable | JSON defining added/removed/reordered sections |
| `BrandingConfig` | nvarchar(max), nullable | JSON with logo path, colors, fonts, header text |
| `DefaultPromptOverrides` | nvarchar(max), nullable | JSON mapping field codes to custom AI prompts |
| `DocxTemplateBytes` | varbinary(max), nullable | Custom .docx template file for document generation |
| `IsDefault` | bit | not null, default 0 | Whether this is the default profile for the organization |
| `CreatedAt` | datetime | not null, default GETDATE() | When created |
| `UpdatedAt` | datetime, nullable | | When last modified |
| `CreatedByUserId` | int | FK → Users, not null | User who created this profile |

**Unique constraint**: `(OrganizationId, Name)`

**Relationships**:
- Many-to-one with Organizations
- Many-to-one with Templates (base template)

---

### AiInteractionLogs

Audit trail for all AI interactions (prompts, responses, timing).

| Field | Type | Constraints | Description |
|-------|------|-------------|-------------|
| `Id` | bigint | PK, identity | Unique log identifier |
| `SessionId` | int | FK → Sessions, not null | Parent session |
| `FieldCode` | nvarchar(100), nullable | | Field being processed (null for document-level operations) |
| `OperationType` | varchar(30) | not null | Type: 'field_enhance', 'contradiction_check', 'suggestion', 'document_review' |
| `ModelUsed` | varchar(100) | not null | AI model identifier (e.g., 'google/gemini-2.5-pro') |
| `PromptSent` | nvarchar(max) | not null | Full prompt sent to AI |
| `ResponseReceived` | nvarchar(max), nullable | | AI response (null if failed) |
| `InputTokens` | int, nullable | | Token count for prompt |
| `OutputTokens` | int, nullable | | Token count for response |
| `ProcessingTimeMs` | int | not null | Time taken in milliseconds |
| `Success` | bit | not null | Whether the call succeeded |
| `ErrorMessage` | nvarchar(max), nullable | | Error details if failed |
| `CreatedAt` | datetime | not null, default GETDATE() | When the interaction occurred |

**Index**: `(SessionId, CreatedAt)` for session audit trail
**Index**: `(OperationType, CreatedAt)` for analytics

---

## Entity Relationship Summary

```
Organizations 1──────N Users
Organizations 1──────N Sessions (via OrganizationId)
Organizations 1──────N KnowledgeEntries
Organizations 1──────N DocumentTemplateProfiles

Sessions 1──────N GeneratedDocuments
Sessions 1──────N GeneratedFields
Sessions 1──────N DocumentVersions
Sessions 1──────N QualityScores
Sessions 1──────N AiProcessingQueue
Sessions 1──────N AiInteractionLogs

DocumentVersions N──────1 GeneratedDocuments
GeneratedDocuments N──────1 QualityScores (optional)

Templates 1──────N DocumentTemplateProfiles (base template)
```

## State Transitions

### Session Status (existing — extended)

```
New → InProgress → FieldsCompleted → UnderReview → ReadyToGenerate → Generated
                         ↑                              │
                         └──────── Editing ◄─────────────┘
```

- **UnderReview** (new): AI document review in progress (contradiction/gap analysis)
- **ReadyToGenerate** (new): Review complete, analyst has addressed any flagged issues
- **Editing** (new): Analyst is modifying fields on a previously generated BRD (creates new version on next generation)

### AiProcessingQueue Status

```
pending → processing → completed
                    → failed (retry if RetryCount < MaxRetries → pending)
                           → failed (permanent — RetryCount >= MaxRetries)
```
