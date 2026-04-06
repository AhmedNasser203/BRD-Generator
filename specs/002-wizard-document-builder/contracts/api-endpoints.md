# API Endpoint Contracts: Wizard Document Builder

**Base path**: `/api/chat`

## New Endpoints

### Submit Section

```
POST /api/chat/document-sessions/{sessionId}/sections/{sectionId}/submit
```

**Request body:**
```json
{
  "fieldValues": {
    "10": "User input for field 10",
    "11": "User input for field 11",
    "12": ["item1", "item2", "item3"]
  }
}
```

**Response (200):**
```json
{
  "success": true,
  "wizardState": { ... },
  "nextSectionId": 2
}
```

**Error (400):**
```json
{
  "success": false,
  "validationErrors": {
    "10": "Minimum 50 characters required",
    "12": "At least one item is required"
  }
}
```

---

### Get Section Fields

```
GET /api/chat/document-sessions/{sessionId}/sections/{sectionId}/fields
```

**Response (200):**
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
      "helpText": "Provide a 2-3 paragraph overview",
      "defaultValue": null,
      "validationRules": "{\"minLength\": 50}",
      "fieldOptions": null,
      "includeDynamicFields": false,
      "minLength": 50,
      "maxLength": null,
      "currentValue": "User entered text",
      "aiEnhancedValue": "AI-improved text",
      "aiProcessingStatus": 2
    }
  ]
}
```

---

### Update Single Field

```
PUT /api/chat/document-sessions/{sessionId}/fields/{fieldId}
```

**Request body:**
```json
{
  "newValue": "Updated text content for this field"
}
```

**Response (200):**
```json
{
  "success": true,
  "fieldId": 10,
  "aiProcessingStatus": 0
}
```

---

### Get Preview Document

```
GET /api/chat/document-sessions/{sessionId}/preview
```

**Response (200):**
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

### Get Wizard State

```
GET /api/chat/document-sessions/{sessionId}/wizard-state
```

**Response (200):**
```json
{
  "currentSectionIndex": 2,
  "activeTab": "input",
  "sections": [
    {
      "sectionId": 1,
      "displayName": "Executive Summary",
      "sortOrder": 1,
      "status": "complete",
      "fieldCount": 4,
      "completedFieldCount": 4,
      "aiProcessedFieldCount": 4
    },
    {
      "sectionId": 2,
      "displayName": "Functional Requirements",
      "sortOrder": 2,
      "status": "complete",
      "fieldCount": 6,
      "completedFieldCount": 6,
      "aiProcessedFieldCount": 5
    },
    {
      "sectionId": 3,
      "displayName": "Non-Functional Requirements",
      "sortOrder": 3,
      "status": "in_progress",
      "fieldCount": 3,
      "completedFieldCount": 0,
      "aiProcessedFieldCount": 0
    }
  ]
}
```

---

### Get Review Summary

```
GET /api/chat/document-sessions/{sessionId}/review-summary
```

**Response (200):**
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

## Existing Endpoints (unchanged)

These endpoints remain as-is:

| Method | Route | Purpose |
|--------|-------|---------|
| GET | `/api/chat/document-types` | List templates |
| GET | `/api/chat/document-types/{templateId}/sections` | List sections for template |
| POST | `/api/chat/document-sessions` | Create session (extended: initializes WizardState) |
| GET | `/api/chat/document-sessions` | List user sessions |
| PUT | `/api/chat/document-sessions/{sessionId}` | Update session title |
| DELETE | `/api/chat/document-sessions/{sessionId}` | Delete session |
| POST | `/api/chat/document-sessions/{sessionId}/generate` | Generate final document (used from Review screen) |
| GET | `/api/chat/document-sessions/{sessionId}/progress` | Get session progress (legacy, still works) |
| GET | `/api/chat/bookmarks` | List bookmarks |
| POST | `/api/chat/bookmarks` | Create bookmark |
| DELETE | `/api/chat/bookmarks/{bookmarkId}` | Delete bookmark |
