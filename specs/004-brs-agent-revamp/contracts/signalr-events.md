# SignalR Event Contracts: BRS Agent Revamp

**Feature**: 004-brs-agent-revamp  
**Date**: 2026-04-07

## Overview

New SignalR events extend the existing ChatHub. All events are sent to the user group `user_{userId}` matching the existing pattern.

## Process Editor Events

### ProcessAiEnhancing

Sent when AI enhancement starts for a process field (title, description, or flow diagram).

```json
{
  "event": "ProcessAiEnhancing",
  "data": {
    "processId": 1,
    "fieldName": "description",
    "status": "processing"
  }
}
```

### ProcessAiEnhanced

Sent when AI enhancement completes for a process field.

```json
{
  "event": "ProcessAiEnhanced",
  "data": {
    "processId": 1,
    "fieldName": "description",
    "enhancedValue": "...",
    "status": "completed"
  }
}
```

### ActivityGenerating

Sent when AI starts generating a complete activity.

```json
{
  "event": "ActivityGenerating",
  "data": {
    "processId": 1,
    "activityCode": "ACT-002",
    "status": "processing"
  }
}
```

### ActivityGenerated

Sent when AI completes generating a full activity with rules, fields, and messages.

```json
{
  "event": "ActivityGenerated",
  "data": {
    "processId": 1,
    "activityId": 10,
    "activityCode": "ACT-002",
    "status": "completed",
    "businessRulesCount": 8,
    "screenFieldsCount": 12,
    "systemMessagesCount": 7
  }
}
```

### ActivityGenerationFailed

Sent when AI activity generation fails.

```json
{
  "event": "ActivityGenerationFailed",
  "data": {
    "processId": 1,
    "activityCode": "ACT-002",
    "error": "AI service timed out",
    "retryAvailable": true
  }
}
```

## Flow Diagram Events

### FlowDiagramGenerating

```json
{
  "event": "FlowDiagramGenerating",
  "data": {
    "processId": 1,
    "status": "processing"
  }
}
```

### FlowDiagramGenerated

```json
{
  "event": "FlowDiagramGenerated",
  "data": {
    "processId": 1,
    "mermaidCode": "flowchart TD\n    ...",
    "isValid": true,
    "status": "completed"
  }
}
```

## Field Enhancement Events (Extending Existing)

### FieldAiEnhancing

Extends existing `FieldAiProcessing` event with enhanced prompt metadata.

```json
{
  "event": "FieldAiEnhancing",
  "data": {
    "sessionId": "abc-123",
    "fieldId": 5,
    "fieldCode": "BUSINESS_NEED",
    "modelHint": "light",
    "status": "processing"
  }
}
```

### FieldAiEnhanced

```json
{
  "event": "FieldAiEnhanced",
  "data": {
    "sessionId": "abc-123",
    "fieldId": 5,
    "fieldCode": "BUSINESS_NEED",
    "enhancedValue": "...",
    "contradictions": [],
    "suggestions": [],
    "status": "completed"
  }
}
```

## Quality Audit Events

### AuditStarted

```json
{
  "event": "AuditStarted",
  "data": {
    "documentInstanceId": 42,
    "auditId": "audit-xyz-123",
    "status": "processing"
  }
}
```

### AuditProgress

Sent periodically during audit (local checks first, then AI checks).

```json
{
  "event": "AuditProgress",
  "data": {
    "documentInstanceId": 42,
    "phase": "local_checks",
    "progressPercent": 40,
    "issuesFoundSoFar": 2
  }
}
```

### AuditCompleted

```json
{
  "event": "AuditCompleted",
  "data": {
    "documentInstanceId": 42,
    "overallScore": 82,
    "issueSummary": { "high": 1, "medium": 2, "low": 3 },
    "status": "completed"
  }
}
```

## Import Events

### ImportProgress

```json
{
  "event": "ImportProgress",
  "data": {
    "documentInstanceId": 43,
    "phase": "parsing_tables",
    "progressPercent": 60,
    "sectionsFound": 8,
    "processesFound": 3
  }
}
```

### ImportCompleted

```json
{
  "event": "ImportCompleted",
  "data": {
    "documentInstanceId": 43,
    "status": "completed",
    "summary": {
      "sectionsImported": 8,
      "processesImported": 3,
      "activitiesImported": 12,
      "flaggedForReview": 2
    }
  }
}
```

### ImportFailed

```json
{
  "event": "ImportFailed",
  "data": {
    "documentInstanceId": 43,
    "error": "Could not parse document structure",
    "status": "failed"
  }
}
```

## N8n Webhook Contracts

### New Webhook: Process Activity Generator

**URL**: `POST {n8nBaseUrl}/webhook/process-activity-generator`

**Request**:
```json
{
  "processTitle": "تقديم بلاغ عن مخالفة",
  "processDescription": "في هذا الإجراء...",
  "activityTitle": "تعبئة نموذج البلاغ",
  "activityRole": "المبلّغ",
  "activityNumber": 2,
  "previousActivities": [
    { "code": "ACT-001", "title": "...", "role": "..." }
  ],
  "projectName": "نظام المخالفات الإلكتروني",
  "documentContext": {
    "businessNeed": "...",
    "objectives": ["..."],
    "roles": ["..."]
  },
  "systemPrompt": "أنت محلل أعمال أول متخصص في توثيق أنشطة العمليات..."
}
```

**Response**:
```json
{
  "success": true,
  "activity": {
    "activityCode": "ACT-002",
    "title": "...",
    "role": "...",
    "inputs": "...",
    "outputs": "...",
    "description": "...",
    "integrationPoints": "...",
    "reportingRequirements": "...",
    "notes": "...",
    "businessRules": [{ "code": "BR-001", "text": "..." }],
    "screenFields": [{ "code": "FLD-001", "title": "...", "type": "...", "isMandatory": true, "notes": "...", "linkedMessages": ["MSG-001"] }],
    "systemMessages": [{ "code": "MSG-001", "text": "...", "type": "Success", "channel": "Screen" }]
  }
}
```

### New Webhook: Document Quality Audit

**URL**: `POST {n8nBaseUrl}/webhook/document-quality-audit`

**Request**:
```json
{
  "documentInstanceId": 42,
  "objectives": ["..."],
  "processes": [
    {
      "title": "...",
      "activities": [
        { "code": "ACT-001", "title": "...", "businessRules": [...], "screenFields": [...] }
      ]
    }
  ],
  "generalBusinessRules": ["..."],
  "systemPrompt": "أنت مدقق جودة وثائق BRS..."
}
```

**Response**:
```json
{
  "success": true,
  "issues": [
    { "severity": "High", "category": "Completeness", "message": "...", "location": "...", "suggestion": "..." }
  ],
  "overallScore": 82
}
```
