# Data Model: Simplified BRS Builder

**Branch**: `005-simplify-brs-builder` | **Date**: 2026-04-08

## Overview

This feature primarily reuses the existing data model with no schema changes required. The core entities are already well-defined in the database. This document maps the spec's key entities to existing tables and identifies any gaps.

## Existing Entities (No Changes)

### Session
**Table**: `Sessions`
- `SessionId` (PK, nvarchar(100)) — unique session identifier
- `TemplateId` (FK → Templates) — selected BRS template
- `ProjectName` (nvarchar(300)) — BRS document name
- `Status` (int) — ProgressStatus enum
- `SelectedSections` (nvarchar(max)) — JSON array of section IDs
- `CollectedData` (nvarchar(max)) — JSON field values
- `WizardState` (nvarchar(max)) — JSON wizard progress state
- Timestamps: `CreatedAt`, `LastUpdated`, `CompletedAt`

**State transitions**: Created → InProgress → Review → Complete

### Template
**Table**: `Templates`
- `Id` (PK, int) — template identifier
- `Code` (nvarchar(50)) — e.g., "BRS"
- `DisplayName` (nvarchar(200))
- `SystemPrompt` (nvarchar(max)) — template-level AI system prompt
- `BriefPrompt` (nvarchar(max)) — **TO BE DEPRECATED** (used by brief generation)
- `IsActive` (bit)

### Section
**Table**: `Sections`
- `Id` (PK, int)
- `TemplateId` (FK → Templates)
- `Code` (nvarchar(50)) — e.g., "BUSINESS_PROCESSES"
- `DisplayName` (nvarchar(200))
- `SectionType` (int) — Primary/Secondary/Optional
- `IsRequired` (bit)
- `SortOrder` (int)

### Field
**Table**: `Fields`
- `Id` (PK, int)
- `SectionId` (FK → Sections)
- `FieldCode` (nvarchar(100)) — e.g., "ACTIVITIES"
- `DisplayName` (nvarchar(200))
- `FieldType` (int) — 1=Text, 2=Textarea, 7=List, 8=StructuredList, etc.
- `Prompt` (nvarchar(max)) — basic AI prompt
- `EnhancedPrompt` (nvarchar(max)) — detailed AI system prompt for enrichment
- `ModelHint` (nvarchar) — "light" or "heavy"
- `ExampleOutput` (nvarchar(max)) — example of expected AI output
- `OutputFormat` (nvarchar(max)) — format specification
- `DataProcessingTypeId` (int) — 1=Simple, 2=AI
- `IsRequired` (bit)

### System Prompt (stored in Field)
**Columns**: `Fields.EnhancedPrompt`, `Fields.ModelHint`, `Fields.ExampleOutput`, `Fields.OutputFormat`
- No separate table — prompts are field-level attributes
- Template-level prompt in `Templates.SystemPrompt`

### Enriched Content
**Table**: `GeneratedFields`
- `Id` (PK, int)
- `SessionId` (nvarchar(100))
- `FieldId` (int)
- `FieldCode` (nvarchar(100))
- `FieldValue` (nvarchar(max)) — original user input
- `AiEnhancedValue` (nvarchar(max)) — AI-enriched output
- `AiProcessingStatus` (int) — 0=pending, 1=processing, 2=complete, 3=failed
- `AiContradictions` (nvarchar(max)) — JSON array of detected conflicts
- `AiSuggestions` (nvarchar(max)) — JSON array of recommendations

### Business Process
**Table**: `DocumentProcesses`
- `Id` (PK, int)
- `SessionId` (FK → Sessions)
- `Title` (nvarchar(500))
- `Description` (nvarchar(max))
- `FlowDiagram` (nvarchar(max)) — Mermaid syntax
- `AiEnhancedDescription` (nvarchar(max))
- `AiEnhancedFlowDiagram` (nvarchar(max))
- `Status` (nvarchar(50)) — Draft/Complete
- `SortOrder` (int)

**State transitions**: Draft → Complete

### Activity
**Table**: `ProcessActivities`
- `Id` (PK, int)
- `ProcessId` (FK → DocumentProcesses)
- `ActivityCode` (nvarchar(20)) — e.g., ACT-001
- `Title` (nvarchar(500))
- `Role` (nvarchar(500))
- `Inputs` (nvarchar(max))
- `Outputs` (nvarchar(max))
- `Description` (nvarchar(max))
- `IntegrationPoints` (nvarchar(max))
- `ReportingRequirements` (nvarchar(max))
- `Notes` (nvarchar(max))
- `AiEnhancedData` (nvarchar(max)) — JSON of AI-enhanced fields
- `SortOrder` (int)

### Business Rule
**Table**: `ActivityBusinessRules`
- `Id` (PK, int)
- `ActivityId` (FK → ProcessActivities)
- `RuleCode` (nvarchar(20)) — e.g., BR-001
- `RuleText` (nvarchar(max))
- `SortOrder` (int)

### Screen Field (Activity Field)
**Table**: `ActivityScreenFields`
- `Id` (PK, int)
- `ActivityId` (FK → ProcessActivities)
- `FieldCode` (nvarchar(20)) — e.g., FLD-001
- `FieldTitle` (nvarchar(500))
- `FieldType` (nvarchar(100)) — Text, Number, Dropdown, Date, etc.
- `IsMandatory` (bit)
- `Notes` (nvarchar(max))
- `LinkedMessageCodes` (nvarchar(500)) — comma-separated MSG codes
- `SortOrder` (int)

### System Message
**Table**: `ActivitySystemMessages`
- `Id` (PK, int)
- `ActivityId` (FK → ProcessActivities)
- `MessageCode` (nvarchar(20)) — e.g., MSG-001
- `MessageText` (nvarchar(max))
- `MessageType` (nvarchar(50)) — Success/Error/Warning/Info
- `Channel` (nvarchar(200)) — Screen/Email/SMS/Screen+Email
- `SortOrder` (int)

## Entity Relationship Diagram

```
Templates (1) ──── (N) Sections (1) ──── (N) Fields
    │                                          │
    │                                     DynamicFields (N)
    │
Sessions (1) ──── (N) GeneratedFields
    │
    └──── (N) DocumentProcesses (1) ──── (N) ProcessActivities
                                                │
                                    ┌───────────┼───────────┐
                                    │           │           │
                          ActivityBusiness  ActivityScreen  ActivitySystem
                          Rules (N)        Fields (N)      Messages (N)
```

## Schema Changes Required

**None.** The existing schema fully supports the simplified BRS builder feature. All tables, columns, relationships, stored procedures, and indexes are already in place.

## Data to Deprecate

- `Templates.BriefPrompt` — no longer needed after removing brief generation (can be left in DB, just unused)
- `BriefGeneratorEndpoint` in `N8nSettings` — remove from appsettings.json

## Prompt Data Enhancement (Content Updates, Not Schema)

The following fields' `EnhancedPrompt` values should be reviewed and strengthened:

| Field Code | Current ModelHint | Action |
|---|---|---|
| BUSINESS_NEED | heavy | Review and enhance prompt quality |
| OBJECTIVES | heavy | Review and enhance prompt quality |
| DOCUMENT_SCOPE | heavy | Review and enhance prompt quality |
| OUT_OF_SCOPE | light | Review and enhance prompt quality |
| ASSUMPTIONS | light | Review and enhance prompt quality |
| TERMS_DEFINITIONS | light | Review and enhance prompt quality |
| USER_ROLES_TABLE | heavy | Review and enhance prompt quality |
| ACTIVITIES (procedures) | heavy | Enhance for nested structure guidance |
| All DynamicFields prompts | varies | Review and enhance for independent field-by-field usage |
