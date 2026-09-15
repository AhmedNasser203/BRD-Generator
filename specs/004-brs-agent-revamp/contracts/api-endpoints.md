# API Contracts: BRS Agent Revamp

**Feature**: 004-brs-agent-revamp  
**Date**: 2026-04-07

## Overview

New REST API endpoints for process management, field AI enhancement, quality audit, and document import/export. All endpoints follow the existing pattern established by ChatController (route prefix, JSON responses, cookie authentication).

## Base URL

All endpoints are relative to the application root. Authentication is via existing cookie-based auth.

---

## Process Management — `/api/processes`

### List Processes for a Document

```
GET /api/processes/{documentInstanceId}
```

**Response 200**:
```json
{
  "success": true,
  "data": [
    {
      "id": 1,
      "documentInstanceId": 42,
      "sortOrder": 0,
      "title": "تقديم بلاغ عن مخالفة",
      "description": "في هذا الإجراء يقوم المبلّغ...",
      "flowDiagram": "flowchart TD\n    START[البداية]...",
      "aiEnhancedDescription": "...",
      "aiEnhancedFlowDiagram": "...",
      "status": "InProgress",
      "activitiesCount": 3,
      "createdAt": "2026-04-07T10:00:00Z",
      "updatedAt": "2026-04-07T12:30:00Z"
    }
  ]
}
```

### Create Process

```
POST /api/processes
```

**Request**:
```json
{
  "documentInstanceId": 42,
  "title": "تقديم بلاغ عن مخالفة"
}
```

**Response 201**:
```json
{
  "success": true,
  "data": {
    "id": 1,
    "documentInstanceId": 42,
    "sortOrder": 0,
    "title": "تقديم بلاغ عن مخالفة",
    "status": "Draft"
  }
}
```

### Update Process

```
PUT /api/processes/{id}
```

**Request**:
```json
{
  "title": "تقديم بلاغ عن مخالفة إلكترونية",
  "description": "في هذا الإجراء...",
  "flowDiagram": "flowchart TD\n    ...",
  "status": "InProgress"
}
```

**Response 200**:
```json
{
  "success": true,
  "data": { "id": 1, "title": "...", "updatedAt": "..." }
}
```

### Delete Process

```
DELETE /api/processes/{id}
```

**Response 200**:
```json
{ "success": true }
```

### Reorder Processes

```
PUT /api/processes/{documentInstanceId}/reorder
```

**Request**:
```json
{
  "processIds": [3, 1, 2]
}
```

**Response 200**:
```json
{ "success": true }
```

---

## Activity Management — `/api/processes/{processId}/activities`

### List Activities for a Process

```
GET /api/processes/{processId}/activities
```

**Response 200**:
```json
{
  "success": true,
  "data": [
    {
      "id": 10,
      "processId": 1,
      "activityCode": "ACT-001",
      "title": "تعبئة نموذج البلاغ",
      "role": "المبلّغ",
      "inputs": "بيانات المخالفة",
      "outputs": "بلاغ مسجّل في النظام",
      "description": "...",
      "integrationPoints": "...",
      "reportingRequirements": "...",
      "notes": "...",
      "sortOrder": 0,
      "status": "Complete",
      "businessRulesCount": 8,
      "screenFieldsCount": 12,
      "systemMessagesCount": 7
    }
  ]
}
```

### Get Activity with Full Details

```
GET /api/activities/{id}
```

**Response 200**:
```json
{
  "success": true,
  "data": {
    "id": 10,
    "processId": 1,
    "activityCode": "ACT-001",
    "title": "تعبئة نموذج البلاغ",
    "role": "المبلّغ",
    "inputs": "...",
    "outputs": "...",
    "description": "...",
    "integrationPoints": "...",
    "reportingRequirements": "...",
    "notes": "...",
    "sortOrder": 0,
    "status": "Draft",
    "businessRules": [
      { "id": 1, "ruleCode": "BR-001", "ruleText": "يجب أن يكون المبلّغ مسجلاً...", "sortOrder": 0 }
    ],
    "screenFields": [
      { "id": 1, "fieldCode": "FLD-001", "fieldTitle": "نوع المخالفة", "fieldType": "Dropdown", "isMandatory": true, "notes": "...", "linkedMessageCodes": "MSG-001", "sortOrder": 0 }
    ],
    "systemMessages": [
      { "id": 1, "messageCode": "MSG-001", "messageText": "تم إرسال البلاغ بنجاح", "messageType": "Success", "channel": "Screen", "sortOrder": 0 }
    ]
  }
}
```

### Create Activity

```
POST /api/processes/{processId}/activities
```

**Request**:
```json
{
  "title": "تعبئة نموذج البلاغ",
  "role": "المبلّغ"
}
```

**Response 201**: Activity object with auto-assigned activityCode (ACT-XXX).

### Update Activity

```
PUT /api/activities/{id}
```

**Request**: Partial update — any subset of activity fields.
```json
{
  "title": "تعبئة وإرسال نموذج البلاغ",
  "description": "...",
  "inputs": "...",
  "outputs": "..."
}
```

### Delete Activity

```
DELETE /api/activities/{id}
```

### Reorder Activities

```
PUT /api/processes/{processId}/activities/reorder
```

**Request**:
```json
{
  "activityIds": [12, 10, 11]
}
```

---

## Activity Sub-Entities — Batch Operations

### Update Business Rules for Activity

```
PUT /api/activities/{activityId}/business-rules
```

**Request**: Full replacement of all rules for the activity.
```json
{
  "rules": [
    { "ruleCode": "BR-001", "ruleText": "يجب أن يكون المبلّغ مسجلاً في النظام" },
    { "ruleCode": "BR-002", "ruleText": "لا يجوز تقديم بلاغ مكرر لنفس المخالفة" }
  ]
}
```

**Response 200**: Updated rules array with generated IDs.

### Update Screen Fields for Activity

```
PUT /api/activities/{activityId}/screen-fields
```

**Request**: Full replacement of all screen fields.
```json
{
  "fields": [
    { "fieldCode": "FLD-001", "fieldTitle": "نوع المخالفة", "fieldType": "Dropdown", "isMandatory": true, "notes": "قائمة أنواع المخالفات", "linkedMessageCodes": "MSG-001" }
  ]
}
```

### Update System Messages for Activity

```
PUT /api/activities/{activityId}/system-messages
```

**Request**: Full replacement of all messages.
```json
{
  "messages": [
    { "messageCode": "MSG-001", "messageText": "تم إرسال البلاغ بنجاح", "messageType": "Success", "channel": "Screen" }
  ]
}
```

---

## AI Enhancement — `/api/ai`

### Enhance a Document Field

```
POST /api/ai/enhance-field
```

**Request**:
```json
{
  "sessionId": "abc-123",
  "fieldId": 5,
  "fieldCode": "BUSINESS_NEED",
  "fieldValue": "النظام يحتاج لإدارة المخالفات",
  "previousFields": [
    { "fieldCode": "PROJECT_NAME", "value": "نظام المخالفات الإلكتروني", "isSameSection": false }
  ]
}
```

**Response 200**:
```json
{
  "success": true,
  "data": {
    "enhancedValue": "تعاني الهيئة حالياً من غياب نظام موحد...",
    "contradictions": [],
    "suggestions": ["Consider adding specific metrics"],
    "modelUsed": "gemini-2.5-flash",
    "processingTimeMs": 2340
  }
}
```

### Generate Complete Activity via AI

```
POST /api/ai/generate-activity
```

**Request**:
```json
{
  "processId": 1,
  "activityTitle": "تعبئة نموذج البلاغ",
  "activityRole": "المبلّغ",
  "processTitle": "تقديم بلاغ عن مخالفة",
  "processDescription": "في هذا الإجراء...",
  "previousActivities": [
    { "code": "ACT-001", "title": "...", "role": "..." }
  ]
}
```

**Response 200**:
```json
{
  "success": true,
  "data": {
    "activityCode": "ACT-002",
    "title": "تعبئة نموذج البلاغ",
    "role": "المبلّغ",
    "inputs": "...",
    "outputs": "...",
    "description": "...",
    "integrationPoints": "...",
    "reportingRequirements": "...",
    "notes": "...",
    "businessRules": [
      { "code": "BR-001", "text": "..." }
    ],
    "screenFields": [
      { "code": "FLD-001", "title": "...", "type": "...", "isMandatory": true, "notes": "...", "linkedMessages": ["MSG-001"] }
    ],
    "systemMessages": [
      { "code": "MSG-001", "text": "...", "type": "Success", "channel": "Screen" }
    ]
  }
}
```

### Generate Flow Diagram via AI

```
POST /api/ai/generate-flow-diagram
```

**Request**:
```json
{
  "processId": 1,
  "processTitle": "تقديم بلاغ عن مخالفة",
  "processDescription": "في هذا الإجراء...",
  "activities": [
    { "code": "ACT-001", "title": "...", "role": "..." }
  ]
}
```

**Response 200**:
```json
{
  "success": true,
  "data": {
    "mermaidCode": "flowchart TD\n    START[\"البداية\"] --> ACT001[\"تعبئة النموذج\"]\n    ...",
    "isValid": true
  }
}
```

### Validate Field

```
POST /api/ai/validate-field
```

**Request**:
```json
{
  "fieldCode": "BUSINESS_NEED",
  "fieldValue": "...",
  "outputFormat": "text"
}
```

**Response 200**:
```json
{
  "success": true,
  "data": {
    "isValid": true,
    "issues": [],
    "score": 85
  }
}
```

---

## Quality Audit — `/api/audit`

### Run Quality Audit

```
POST /api/audit/{documentInstanceId}
```

**Response 202** (accepted, processing async):
```json
{
  "success": true,
  "message": "Audit started",
  "auditId": "audit-xyz-123"
}
```

Results delivered via SignalR event `AuditCompleted`.

### Get Audit Report

```
GET /api/audit/{documentInstanceId}/report
```

**Response 200**:
```json
{
  "success": true,
  "data": {
    "documentInstanceId": 42,
    "runAt": "2026-04-07T14:00:00Z",
    "overallScore": 82,
    "issues": [
      {
        "severity": "High",
        "category": "Completeness",
        "message": "Objective #3 has no corresponding business process",
        "location": "Objectives / Process Mapping",
        "suggestion": "Add a process that addresses objective #3"
      },
      {
        "severity": "Medium",
        "category": "Consistency",
        "message": "Duplicate rule code BR-003 found in ACT-001 and ACT-004",
        "location": "Process 1 / Activities",
        "suggestion": "Renumber business rules to be unique within the process"
      }
    ],
    "summary": {
      "high": 1,
      "medium": 2,
      "low": 3,
      "totalIssues": 6
    }
  }
}
```

---

## Import / Export — `/api/documents`

### Import BRS from DOCX

```
POST /api/documents/import
Content-Type: multipart/form-data
```

**Form fields**:
- `file`: .docx file (max 10MB)
- `templateId`: INT — target template to map against

**Response 202** (accepted, processing async):
```json
{
  "success": true,
  "message": "Import started",
  "documentInstanceId": 43,
  "sessionId": "import-session-xyz"
}
```

Import progress and completion delivered via SignalR events: `ImportProgress`, `ImportCompleted`.

### Export BRS to DOCX

```
GET /api/documents/{documentInstanceId}/export
```

**Response 200**: Binary .docx file download.

**Headers**:
```
Content-Type: application/vnd.openxmlformats-officedocument.wordprocessingml.document
Content-Disposition: attachment; filename="BRS_ProjectName_v1.0.docx"
```

---

## Error Response Format

All endpoints use a consistent error format:

```json
{
  "success": false,
  "error": {
    "code": "PROCESS_NOT_FOUND",
    "message": "Process with ID 99 not found",
    "details": null
  }
}
```

**Common error codes**:
- `VALIDATION_ERROR` (400): Invalid input
- `NOT_FOUND` (404): Entity not found
- `AI_SERVICE_UNAVAILABLE` (503): n8n unreachable
- `AI_PROCESSING_FAILED` (502): n8n returned error
- `IMPORT_PARSE_ERROR` (422): Could not parse uploaded DOCX
- `FILE_TOO_LARGE` (413): Upload exceeds 10MB limit
