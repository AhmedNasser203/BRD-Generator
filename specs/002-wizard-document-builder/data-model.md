# Data Model: Wizard Document Builder

**Feature Branch**: `002-wizard-document-builder`
**Date**: 2026-03-21

## Schema Changes

### Modified Tables

#### Sessions (existing)

**New column:**

| Column | Type | Nullable | Default | Description |
|--------|------|----------|---------|-------------|
| WizardState | NVARCHAR(MAX) | YES | NULL | JSON blob tracking wizard navigation state, section statuses, and current position |

**WizardState JSON structure:**

```json
{
  "currentSectionIndex": 0,
  "activeTab": "input",
  "sections": [
    {
      "sectionId": 1,
      "displayName": "Executive Summary",
      "sortOrder": 1,
      "status": "not_started",
      "fieldCount": 4,
      "completedFieldCount": 0,
      "aiProcessedFieldCount": 0
    },
    {
      "sectionId": 2,
      "displayName": "Functional Requirements",
      "sortOrder": 2,
      "status": "in_progress",
      "fieldCount": 6,
      "completedFieldCount": 3,
      "aiProcessedFieldCount": 2
    }
  ]
}
```

**Status values for sections**: `not_started` | `in_progress` | `complete`

**Backward compatibility**: Existing sessions with `WizardState = NULL` are treated as legacy mode (old single-field flow). The new wizard flow is activated only when `WizardState` is populated, which happens when a session is started through the new wizard UI.

---

#### GeneratedFields (existing)

**New columns:**

| Column | Type | Nullable | Default | Description |
|--------|------|----------|---------|-------------|
| AiProcessingStatus | INT | NO | 0 | AI processing state: 0=pending, 1=processing, 2=complete, 3=failed |
| ProcessedAt | DATETIME2 | YES | NULL | Timestamp when AI processing completed (success or failure) |

**AiProcessingStatus values:**

| Value | Name | Description |
|-------|------|-------------|
| 0 | Pending | Field value saved but not yet sent to AI workflow |
| 1 | Processing | Sent to n8n webhook, awaiting response |
| 2 | Complete | AI-enhanced value received and stored in AiEnhancedValue column |
| 3 | Failed | N8n call failed after retry; original value used as fallback |

**Existing columns used:**
- `FieldValue` — user's raw input (always populated on section submit)
- `AiEnhancedValue` — AI-processed result (populated when AiProcessingStatus → 2)
- `SectionId` — used for section-level queries (already exists via join)
- `SessionId` — used for session-level queries

---

### No New Tables

All wizard state is managed through the existing `Sessions` and `GeneratedFields` tables. This minimizes migration complexity and preserves the existing query patterns used by repositories.

---

## Entity Definitions (C# Models)

### WizardStateDto (new)

```
WizardStateDto
├── CurrentSectionIndex: int
├── ActiveTab: string ("input" | "preview")
└── Sections: List<WizardSectionDto>
    ├── SectionId: int
    ├── DisplayName: string
    ├── SortOrder: int
    ├── Status: string ("not_started" | "in_progress" | "complete")
    ├── FieldCount: int
    ├── CompletedFieldCount: int
    └── AiProcessedFieldCount: int
```

### SubmitSectionRequest (new)

```
SubmitSectionRequest
├── SessionId: string
├── SectionId: int
└── FieldValues: Dictionary<int, object>  (key: fieldId, value: field input)
```

### UpdateFieldRequest (new)

```
UpdateFieldRequest
├── SessionId: string
├── FieldId: int
└── NewValue: object
```

### SectionFieldsDto (new)

```
SectionFieldsDto
├── SectionId: int
├── SectionName: string
├── Status: string
└── Fields: List<FieldWithValueDto>
    ├── FieldId: int
    ├── FieldCode: string
    ├── DisplayName: string
    ├── FieldType: int
    ├── IsRequired: bool
    ├── SortOrder: int
    ├── PlaceholderText: string
    ├── HelpText: string
    ├── DefaultValue: string
    ├── ValidationRules: string (JSON)
    ├── FieldOptions: string (JSON)
    ├── IncludeDynamicFields: bool
    ├── MinLength: int?
    ├── MaxLength: int?
    ├── CurrentValue: object (user's entered value, null if not yet filled)
    ├── AiEnhancedValue: string (AI result, null if not processed)
    └── AiProcessingStatus: int (0-3)
```

### ReviewSummaryDto (new)

```
ReviewSummaryDto
├── SessionId: string
├── ProjectName: string
├── TotalSections: int
├── CompleteSections: int
├── TotalFields: int
├── AiProcessedFields: int
├── AiPendingFields: int
├── AiFailedFields: int
├── WordCount: int
├── IsReadyToFinalize: bool
└── Sections: List<ReviewSectionDto>
    ├── SectionId: int
    ├── DisplayName: string
    ├── Status: string
    ├── FieldCount: int
    └── AiProcessedCount: int
```

### PreviewDocumentDto (new)

```
PreviewDocumentDto
├── SessionId: string
├── ProjectName: string
├── Content: string (assembled markdown)
├── TotalFields: int
├── ProcessedFields: int
└── PendingFieldIds: List<int>
```

---

## Relationships

```
Sessions 1──* GeneratedFields (via SessionId)
Sessions 1──1 WizardState (JSON column, embedded)
Templates 1──* Sections (via TemplateId)
Sections 1──* Fields (via SectionId)
GeneratedFields *──1 Fields (via FieldId)
```

---

## Migration Script

```sql
-- Migration: 002-wizard-document-builder
-- Date: 2026-03-21
-- Description: Add wizard state tracking to Sessions and AI processing status to GeneratedFields

-- Step 1: Add WizardState JSON column to Sessions
ALTER TABLE Sessions ADD WizardState NVARCHAR(MAX) NULL;

-- Step 2: Add AI processing status columns to GeneratedFields
ALTER TABLE GeneratedFields ADD AiProcessingStatus INT NOT NULL DEFAULT 0;
ALTER TABLE GeneratedFields ADD ProcessedAt DATETIME2 NULL;

-- Step 3: Index for efficient section-level AI status queries
CREATE NONCLUSTERED INDEX IX_GeneratedFields_SessionId_AiProcessingStatus
ON GeneratedFields (SessionId, AiProcessingStatus)
INCLUDE (FieldId, FieldValue, AiEnhancedValue, SectionId);

-- Step 4: Update existing completed fields to status=complete (backfill)
UPDATE GeneratedFields
SET AiProcessingStatus = 2, ProcessedAt = GETDATE()
WHERE AiEnhancedValue IS NOT NULL AND AiEnhancedValue != '';
```

---

## Validation Rules

- `WizardState` JSON is validated on read/write via C# deserialization to `WizardStateDto`
- `AiProcessingStatus` must be 0, 1, 2, or 3 (enforced in application layer)
- `ProcessedAt` is set only when `AiProcessingStatus` transitions to 2 or 3
- Section status transitions: `not_started` → `in_progress` (on first field save) → `complete` (all fields saved)
- A section is "AI complete" when all its fields have `AiProcessingStatus` = 2 or 3
