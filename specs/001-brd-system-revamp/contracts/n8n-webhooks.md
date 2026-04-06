# N8N Webhook Contracts: BRD System Production Revamp

**Branch**: `001-brd-system-revamp` | **Date**: 2026-03-20

## Existing Webhooks (Modified)

### POST /webhook/document-field-processor

**Change**: Request now includes session context; response includes contradictions and suggestions.

**Request payload (updated)**:
```json
{
  "sessionId": 42,
  "displayName": "Primary Business Objective",
  "fieldValue": "We want to make the onboarding process faster",
  "prompt": "Enhance this business objective into a clear, measurable statement that follows BRD best practices...",
  "dataProcessingTypeId": 2,
  "context": {
    "documentType": "Business Requirements Specification",
    "projectName": "Employee Onboarding Portal",
    "currentSection": "Business Objectives",
    "previousSections": [
      {
        "sectionName": "Project Overview",
        "fields": [
          {
            "displayName": "Project Description",
            "value": "A web-based portal to digitize the employee onboarding process...",
            "isTruncated": false
          }
        ]
      }
    ],
    "currentSectionFields": [
      {
        "displayName": "Business Problem",
        "value": "Current onboarding takes 5 days with 12 paper forms...",
        "aiEnhancedValue": "The existing employee onboarding process requires an average of 5 business days...",
        "isTruncated": false
      }
    ]
  }
}
```

**Response payload (updated)**:
```json
{
  "success": true,
  "enhancedValue": "Reduce employee onboarding completion time from 5 business days to 1 business day by digitizing all 12 paper-based forms into a unified web portal, achieving a 80% reduction in administrative processing time.",
  "contradictions": [],
  "suggestions": [
    "Consider specifying the target user group (all employees vs. specific departments)"
  ],
  "metadata": {
    "modelUsed": "google/gemini-2.5-pro",
    "processingTimeMs": 3200,
    "inputTokens": 1450,
    "outputTokens": 380
  }
}
```

**Processing routes by `dataProcessingTypeId`**:

| Type ID | Route | AI Model | Description |
|---------|-------|----------|-------------|
| 1 | Simple Text Processor | None | Trim, validate, format — no AI |
| 2 | AI Enhancement Agent | Gemini 2.5 Pro or Claude Sonnet | Full BRD-specific field enhancement with context |
| 3 | Contradiction Detector | Claude Sonnet | Cross-section consistency analysis |
| 4 | Suggestion Generator | Gemini Flash or Claude Haiku | Fast pre-population suggestions |

---

## New Webhooks

### POST /webhook/document-review

Full document consistency review. Called after all fields are processed, before final document generation.

**Request payload**:
```json
{
  "sessionId": 42,
  "documentType": "Business Requirements Specification",
  "projectName": "Employee Onboarding Portal",
  "sections": [
    {
      "sectionName": "Project Overview",
      "sectionOrder": 1,
      "fields": [
        {
          "fieldCode": "overview.description",
          "displayName": "Project Description",
          "originalValue": "string",
          "aiEnhancedValue": "string"
        }
      ]
    },
    {
      "sectionName": "Business Objectives",
      "sectionOrder": 2,
      "fields": [
        {
          "fieldCode": "objectives.primary",
          "displayName": "Primary Objective",
          "originalValue": "string",
          "aiEnhancedValue": "string"
        },
        {
          "fieldCode": "objectives.secondary",
          "displayName": "Secondary Objectives",
          "originalValue": "string",
          "aiEnhancedValue": "string"
        }
      ]
    }
  ],
  "reviewOptions": {
    "checkContradictions": true,
    "checkGaps": true,
    "checkClarity": true,
    "checkBestPractices": true
  }
}
```

**Response payload**:
```json
{
  "success": true,
  "overallScore": 82.5,
  "scores": {
    "completeness": 90.0,
    "consistency": 75.0,
    "clarity": 85.0,
    "bestPractice": 80.0
  },
  "contradictions": [
    {
      "field1": "scope.boundaries",
      "field1Section": "Project Scope",
      "field1Text": "This project covers web application only",
      "field2": "requirements.mobile",
      "field2Section": "Functional Requirements",
      "field2Text": "Users must access the system via iOS and Android",
      "description": "Scope explicitly limits to web, but requirements include mobile platforms",
      "severity": "high",
      "suggestedResolution": "Either expand scope to include mobile or remove mobile requirement"
    }
  ],
  "gaps": [
    {
      "type": "missing_section",
      "description": "No risk assessment found",
      "suggestedContent": "Add a risk assessment section covering: technical risks, resource risks, schedule risks, and mitigation strategies"
    },
    {
      "type": "incomplete_field",
      "fieldCode": "nfr.performance",
      "description": "Performance requirement is vague ('system should be fast')",
      "suggestedContent": "The system shall process user requests within 2 seconds under normal load (up to 100 concurrent users)"
    }
  ],
  "ambiguities": [
    {
      "fieldCode": "requirements.auth",
      "currentText": "Users should be authenticated",
      "interpretation1": "Simple username/password authentication",
      "interpretation2": "Corporate SSO integration via ADFS",
      "recommendation": "Specify the exact authentication method required"
    }
  ],
  "metadata": {
    "modelUsed": "anthropic/claude-sonnet-4",
    "processingTimeMs": 12500,
    "inputTokens": 8200,
    "outputTokens": 2100
  }
}
```

**Error response**:
```json
{
  "success": false,
  "error": "AI service unavailable",
  "errorCode": "AI_UNAVAILABLE",
  "retryAfterSeconds": 30
}
```

---

### POST /webhook/field-suggestions

Generates pre-population suggestions for an upcoming field based on session context. Called asynchronously when the user navigates to a new field.

**Request payload**:
```json
{
  "sessionId": 42,
  "targetFieldCode": "requirements.functional.fr001",
  "targetFieldName": "First Functional Requirement",
  "targetSectionName": "Functional Requirements",
  "prompt": "Suggest a functional requirement based on the business objectives and scope",
  "context": {
    "documentType": "Business Requirements Specification",
    "projectName": "Employee Onboarding Portal",
    "completedSections": [
      {
        "sectionName": "Business Objectives",
        "summary": "Reduce onboarding time from 5 days to 1 day by digitizing 12 paper forms"
      },
      {
        "sectionName": "Project Scope",
        "summary": "Web application for HR department and new employees, excluding payroll integration"
      }
    ]
  }
}
```

**Response payload**:
```json
{
  "success": true,
  "suggestions": [
    {
      "text": "The system shall provide a digital form builder that allows HR administrators to create, modify, and publish onboarding forms without technical assistance.",
      "confidence": 0.92,
      "rationale": "Derived from objective to digitize 12 paper forms — the system needs a way to manage these digital forms"
    },
    {
      "text": "The system shall allow new employees to complete all onboarding forms through a self-service web portal accessible from any modern browser.",
      "confidence": 0.88,
      "rationale": "Derived from scope (web application for new employees) and objective (reduce onboarding time)"
    },
    {
      "text": "The system shall track completion status of each onboarding form per employee and display progress to both the employee and their HR representative.",
      "confidence": 0.85,
      "rationale": "Standard BRD best practice — tracking and visibility are expected for workflow digitization"
    }
  ],
  "metadata": {
    "modelUsed": "google/gemini-2.5-flash",
    "processingTimeMs": 1800,
    "inputTokens": 850,
    "outputTokens": 420
  }
}
```

---

## N8N Workflow Node Structure (Updated)

```
┌─────────────────────┐
│   Webhook Start     │ ← POST /webhook/document-field-processor
└─────────┬───────────┘
          ↓
┌─────────────────────┐
│   Context Builder   │ ← Code node: builds system prompt with session history
│   (Code Node)       │   from request.context
└─────────┬───────────┘
          ↓
┌─────────────────────┐
│   Processing Router │ ← Switch node on dataProcessingTypeId
│   (Switch Node)     │
└──┬──────┬──────┬────┘
   ↓      ↓      ↓
┌──────┐┌──────┐┌──────┐
│Type 1││Type 2││Type 3│ (+ Type 4)
│Simple││AI    ││Check │
└──┬───┘└──┬───┘└──┬───┘
   │       ↓       │
   │  ┌─────────┐  │
   │  │ Model   │  │
   │  │ Selector│  │
   │  └────┬────┘  │
   │       ↓       │
   │  ┌─────────┐  │
   │  │AI Agent │  │
   │  │(Gemini) │  │
   │  └────┬────┘  │
   ↓       ↓       ↓
┌─────────────────────┐
│   Response Merger   │ ← Code node: standardize output format
│   (Code Node)       │
└─────────┬───────────┘
          ↓
┌─────────────────────┐
│   Webhook Response  │ ← Returns JSON to .NET app
└─────────────────────┘


┌─────────────────────┐
│ Webhook (Review)    │ ← POST /webhook/document-review (separate workflow)
└─────────┬───────────┘
          ↓
┌─────────────────────┐
│ Review Prompt       │ ← Code node: build comprehensive review prompt
│ Builder             │
└─────────┬───────────┘
          ↓
┌─────────────────────┐
│ Review AI Agent     │ ← Claude Sonnet — full document analysis
│ (LangChain Agent)   │
└─────────┬───────────┘
          ↓
┌─────────────────────┐
│ Score Calculator    │ ← Code node: parse AI response, calculate scores
└─────────┬───────────┘
          ↓
┌─────────────────────┐
│ Webhook Response    │ ← Returns quality analysis JSON
└─────────────────────┘
```

## SignalR Events (ChatHub — Updated)

### Existing events (unchanged)
- `FieldProcessingProgress` — real-time field processing status
- `DocumentGenerationProgress` — document generation status

### New events

| Event | Direction | Payload | Trigger |
|-------|-----------|---------|---------|
| `ReviewStarted` | Server → Client | `{sessionId, estimatedTimeSeconds}` | Document review initiated |
| `ReviewCompleted` | Server → Client | `{sessionId, overallScore, issueCount}` | Document review finished |
| `SuggestionsReady` | Server → Client | `{sessionId, fieldCode, suggestions[]}` | Field suggestions generated |
| `QueueItemProcessed` | Server → Client | `{sessionId, fieldCode, success}` | Queued AI task completed |
| `VersionCreated` | Server → Client | `{sessionId, versionNumber, qualityScore}` | New document version generated |
