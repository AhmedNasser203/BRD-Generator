# API Contracts: BRD System Production Revamp

**Branch**: `001-brd-system-revamp` | **Date**: 2026-03-20

## Existing Endpoints (Modified)

### POST /api/chat/document-sessions/{sessionId}/process-field

**Change**: Request payload now includes session context for AI-aware processing.

**Request body (updated)**:
```json
{
  "fieldCode": "string",
  "fieldValue": "string",
  "dataProcessingTypeId": 2,
  "previousFields": [
    {
      "sectionName": "Business Objectives",
      "fieldDisplayName": "Primary Objective",
      "fieldValue": "string (original user input)",
      "aiEnhancedValue": "string (AI-enhanced version)",
      "isSameSection": false
    }
  ],
  "documentType": "Business Requirements Specification",
  "projectName": "Employee Onboarding Portal"
}
```

**Response body (updated)**:
```json
{
  "success": true,
  "fieldCode": "string",
  "originalValue": "string",
  "enhancedValue": "string",
  "contradictions": [
    {
      "conflictingField": "FR-003",
      "description": "This requirement conflicts with the stated scope limitation",
      "severity": "high"
    }
  ],
  "suggestions": [
    "Consider adding a measurable performance target",
    "The acceptance criteria could be more specific"
  ],
  "processingTimeMs": 4500
}
```

---

### GET /Documents/{id}/download?format={format}

**Change**: Now returns actual binary DOCX/PDF files instead of UTF-8 encoded Markdown.

**Query parameters**:
| Parameter | Type | Required | Values | Default |
|-----------|------|----------|--------|---------|
| `format` | string | No | `markdown`, `docx`, `pdf` | `docx` |
| `version` | int | No | Version number | Latest |

**Response**:
- `Content-Type`: `application/vnd.openxmlformats-officedocument.wordprocessingml.document` (docx), `application/pdf` (pdf), `text/markdown` (markdown)
- `Content-Disposition`: `attachment; filename="BRD_{ProjectName}_v{Version}.{ext}"`
- Body: Binary file content

**Error responses**:
- `404`: Document or version not found
- `400`: Invalid format parameter
- `202`: Document generation in progress (with retry-after header)

---

## New Endpoints

### POST /api/chat/document-sessions/{sessionId}/review

Triggers a full document consistency review via AI before final generation.

**Request body**:
```json
{
  "reviewType": "full"
}
```

**Response body**:
```json
{
  "success": true,
  "qualityScore": {
    "overall": 82.5,
    "completeness": 90.0,
    "consistency": 75.0,
    "clarity": 85.0,
    "bestPractice": 80.0
  },
  "contradictions": [
    {
      "field1": "scope.boundaries",
      "field1Value": "Web application only",
      "field2": "requirements.mobile-access",
      "field2Value": "Users must be able to access via iOS and Android",
      "description": "Scope says web-only but requirements mention mobile apps",
      "severity": "high"
    }
  ],
  "gaps": [
    {
      "section": "Risk Assessment",
      "description": "No risk assessment section found",
      "suggestedContent": "Consider including: technical risks, resource risks, schedule risks, dependency risks"
    }
  ],
  "recommendations": [
    {
      "field": "nfr.performance",
      "currentText": "The system should be fast",
      "suggestion": "The system shall respond to user queries within 2 seconds under normal load (up to 100 concurrent users)",
      "reason": "Requirements should be measurable and testable"
    }
  ],
  "reviewedAt": "2026-03-20T14:30:00Z"
}
```

**Error responses**:
- `404`: Session not found
- `409`: Session not in a reviewable state (fields still in progress)
- `503`: AI service unavailable (with retry-after header)

---

### GET /api/chat/document-sessions/{sessionId}/versions

Returns version history for a BRD session.

**Response body**:
```json
{
  "sessionId": 42,
  "currentVersion": 3,
  "versions": [
    {
      "versionNumber": 3,
      "generatedAt": "2026-03-20T15:00:00Z",
      "createdBy": "john.doe",
      "changeSummary": "Updated functional requirements section based on stakeholder feedback; added 3 new non-functional requirements",
      "qualityScore": 88.5,
      "documentFormat": "docx",
      "fileSize": 245760,
      "isActive": true
    },
    {
      "versionNumber": 2,
      "generatedAt": "2026-03-19T10:00:00Z",
      "createdBy": "john.doe",
      "changeSummary": "Added risk assessment section; refined business objectives",
      "qualityScore": 76.0,
      "documentFormat": "docx",
      "fileSize": 198400,
      "isActive": false
    },
    {
      "versionNumber": 1,
      "generatedAt": "2026-03-18T09:00:00Z",
      "createdBy": "john.doe",
      "changeSummary": "Initial BRD generation",
      "qualityScore": 62.0,
      "documentFormat": "docx",
      "fileSize": 153600,
      "isActive": false
    }
  ]
}
```

---

### GET /api/chat/document-sessions/{sessionId}/versions/{v1}/diff/{v2}

Returns field-level differences between two versions.

**Response body**:
```json
{
  "sessionId": 42,
  "fromVersion": 1,
  "toVersion": 2,
  "changes": [
    {
      "sectionName": "Risk Assessment",
      "fieldCode": "risk.technical",
      "changeType": "added",
      "oldValue": null,
      "newValue": "Technical risks include API integration complexity..."
    },
    {
      "sectionName": "Business Objectives",
      "fieldCode": "objectives.primary",
      "changeType": "modified",
      "oldValue": "Improve employee onboarding process",
      "newValue": "Reduce employee onboarding time by 40% through digitization of paper-based processes"
    }
  ],
  "summary": "2 sections modified, 1 section added, 5 fields changed"
}
```

---

### GET /api/chat/document-sessions/{sessionId}/quality

Returns the latest quality analysis for a session.

**Response body**:
```json
{
  "sessionId": 42,
  "versionNumber": 3,
  "scores": {
    "overall": 82.5,
    "completeness": 90.0,
    "consistency": 75.0,
    "clarity": 85.0,
    "bestPractice": 80.0
  },
  "sectionScores": [
    {
      "sectionName": "Business Objectives",
      "score": 95.0,
      "status": "strong"
    },
    {
      "sectionName": "Functional Requirements",
      "score": 70.0,
      "status": "needs_improvement",
      "issues": [
        "3 requirements lack measurable acceptance criteria",
        "Requirement FR-007 conflicts with stated scope"
      ]
    }
  ],
  "actionItems": [
    {
      "priority": "high",
      "section": "Functional Requirements",
      "field": "FR-007",
      "action": "Resolve scope conflict or update scope boundaries",
      "navigateTo": "/api/chat/document-sessions/42/fields/FR-007"
    }
  ]
}
```

---

### GET /api/knowledge/{organizationId}/suggestions?section={section}&query={query}

Returns knowledge base suggestions for a field based on organizational history.

**Query parameters**:
| Parameter | Type | Required | Description |
|-----------|------|----------|-------------|
| `section` | string | Yes | Current section name |
| `query` | string | No | Partial input for contextual matching |
| `limit` | int | No | Max suggestions (default: 5) |

**Response body**:
```json
{
  "suggestions": [
    {
      "category": "requirement_pattern",
      "key": "data-retention-policy",
      "value": "The system shall retain all user data for a minimum of 7 years in compliance with corporate data retention policy DRP-2024",
      "sourceDocument": "Customer Portal BRD v2",
      "usageCount": 12,
      "relevanceScore": 0.92
    },
    {
      "category": "terminology",
      "key": "SSO",
      "value": "Single Sign-On via corporate Active Directory federation (ADFS)",
      "sourceDocument": "HR System Integration BRD",
      "usageCount": 8,
      "relevanceScore": 0.85
    }
  ]
}
```

---

### POST /api/chat/document-sessions/{sessionId}/generate

**Change**: Now supports format selection and triggers versioning.

**Request body (updated)**:
```json
{
  "format": "docx",
  "includeTableOfContents": true,
  "includeHeaderFooter": true,
  "templateProfileId": null,
  "skipReview": false
}
```

**Response body (updated)**:
```json
{
  "success": true,
  "versionNumber": 3,
  "documentId": 156,
  "format": "docx",
  "fileSize": 245760,
  "qualityScore": 82.5,
  "downloadUrl": "/Documents/156/download?format=docx",
  "generatedAt": "2026-03-20T15:00:00Z",
  "warnings": [
    "Quality score below 85 — consider reviewing flagged sections before sharing with stakeholders"
  ]
}
```
