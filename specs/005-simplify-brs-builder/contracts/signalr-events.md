# SignalR Events Contract: Simplified BRS Builder

**Branch**: `005-simplify-brs-builder` | **Date**: 2026-04-08

## Hub Route

`/hub/chat`

## Events to KEEP

### Session Lifecycle

| Event | Direction | Payload | Trigger |
|-------|-----------|---------|---------|
| `SessionStarted` | Server→Client | `Session` object | After `StartSession()` — now skips brief, wizard ready immediately |
| `SessionContinued` | Server→Client | `Session` object | After `ContinueSession()` |
| `SessionRenamed` | Server→Client | `{ sessionId, title }` | After rename |
| `SessionDeleted` | Server→Client | `sessionId` | After delete |

### Wizard State

| Event | Direction | Payload | Trigger |
|-------|-----------|---------|---------|
| `WizardStateUpdated` | Server→Client | `WizardStateDto` | Section status change, field completion |
| `SectionFieldsReceived` | Server→Client | `SectionFieldsDto` | Section fields loaded |
| `PreviewDocumentReady` | Server→Client | `PreviewDocumentDto` | Preview refreshed |

### Field AI Processing

| Event | Direction | Payload | Trigger |
|-------|-----------|---------|---------|
| `FieldProcessingComplete` | Server→Client | `{ generatedFieldId, fieldCode, enhancedValue, contradictions, suggestions }` | Field AI enrichment done |
| `FieldProcessingFailed` | Server→Client | `{ generatedFieldId, fieldCode, error }` | Field AI enrichment failed |
| `SectionAiComplete` | Server→Client | `{ sessionId, sectionId, sectionName }` | All fields in section done |

### Review & Quality

| Event | Direction | Payload | Trigger |
|-------|-----------|---------|---------|
| `ReviewSummaryReady` | Server→Client | `ReviewSummaryDto` | Review data assembled |
| `SuggestionsReady` | Server→Client | `{ sessionId, fieldCode, contradictions, suggestions }` | Quality feedback ready |

### Document Generation

| Event | Direction | Payload | Trigger |
|-------|-----------|---------|---------|
| `DocumentGenerated` | Server→Client | `DocumentGenerationResult` | Document generation complete |

## Events to REMOVE

| Event | Reason |
|-------|--------|
| `BriefGenerationProgress` | Brief generation eliminated |
| `BriefGenerationComplete` | Brief generation eliminated |

## Server Methods to KEEP

| Method | Parameters | Description |
|--------|-----------|-------------|
| `StartSession` | `templateId, selectedSectionIds, projectName` | Create session + init wizard (no brief) |
| `ContinueSession` | `sessionId` | Resume existing session |
| `SubmitSection` | `sessionId, sectionId, fieldValuesJson` | Submit fields, trigger AI enrichment |
| `GetSectionFields` | `sessionId, sectionId` | Load field metadata and values |
| `GetWizardState` | `sessionId` | Get wizard progress |
| `GetPreviewDocument` | `sessionId` | Refresh preview |
| `UpdateField` | `sessionId, generatedFieldId, newValue` | Edit single field |
| `GetReviewSummary` | `sessionId` | Build review screen |
| `GenerateDocument` | `sessionId, format` | Final document generation |
| `RegenerateField` | `sessionId, generatedFieldId, baNote?` | Re-enrich a single field |

## Server Methods to REMOVE

| Method | Reason |
|--------|--------|
| `GenerateFromBrief` | Brief generation eliminated |
