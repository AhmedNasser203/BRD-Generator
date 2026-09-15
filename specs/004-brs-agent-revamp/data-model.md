# Data Model: BRS Agent Revamp

**Feature**: 004-brs-agent-revamp  
**Date**: 2026-04-07

## Overview

This data model extends the existing schema (DocumentInstances, GeneratedFields, etc.) with new tables for hierarchical business process storage and enhanced AI prompt configuration. No existing tables are removed or renamed.

## Entity Relationship Diagram

```
DocumentInstances (existing)
├── GeneratedFields (existing, unchanged)
├── DocumentProcesses (NEW)
│   └── ProcessActivities (NEW)
│       ├── ActivityBusinessRules (NEW)
│       ├── ActivityScreenFields (NEW)
│       └── ActivitySystemMessages (NEW)
└── AiProcessingLog (NEW)

SectionFields (existing, EXTENDED with new columns)
```

## New Tables

### DocumentProcesses

Represents a business process within a BRS document. A document can contain multiple processes, each with its own activities and flow diagram.

| Column | Type | Constraints | Description |
| ------ | ---- | ----------- | ----------- |
| Id | INT | PK, IDENTITY | Unique process identifier |
| DocumentInstanceId | INT | FK → DocumentInstances(Id), NOT NULL | Parent document |
| SortOrder | INT | NOT NULL, DEFAULT 0 | Display/export order within document |
| Title | NVARCHAR(500) | NULL | Process title (e.g., "Submit a Violation Report") |
| Description | NVARCHAR(MAX) | NULL | Professional process description paragraph |
| FlowDiagram | NVARCHAR(MAX) | NULL | User-entered or AI-generated Mermaid code |
| AiEnhancedDescription | NVARCHAR(MAX) | NULL | AI-improved version of description |
| AiEnhancedFlowDiagram | NVARCHAR(MAX) | NULL | AI-improved Mermaid diagram |
| Status | NVARCHAR(50) | DEFAULT 'Draft' | Draft, InProgress, Complete |
| CreatedAt | DATETIME2 | DEFAULT GETDATE() | Creation timestamp |
| UpdatedAt | DATETIME2 | DEFAULT GETDATE() | Last modification timestamp |

**Indexes**: IX_DocumentProcesses_DocumentInstanceId (DocumentInstanceId)

**State transitions**: Draft → InProgress (when first activity added) → Complete (when all activities reviewed)

---

### ProcessActivities

Represents a single activity/step within a business process. Contains the core activity data and serves as the parent for rules, fields, and messages.

| Column | Type | Constraints | Description |
| ------ | ---- | ----------- | ----------- |
| Id | INT | PK, IDENTITY | Unique activity identifier |
| ProcessId | INT | FK → DocumentProcesses(Id), NOT NULL, ON DELETE CASCADE | Parent process |
| ActivityCode | NVARCHAR(20) | NULL | Sequential code: ACT-001, ACT-002, etc. |
| Title | NVARCHAR(500) | NULL | Activity title |
| Role | NVARCHAR(500) | NULL | Responsible role/actor |
| Inputs | NVARCHAR(MAX) | NULL | Activity inputs description |
| Outputs | NVARCHAR(MAX) | NULL | Activity outputs description |
| Description | NVARCHAR(MAX) | NULL | Detailed activity description |
| IntegrationPoints | NVARCHAR(MAX) | NULL | External system integrations |
| ReportingRequirements | NVARCHAR(MAX) | NULL | Reporting needs |
| Notes | NVARCHAR(MAX) | NULL | Additional notes |
| SortOrder | INT | DEFAULT 0 | Order within process |
| AiEnhancedData | NVARCHAR(MAX) | NULL | JSON blob of full AI-generated activity data |
| Status | NVARCHAR(50) | DEFAULT 'Draft' | Draft, InProgress, Complete |
| CreatedAt | DATETIME2 | DEFAULT GETDATE() | Creation timestamp |
| UpdatedAt | DATETIME2 | DEFAULT GETDATE() | Last modification timestamp |

**Indexes**: IX_ProcessActivities_ProcessId (ProcessId)

**AiEnhancedData JSON structure**:
```json
{
  "originalTitle": "...",
  "enhancedTitle": "...",
  "enhancedDescription": "...",
  "suggestedBusinessRules": [...],
  "suggestedScreenFields": [...],
  "suggestedSystemMessages": [...]
}
```

---

### ActivityBusinessRules

Business rules governing an activity's behavior. Each rule is a specific, implementable constraint.

| Column | Type | Constraints | Description |
| ------ | ---- | ----------- | ----------- |
| Id | INT | PK, IDENTITY | Unique rule identifier |
| ActivityId | INT | FK → ProcessActivities(Id), NOT NULL, ON DELETE CASCADE | Parent activity |
| RuleCode | NVARCHAR(20) | NULL | Sequential code: BR-001, BR-002, etc. |
| RuleText | NVARCHAR(MAX) | NULL | Rule description in Arabic |
| SortOrder | INT | DEFAULT 0 | Display order within activity |

**Indexes**: IX_ActivityBusinessRules_ActivityId (ActivityId)

---

### ActivityScreenFields

Screen/form field definitions for an activity. Describes the UI elements the user interacts with during this activity.

| Column | Type | Constraints | Description |
| ------ | ---- | ----------- | ----------- |
| Id | INT | PK, IDENTITY | Unique field identifier |
| ActivityId | INT | FK → ProcessActivities(Id), NOT NULL, ON DELETE CASCADE | Parent activity |
| FieldCode | NVARCHAR(20) | NULL | Sequential code: FLD-001, FLD-002, etc. |
| FieldTitle | NVARCHAR(500) | NULL | Field display name |
| FieldType | NVARCHAR(100) | NULL | Text, Number, Dropdown, Date, File, Button, Checkbox |
| IsMandatory | BIT | DEFAULT 1 | Whether field is required |
| Notes | NVARCHAR(MAX) | NULL | Field-specific notes and constraints |
| LinkedMessageCodes | NVARCHAR(500) | NULL | Comma-separated MSG codes (e.g., "MSG-001, MSG-002") |
| SortOrder | INT | DEFAULT 0 | Display order within activity |

**Indexes**: IX_ActivityScreenFields_ActivityId (ActivityId)

---

### ActivitySystemMessages

System messages associated with an activity. Includes validation messages, confirmations, notifications, etc.

| Column | Type | Constraints | Description |
| ------ | ---- | ----------- | ----------- |
| Id | INT | PK, IDENTITY | Unique message identifier |
| ActivityId | INT | FK → ProcessActivities(Id), NOT NULL, ON DELETE CASCADE | Parent activity |
| MessageCode | NVARCHAR(20) | NULL | Sequential code: MSG-001, MSG-002, etc. |
| MessageText | NVARCHAR(MAX) | NULL | Message content in Arabic |
| MessageType | NVARCHAR(50) | NULL | Success, Error, Warning, Info |
| Channel | NVARCHAR(200) | NULL | Screen, Email, SMS, Screen+Email |
| SortOrder | INT | DEFAULT 0 | Display order within activity |

**Indexes**: IX_ActivitySystemMessages_ActivityId (ActivityId)

---

### AiProcessingLog

Audit log for all AI invocations across the system. Extends the existing AiInteractionLogs concept with entity-level granularity.

| Column | Type | Constraints | Description |
| ------ | ---- | ----------- | ----------- |
| Id | INT | PK, IDENTITY | Unique log entry |
| DocumentInstanceId | INT | NOT NULL | Parent document for context |
| EntityType | NVARCHAR(50) | NOT NULL | Field, Process, Activity, ScreenField, BusinessRule, Message |
| EntityId | INT | NULL | ID of the entity that was processed |
| ActionType | NVARCHAR(50) | NULL | Enhance, Generate, Validate, Audit |
| ModelUsed | NVARCHAR(100) | NULL | Model identifier (e.g., gemini-2.5-flash, gemini-2.5-pro) |
| InputTokens | INT | NULL | Token count of request |
| OutputTokens | INT | NULL | Token count of response |
| ProcessingTimeMs | INT | NULL | Wall-clock processing time |
| Success | BIT | NOT NULL, DEFAULT 1 | Whether the call succeeded |
| ErrorMessage | NVARCHAR(MAX) | NULL | Error details if failed |
| CreatedAt | DATETIME2 | DEFAULT GETDATE() | Timestamp |

**Indexes**: IX_AiProcessingLog_DocumentInstanceId (DocumentInstanceId), IX_AiProcessingLog_CreatedAt (CreatedAt)

## Extended Tables

### SectionFields (existing table — new columns added)

| New Column | Type | Default | Description |
| ---------- | ---- | ------- | ----------- |
| EnhancedPrompt | NVARCHAR(MAX) | NULL | Multi-layer system prompt (role + context + rules + example + format) |
| ModelHint | NVARCHAR(20) | 'light' | AI model routing: 'light' for simple fields, 'heavy' for complex ones |
| ValidationRules | NVARCHAR(MAX) | NULL | JSON validation rules for AI output (min items, format, etc.) |
| ExampleOutput | NVARCHAR(MAX) | NULL | Example of expected output for the AI |
| OutputFormat | NVARCHAR(50) | 'text' | Expected format: text, list, table, mermaid, json |

## Validation Rules

### DocumentProcesses
- Title: max 500 characters
- Status: must be one of Draft, InProgress, Complete
- SortOrder: must be >= 0, unique within a document

### ProcessActivities
- ActivityCode: must match pattern ACT-\d{3}
- SortOrder: must be >= 0, unique within a process
- At least title and role should be provided before AI generation

### ActivityBusinessRules
- RuleCode: must match pattern BR-\d{3}
- RuleText: required (not null/empty)
- Minimum 5, maximum 15 rules per activity (soft constraint, enforced by AI prompt)

### ActivityScreenFields
- FieldCode: must match pattern FLD-\d{3}
- FieldType: must be one of (Text, Number, Dropdown, Date, File, Button, Checkbox)
- Minimum 4, maximum 15 fields per activity (soft constraint, enforced by AI prompt)

### ActivitySystemMessages
- MessageCode: must match pattern MSG-\d{3}
- MessageType: must be one of (Success, Error, Warning, Info)
- Channel: must be one of (Screen, Email, SMS, Screen+Email)
- Minimum 6 messages per activity (soft constraint, enforced by AI prompt)

## Cascade Behavior

- Deleting a DocumentInstance cascades to DocumentProcesses
- Deleting a DocumentProcess cascades to ProcessActivities
- Deleting a ProcessActivity cascades to ActivityBusinessRules, ActivityScreenFields, ActivitySystemMessages
- No cascade on the extended SectionFields columns (ALTER ADD only)

## Migration Strategy

All changes are additive:
1. **Migration 1**: Create DocumentProcesses, ProcessActivities tables
2. **Migration 2**: Create ActivityBusinessRules, ActivityScreenFields, ActivitySystemMessages tables
3. **Migration 3**: ALTER SectionFields to add enhanced prompt columns
4. **Migration 4**: Create AiProcessingLog table
5. **Migration 5**: Seed enhanced prompts for existing field definitions
6. **Migration 6**: Create stored procedures for process CRUD operations

Migrations follow the existing pattern in Scripts/ directory using sequential numbering.
