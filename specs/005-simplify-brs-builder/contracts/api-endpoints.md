# API Endpoints Contract: Simplified BRS Builder

**Branch**: `005-simplify-brs-builder` | **Date**: 2026-04-08

## Overview

This document defines the API surface after simplification. Endpoints marked **REMOVE** are deleted. Endpoints marked **MODIFY** have changed behavior. Endpoints marked **KEEP** are unchanged. Endpoints marked **NEW** are additions.

## REST Endpoints (ChatController)

**Base Route**: `/api/chat/`

### Session Management

| Method | Route | Status | Description |
|--------|-------|--------|-------------|
| GET | `/document-sessions` | KEEP | List all user sessions |
| POST | `/document-sessions` | MODIFY | Create session — skips brief generation, initializes wizard immediately |
| PUT | `/document-sessions/{sessionId}` | KEEP | Update session metadata |
| DELETE | `/document-sessions/{sessionId}` | KEEP | Delete session |

**MODIFY: POST `/document-sessions`**

New behavior: Creates session and initializes wizard state in one call. No brief step.

Request:
```json
{
  "templateId": 9,
  "selectedSectionIds": [1, 2, 3],
  "projectName": "نظام إدارة المخالفات"
}
```

Response:
```json
{
  "sessionId": "abc-123",
  "wizardState": {
    "currentSectionIndex": 0,
    "activeTab": "input",
    "sections": [
      {
        "sectionId": 1,
        "displayName": "معلومات المشروع",
        "status": "not_started",
        "fieldCount": 5,
        "completedFieldCount": 0
      }
    ]
  }
}
```

### Field Processing

| Method | Route | Status | Description |
|--------|-------|--------|-------------|
| POST | `/document-sessions/{sessionId}/process-field` | KEEP | Process single field with AI enrichment |
| GET | `/document-sessions/{sessionId}/progress` | KEEP | Get session progress |

### Document Generation

| Method | Route | Status | Description |
|--------|-------|--------|-------------|
| POST | `/document-sessions/{sessionId}/generate` | KEEP | Generate final document |
| GET | `/document-sessions/{sessionId}/download-docx` | MODIFY | Download DOCX — uses template-based generation |
| POST | `/document-sessions/{sessionId}/generate-from-brief` | **REMOVE** | Brief generation eliminated |

### Wizard Operations

| Method | Route | Status | Description |
|--------|-------|--------|-------------|
| POST | `/document-sessions/{sessionId}/sections/{sectionId}/submit` | KEEP | Submit section field values |
| GET | `/document-sessions/{sessionId}/sections/{sectionId}/fields` | KEEP | Get section fields with current values |
| GET | `/document-sessions/{sessionId}/wizard-state` | KEEP | Get wizard state |
| GET | `/document-sessions/{sessionId}/review-summary` | KEEP | Get review summary |
| GET | `/document-sessions/{sessionId}/preview` | KEEP | Get document preview |
| PUT | `/document-sessions/{sessionId}/fields/{fieldId}` | KEEP | Update individual field value |

### Process Management (Business Processes)

| Method | Route | Status | Description |
|--------|-------|--------|-------------|
| GET | `/document-sessions/{sessionId}/processes` | KEEP | List processes for session |
| POST | `/document-sessions/{sessionId}/processes` | KEEP | Create new process |
| PUT | `/document-sessions/{sessionId}/processes/{processId}` | KEEP | Update process |
| DELETE | `/document-sessions/{sessionId}/processes/{processId}` | KEEP | Delete process |
| GET | `/document-sessions/{sessionId}/processes/{processId}/activities` | KEEP | List activities |
| POST | `/document-sessions/{sessionId}/processes/{processId}/activities` | KEEP | Create activity |
| PUT | `/activities/{activityId}` | KEEP | Update activity with sub-data |
| GET | `/activities/{activityId}/details` | KEEP | Get activity with rules/fields/messages |

### Prompt Management (NEW)

| Method | Route | Status | Description |
|--------|-------|--------|-------------|
| GET | `/admin/templates/{templateId}/prompts` | **NEW** | List all field prompts for a template |
| GET | `/admin/fields/{fieldId}/prompt` | **NEW** | Get single field's prompt details |
| PUT | `/admin/fields/{fieldId}/prompt` | **NEW** | Update field's enhanced prompt |

**NEW: GET `/admin/templates/{templateId}/prompts`**

Response:
```json
{
  "templateId": 9,
  "templateName": "BRS",
  "systemPrompt": "...",
  "sections": [
    {
      "sectionId": 1,
      "displayName": "معلومات المشروع",
      "fields": [
        {
          "fieldId": 25,
          "fieldCode": "BUSINESS_NEED",
          "displayName": "الحاجة التجارية",
          "enhancedPrompt": "...",
          "modelHint": "heavy",
          "exampleOutput": "...",
          "outputFormat": "paragraph"
        }
      ]
    }
  ]
}
```

**NEW: PUT `/admin/fields/{fieldId}/prompt`**

Request:
```json
{
  "enhancedPrompt": "Updated prompt text...",
  "modelHint": "heavy",
  "exampleOutput": "Updated example...",
  "outputFormat": "paragraph"
}
```

### Templates & Sections

| Method | Route | Status | Description |
|--------|-------|--------|-------------|
| GET | `/document-types` | KEEP | List available templates |
| GET | `/document-types/{templateId}/sections` | KEEP | List sections for template |

### Bookmarks

| Method | Route | Status | Description |
|--------|-------|--------|-------------|
| GET | `/bookmarks` | KEEP | List bookmarks |
| POST | `/bookmarks` | KEEP | Create bookmark |
| DELETE | `/bookmarks/{bookmarkId}` | KEEP | Delete bookmark |

## N8N Webhook Contracts

### Webhooks to KEEP

| Endpoint | Purpose |
|----------|---------|
| `POST /webhook/document-field-processor` | Per-field AI enrichment (core) |
| `POST /webhook/document-complete-generator` | Final document assembly |
| `POST /webhook/document-review` | Quality review |
| `POST /webhook/field-suggestions` | Field suggestions |
| `POST /webhook/process-activity-generator` | Activity AI generation |
| `POST /webhook/flow-diagram-generator` | Mermaid diagram generation |
| `POST /webhook/document-quality-audit` | Quality audit |

### Webhooks to REMOVE

| Endpoint | Reason |
|----------|--------|
| `POST /webhook/brief-to-document` | Brief generation eliminated |

### Field Processor Payload (unchanged)

Request:
```json
{
  "sessionId": "string",
  "displayName": "string",
  "fieldValue": "user input text",
  "prompt": "field's EnhancedPrompt from DB",
  "dataProcessingTypeId": 2,
  "previousFields": [
    {
      "sectionName": "string",
      "fieldDisplayName": "string",
      "fieldValue": "string",
      "aiEnhancedValue": "string",
      "isSameSection": true
    }
  ],
  "documentType": "BRS",
  "projectName": "string",
  "modelHint": "light|heavy",
  "fieldType": 8,
  "columns": ["col1", "col2"]
}
```

Response:
```json
{
  "success": true,
  "fieldCode": "string",
  "originalValue": "string",
  "enhancedValue": "AI enriched content",
  "contradictions": [
    {
      "conflictingField": "string",
      "description": "string",
      "severity": "low|medium|high"
    }
  ],
  "suggestions": ["string"],
  "processingTimeMs": 1500
}
```
