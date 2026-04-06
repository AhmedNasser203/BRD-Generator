# SignalR Contracts: Wizard Document Builder

**Hub endpoint**: `/chathub`

## New Server Methods (Client → Server)

### SubmitSection

Submit all field values for a section at once. Triggers background AI processing.

```
Method: SubmitSection(string sessionId, int sectionId, Dictionary<int, object> fieldValues)
```

**Parameters:**
- `sessionId` — active session GUID
- `sectionId` — the section being submitted
- `fieldValues` — dictionary mapping fieldId → user input value

**Behavior:**
1. Validate all field values against their ValidationRules
2. Save all field values to GeneratedFields (FieldValue column)
3. Set all fields AiProcessingStatus = 0 (pending)
4. Update WizardState: section status → "complete", advance currentSectionIndex
5. Fire background AI processing for all fields with DataProcessingTypeId = 2
6. Send `WizardStateUpdated` to caller immediately (before AI completes)
7. As each field completes AI processing, send `FieldProcessingComplete`

**Error response:** `DocumentFieldValidationError` with details of which fields failed validation.

---

### GetSectionFields

Get all fields for a section with their current values and AI processing status.

```
Method: GetSectionFields(string sessionId, int sectionId)
```

**Response event:** `SectionFieldsReceived`

**Payload:**
```json
{
  "sectionId": 1,
  "sectionName": "Executive Summary",
  "status": "complete",
  "fields": [
    {
      "fieldId": 10,
      "fieldCode": "project_overview",
      "displayName": "Project Overview",
      "fieldType": 2,
      "isRequired": true,
      "sortOrder": 1,
      "placeholderText": "Describe the project...",
      "helpText": "Provide a 2-3 paragraph overview of the project goals and scope",
      "defaultValue": null,
      "validationRules": "{\"minLength\": 50}",
      "fieldOptions": null,
      "includeDynamicFields": false,
      "minLength": 50,
      "maxLength": null,
      "currentValue": "User entered text here",
      "aiEnhancedValue": "AI-improved text here",
      "aiProcessingStatus": 2
    }
  ]
}
```

---

### UpdateField

Edit a single field value in a completed section. Re-triggers AI processing for that field.

```
Method: UpdateField(string sessionId, int fieldId, object newValue)
```

**Behavior:**
1. Validate the new value against field's ValidationRules
2. Update FieldValue in GeneratedFields
3. Set AiProcessingStatus = 0 (pending)
4. Clear AiEnhancedValue
5. Fire background AI processing for this single field
6. Send `WizardStateUpdated` (section AI counts updated)
7. When AI completes, send `FieldProcessingComplete`

---

### GetPreviewDocument

Get the current assembled preview document (all sections, using AI-enhanced values where available).

```
Method: GetPreviewDocument(string sessionId)
```

**Response event:** `PreviewDocumentReady`

**Payload:**
```json
{
  "sessionId": "abc-123",
  "projectName": "HR System Upgrade",
  "content": "# HR System Upgrade\n\n**Created**: 2026-03-21\n\n## Executive Summary\n\n...",
  "totalFields": 25,
  "processedFields": 20,
  "pendingFieldIds": [15, 16, 17, 18, 19]
}
```

---

### GetWizardState

Get the full wizard state (section statuses, current position).

```
Method: GetWizardState(string sessionId)
```

**Response event:** `WizardStateUpdated`

---

### GetReviewSummary

Get the review checklist data for the Review & Finalize screen.

```
Method: GetReviewSummary(string sessionId)
```

**Response event:** `ReviewSummaryReady`

**Payload:**
```json
{
  "sessionId": "abc-123",
  "projectName": "HR System Upgrade",
  "totalSections": 5,
  "completeSections": 5,
  "totalFields": 25,
  "aiProcessedFields": 23,
  "aiPendingFields": 2,
  "aiFailedFields": 0,
  "wordCount": 3450,
  "isReadyToFinalize": false,
  "sections": [
    {
      "sectionId": 1,
      "displayName": "Executive Summary",
      "status": "complete",
      "fieldCount": 4,
      "aiProcessedCount": 4
    }
  ]
}
```

---

## New Client Events (Server → Client)

### FieldProcessingComplete

Fired when a single field's AI processing finishes successfully.

```
Event: FieldProcessingComplete
```

**Payload:**
```json
{
  "sessionId": "abc-123",
  "fieldId": 10,
  "sectionId": 1,
  "enhancedValue": "The AI-improved text content...",
  "processingTimeMs": 3200
}
```

---

### FieldProcessingFailed

Fired when AI processing fails for a field after retry.

```
Event: FieldProcessingFailed
```

**Payload:**
```json
{
  "sessionId": "abc-123",
  "fieldId": 10,
  "sectionId": 1,
  "errorMessage": "N8n workflow timeout after 10 minutes"
}
```

---

### SectionAiComplete

Fired when ALL fields in a section have finished AI processing (all status = 2 or 3).

```
Event: SectionAiComplete
```

**Payload:**
```json
{
  "sessionId": "abc-123",
  "sectionId": 1,
  "processedCount": 4,
  "failedCount": 0
}
```

---

### WizardStateUpdated

Fired whenever wizard state changes (section navigation, section completion, AI status updates).

```
Event: WizardStateUpdated
```

**Payload:** Full `WizardStateDto` JSON (see data-model.md)

---

### PreviewDocumentReady

Response to `GetPreviewDocument` — assembled preview content.

```
Event: PreviewDocumentReady
```

**Payload:** `PreviewDocumentDto` JSON (see data-model.md)

---

### ReviewSummaryReady

Response to `GetReviewSummary` — review checklist data.

```
Event: ReviewSummaryReady
```

**Payload:** `ReviewSummaryDto` JSON (see data-model.md)

---

### SectionFieldsReceived

Response to `GetSectionFields` — all fields with current values.

```
Event: SectionFieldsReceived
```

**Payload:** `SectionFieldsDto` JSON (see data-model.md)

---

## Existing Events (unchanged)

The following existing events remain unchanged and continue to work:
- `TemplatesReceived`, `SectionsReceived` — template/section loading
- `SessionStarted` — session creation (extended to include WizardState)
- `SessionsReceived` — session history listing
- `DocumentGenerated` — final document ready (used after Review & Finalize)
- `BookmarksReceived`, `BookmarkCreated`, `BookmarkDeleted` — bookmark management
- `Error`, `DocumentFieldValidationError` — error handling

## Deprecated Events (kept for backward compatibility)

- `SessionProgress` — still emitted for legacy sessions (WizardState = NULL) but not used by the new wizard flow
- `DynamicFieldsProgress`, `DynamicFieldsReceived` — dynamic fields are still supported within section forms but progress tracking shifts to section-level
