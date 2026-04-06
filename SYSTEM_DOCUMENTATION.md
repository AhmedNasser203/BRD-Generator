# Document AI Generator — Complete System Documentation

## Deep Developer Guide: BRD Building Flow from Start to Finish

> This document traces every method call, every database table interaction, and every code path
> from the moment a user opens the wizard to the final DOCX/PDF export.
> Any developer reading this will understand the full system architecture, code flow, and DB schema.

---

## Table of Contents

1. [System Architecture Overview](#1-system-architecture-overview)
2. [Technology Stack](#2-technology-stack)
3. [Database Schema (22 Tables)](#3-database-schema-22-tables)
4. [Complete BRD Building Flow](#4-complete-brd-building-flow)
   - [Phase 0: Connection & Template Loading](#phase-0-connection--template-loading)
   - [Phase 1A: Session Creation (Manual Path)](#phase-1a-session-creation)
   - [Phase 1B: Brief-to-Document (AI Describe & Generate Path)](#phase-1b-brief-to-document)
   - [Phase 2: Section-by-Section Data Entry (Wizard)](#phase-2-section-by-section-wizard)
   - [Phase 3: Background AI Enhancement](#phase-3-background-ai-enhancement)
   - [Phase 4: Preview & Review](#phase-4-preview--review)
   - [Phase 5: Document Generation & Export](#phase-5-document-generation--export)
5. [n8n Workflow Architecture](#5-n8n-workflow-architecture)
6. [SignalR Real-Time Events](#6-signalr-real-time-events)
7. [Key Services Reference](#7-key-services-reference)

---

## 1. System Architecture Overview

```
┌──────────────────────────────────────────────────────────────────┐
│                        Browser (JS Client)                       │
│                   wwwroot/js/document-app.js                     │
│                      Views/Chat/*.cshtml                         │
└────────────┬──────────────────────────────────────┬──────────────┘
             │ SignalR WebSocket                     │ HTTP REST
             ▼                                      ▼
┌────────────────────────┐              ┌──────────────────────────┐
│    ChatHub.cs          │              │  ChatController.cs       │
│  (Hubs/ChatHub.cs)     │              │  DocumentsController.cs  │
│  All wizard events     │              │  QualityController.cs    │
└────────┬───────────────┘              └──────────┬───────────────┘
         │                                         │
         ▼                                         │
┌────────────────────────────────────────────────────────────────┐
│                      Service Layer                              │
│  ChatService → DynamicSessionManager → WizardStateService       │
│  BriefToDocumentService → BackgroundAiProcessor                 │
│  DynamicDocumentGenerator → N8nService → GeneratedDocumentService│
│  DocxGeneratorService → ContextBuilderService                   │
└────────┬──────────────────────────────────┬────────────────────┘
         │ Dapper SQL                       │ HTTP POST
         ▼                                  ▼
┌─────────────────────┐          ┌──────────────────────────┐
│  SQL Server          │          │  n8n (localhost:5678)     │
│  DynamicDocuments-   │          │  ┌─ Brief-to-Document    │
│  Assistant10         │          │  │  (Gemini 2.5 Pro)     │
│  22 Tables           │          │  ├─ Field Processor      │
│  Stored Procedures   │          │  │  (Gemini 2.0 Flash)   │
└─────────────────────┘          │  └─ via OpenRouter API   │
                                 └──────────────────────────┘
```

---

## 2. Technology Stack

| Layer          | Technology                                                    |
|----------------|---------------------------------------------------------------|
| Backend        | C# 12 / .NET 8.0 + ASP.NET Core MVC                          |
| ORM            | Dapper 2.1.66 (micro-ORM, raw SQL + Stored Procedures)        |
| Real-time      | SignalR 1.2.0 (WebSocket hub for wizard events)               |
| Database       | SQL Server (Microsoft.Data.SqlClient 6.0.2)                   |
| AI Gateway     | n8n (self-hosted workflow engine, localhost:5678)              |
| AI Models      | Google Gemini 2.5 Pro (heavy) + Gemini 2.0 Flash (light) via OpenRouter |
| DOCX/PDF       | Syncfusion DocIO + DocIORenderer                              |
| Mapping        | AutoMapper 15.0.0                                             |
| Frontend       | Vanilla JS + SignalR client + Razor Views                     |

---

## 3. Database Schema (22 Tables)

### 3.1 Template Definition Tables (Design-time — set up by admin)

#### `Templates`
Defines document types (e.g., "Business Requirements Document").

| Column           | Type          | Description                     |
|------------------|---------------|---------------------------------|
| Id               | int (PK)      | Template ID                     |
| Name             | nvarchar(200) | Display name                    |
| Code             | nvarchar(50)  | Unique code (e.g., "BRD")       |
| Description      | nvarchar(500) | Template description            |
| IsActive         | bit           | Active flag                     |
| Version          | int           | Template version                |
| CreatedAt        | datetime2     | Creation timestamp              |
| CreatedBy        | nvarchar(100) | Creator                         |

#### `Sections`
Each template has ordered sections (e.g., "Basic Info", "Stakeholders", "Business Processes").

| Column           | Type          | Description                     |
|------------------|---------------|---------------------------------|
| Id               | int (PK)      | Section ID                      |
| TemplateId       | int (FK→Templates) | Parent template              |
| Code             | nvarchar(50)  | Section code (e.g., "BASIC_INFO") |
| DisplayName      | nvarchar(200) | Arabic display name             |
| Description      | nvarchar(500) | Section description             |
| SectionTypeId    | int (FK→SectionTypes) | Section type             |
| SortOrder        | int           | Display order                   |
| IsRequired       | bit           | Required flag                   |
| IsActive         | bit           | Active flag                     |

#### `Fields`
Each section has ordered fields (e.g., "Project Name", "Objectives", "Stakeholder List").

| Column               | Type          | Description                         |
|----------------------|---------------|-------------------------------------|
| Id                   | int (PK)      | Field ID                            |
| SectionId            | int (FK→Sections) | Parent section                  |
| FieldCode            | nvarchar(50)  | Unique code (e.g., "PROJECT_NAME")  |
| DisplayName          | nvarchar(200) | Arabic display name                 |
| FieldTypeId          | int (FK→FieldTypes) | Field type (Text, List, etc.) |
| DataProcessingTypeId | int (FK→DataProcessingTypes) | 1=Manual, 2=AI     |
| IsRequired           | bit           | Required flag                       |
| SortOrder            | int           | Display order                       |
| Prompt               | nvarchar(MAX) | AI prompt for enhancing this field  |
| PlaceholderText      | nvarchar(500) | Input placeholder                   |
| HelpText             | nvarchar(500) | Help tooltip text                   |
| DefaultValue         | nvarchar(MAX) | Default value                       |
| ValidationRules      | nvarchar(MAX) | JSON validation rules               |
| FieldOptions         | nvarchar(MAX) | JSON options (columns for tables)   |
| ContentTemplate      | nvarchar(MAX) | Template for rendering              |
| ProcessingInstructions | nvarchar(MAX) | AI processing instructions        |
| MinLength            | int           | Minimum length                      |
| MaxLength            | int           | Maximum length                      |
| IncludeDynamicFields | bit           | Whether field spawns sub-fields     |
| IsConditional        | bit           | Conditional visibility              |
| ConditionalLogic     | nvarchar(MAX) | Conditional logic JSON              |

#### `DynamicFields`
Sub-fields generated at runtime (e.g., individual stakeholders from a stakeholder list).

| Column           | Type          | Description                     |
|------------------|---------------|---------------------------------|
| Id               | int (PK)      | Dynamic field ID                |
| ParentFieldId    | int (FK→Fields) | Parent field                  |
| FieldCode        | nvarchar(50)  | Auto-generated code             |
| DisplayName      | nvarchar(200) | Display name (from user input)  |
| FieldType        | int           | Inherits from parent            |
| SortOrder        | int           | Order within parent             |
| Prompt, etc.     | (same as Fields) | Inherits from parent         |

### 3.2 Lookup Tables

| Table                | Key Columns        | Purpose                                     |
|----------------------|--------------------|---------------------------------------------|
| `FieldTypes`         | Id, Name           | Text=1, Textarea=2, List=3, StructuredList=4, MessageStructure=5, DynamicFields=6, Mermaid=7 |
| `DataProcessingTypes`| Id, Name           | Manual=1, AI=2, Hybrid=3                    |
| `ProgressStatus`     | Id, Name           | Started=1, InProgress=2, Completed=3        |
| `SectionTypes`       | Id, Name           | Standard=1, Dynamic=2                       |
| `Users`              | Id, UserId         | User profiles and employee data              |

### 3.3 Session & Generated Data Tables (Runtime — per BRD session)

#### `Sessions`
One row per BRD building session.

| Column             | Type           | Description                          |
|--------------------|----------------|--------------------------------------|
| Id                 | int (PK)       | Auto-increment ID                    |
| SessionId          | nvarchar(100)  | GUID session identifier              |
| UserId             | nvarchar(100)  | Owner user                           |
| TemplateId         | int (FK)       | Template being used                  |
| ProjectName        | nvarchar(300)  | BRD project name                     |
| Status             | int            | ProgressStatus enum                  |
| SelectedSections   | nvarchar(MAX)  | JSON array of section IDs            |
| CollectedData      | nvarchar(MAX)  | JSON collected field data            |
| CurrentSectionId   | int            | Current wizard section               |
| CurrentFieldId     | int            | Current wizard field                 |
| CurrentFieldType   | nvarchar(20)   | "regular" or "dynamic"               |
| TotalSteps         | int            | Total fields to complete             |
| CompletedSteps     | int            | Fields completed so far              |
| WizardState        | nvarchar(MAX)  | JSON wizard navigation state         |
| CompletedAt        | datetime2      | Completion timestamp                 |
| CreatedAt          | datetime2      | Creation timestamp                   |
| LastUpdated        | datetime2      | Last update timestamp                |

#### `GeneratedDocuments`
One row per session — holds the assembled document content.

| Column           | Type           | Description                          |
|------------------|----------------|--------------------------------------|
| Id               | uniqueidentifier (PK) | Document GUID                 |
| SessionId        | nvarchar(100)  | FK to Sessions.SessionId             |
| UserId           | nvarchar(100)  | Owner                                |
| TemplateId       | int            | Template used                        |
| Title            | nvarchar(300)  | Document title                       |
| Content          | nvarchar(MAX)  | Assembled markdown content           |
| Format           | nvarchar(20)   | "markdown" / "docx" / "pdf"         |
| FileBytes        | varbinary(MAX) | Binary DOCX/PDF bytes                |
| FileFormat       | nvarchar(20)   | Format of binary file                |
| FileSize         | bigint         | File size in bytes                   |
| Status           | int            | Document status                      |
| IsActive         | bit            | Active flag                          |
| Version          | int            | Auto-incrementing version            |
| DownloadCount    | int            | Download counter                     |
| GeneratedAt      | datetime2      | Generation timestamp                 |

#### `GeneratedSections`
One row per section within a generated document.

| Column              | Type           | Description                       |
|---------------------|----------------|-----------------------------------|
| Id                  | int (PK)       | Generated section ID              |
| GeneratedDocumentsId| uniqueidentifier (FK) | Parent document             |
| SectionId           | int (FK)       | Template section reference        |
| GeneratedContent    | nvarchar(MAX)  | Section content                   |
| GeneratedAt         | datetime2      | Generation timestamp              |

#### `GeneratedFields`
One row per field value — stores both user input and AI-enhanced output.

| Column              | Type           | Description                       |
|---------------------|----------------|-----------------------------------|
| Id                  | int (PK)       | Generated field ID                |
| GeneratedDocumentsId| uniqueidentifier (FK) | Parent document             |
| FieldId             | int (FK)       | Template field reference          |
| SectionId           | int            | Section reference                 |
| FieldValue          | nvarchar(MAX)  | Original user input               |
| AiEnhancedValue     | nvarchar(MAX)  | AI-processed output               |
| AiProcessingStatus  | int            | 0=Pending, 1=Processing, 2=Complete, 3=Failed |
| AiProcessedAt       | datetime2      | AI processing timestamp           |
| SessionId           | nvarchar(100)  | Session reference                 |
| DisplayName         | nvarchar(200)  | Field display name                |
| Prompt              | nvarchar(MAX)  | AI prompt used                    |
| DataProcessingTypeId| int            | Processing type                   |

### 3.4 Feature Tables

| Table                    | Purpose                                              |
|--------------------------|------------------------------------------------------|
| `QualityScores`          | AI-generated quality assessment scores per session    |
| `DocumentVersions`       | Version history snapshots of documents                |
| `AiInteractionLogs`      | Logs every AI call (model, prompt, response, timing)  |
| `AiProcessingQueue`      | Retry queue for failed AI processing                  |
| `Bookmarks`              | User bookmarks on sessions                            |
| `Notifications`          | System notifications for users                        |
| `Organizations`          | Organization/tenant data                              |
| `KnowledgeEntries`       | Knowledge base entries for AI context                 |
| `DocumentTemplateProfiles` | Template configuration profiles                     |

---

## 4. Complete BRD Building Flow

### Phase 0: Connection & Template Loading

**When:** User opens the Document Generator page in browser.

```
Browser → SignalR WebSocket → ChatHub.OnConnectedAsync()
```

**Code Flow:**

1. **`ChatHub.OnConnectedAsync()`** — `Hubs/ChatHub.cs:42`
   - Extracts `userId` from JWT claims
   - Adds connection to SignalR group `user_{userId}`
   - Calls three helper methods in parallel:

2. **`ChatHub.SendTemplates()`** — `Hubs/ChatHub.cs:585`
   ```csharp
   var templates = await _chatService.GetActiveTemplatesAsync();
   await Clients.Caller.SendAsync("TemplatesReceived", templates);
   ```

3. **`ChatService.GetActiveTemplatesAsync()`** → **`DynamicTemplateService.GetActiveTemplatesAsync()`**
   - **DB Query:** `SELECT * FROM Templates WHERE IsActive = 1`
   - **DB Table:** `Templates`

4. **`ChatHub.SendUserSessions()`** — `Hubs/ChatHub.cs:599`
   ```csharp
   var sessions = await _chatService.GetUserSessionsAsync(userId);
   ```
   - **DB Query:** `SELECT * FROM Sessions WHERE UserId = @UserId ORDER BY CreatedAt DESC`
   - **DB Table:** `Sessions`
   - Groups sessions by date (today / 7 days / year)
   - Emits `SessionsReceived`

5. **`ChatHub.SendUserBookmarks()`** — `Hubs/ChatHub.cs:628`
   - **DB Table:** `Bookmarks`
   - Emits `BookmarksReceived`

**When user selects a template:**

6. **`ChatHub.GetSections(templateId)`** — `Hubs/ChatHub.cs:80`
   ```csharp
   var sections = await _chatService.GetSectionsAsync(templateId);
   await Clients.Caller.SendAsync("SectionsReceived", {...});
   ```
   - **DB Query:** `SELECT * FROM Sections WHERE TemplateId = @TemplateId AND IsActive = 1 ORDER BY SortOrder`
   - **DB Table:** `Sections`

---

### Phase 1A: Session Creation

**When:** User clicks "Start" after selecting template + sections + project name.

```
Browser → SignalR → ChatHub.StartSession(templateId, selectedSectionIds, projectName)
```

**Code Flow:**

1. **`ChatHub.StartSession()`** — `Hubs/ChatHub.cs:96`
   ```csharp
   var sessionId = Guid.NewGuid().ToString();
   var session = await _chatService.StartDynamicSessionAsync(sessionId, userId, request);
   ```

2. **`ChatService.StartDynamicSessionAsync()`** — `Services/ChatService.cs:98`
   → delegates to `DynamicSessionManager.StartSessionAsync()`

3. **`DynamicSessionManager.StartSessionAsync()`** — `Services/DynamicSessionManager.cs:456`

   **Step 3a: Validate request**
   ```csharp
   await ValidateSessionRequestAsync(request);
   ```
   - Checks TemplateId > 0, ProjectName non-empty, SelectedSectionIds non-empty
   - **DB:** Verifies template exists in `Templates`, sections exist in `Sections`

   **Step 3b: Calculate total steps**
   ```csharp
   session.TotalSteps = await CalculateInitialTotalStepsAsync(request.SelectedSectionIds);
   ```
   - For each section ID: `SELECT * FROM Fields WHERE SectionId = @SectionId`
   - **DB Table:** `Fields`
   - Sums field counts across all selected sections

   **Step 3c: Set first field**
   ```csharp
   await SetFirstFieldAsync(session, request.SelectedSectionIds);
   ```
   - Gets first section's fields ordered by SortOrder
   - Sets `session.CurrentSectionId` and `session.CurrentFieldId`
   - **DB Table:** `Sections` + `Fields`

   **Step 3d: Create session record**
   ```csharp
   var createdSession = await _sessionRepository.CreateSessionAsync(session);
   ```
   - **DB:** `INSERT INTO Sessions (SessionId, UserId, TemplateId, ProjectName, Status, SelectedSections, ...)`
   - **DB Table:** `Sessions` — **INSERT**

   **Step 3e: Create GeneratedDocuments + GeneratedSections**
   ```csharp
   await _generatedDocumentService.SaveDocumentInitialDataAsync(sessionId, userId, request);
   ```
   - **DB:** `INSERT INTO GeneratedDocuments (Id, SessionId, UserId, TemplateId, Title, ...)`
   - **DB Table:** `GeneratedDocuments` — **INSERT** (one row, empty Content)
   - Then for each selected section:
   - **DB:** `INSERT INTO GeneratedSections (GeneratedDocumentsId, SectionId, GeneratedContent, ...)`
   - **DB Table:** `GeneratedSections` — **INSERT** (one row per section, empty content)

   **Step 3f: Initialize wizard state**
   ```csharp
   await _wizardStateService.InitializeWizardStateAsync(sessionId, selectedSections);
   ```
   - Builds `WizardStateDto` JSON with sections list, all status = "not_started"
   - **DB:** `UPDATE Sessions SET WizardState = @Json WHERE SessionId = @SessionId`
   - **DB Table:** `Sessions` — **UPDATE** (WizardState column)

4. **Back in ChatHub:** Emits SignalR events:
   - `SessionStarted` → session object
   - `SessionProgress` → progress DTO
   - `WizardStateUpdated` → wizard state with section rail

---

### Phase 1B: Brief-to-Document (AI Describe & Generate Path)

**When:** User enters a brief description and clicks "Generate" on the Describe screen.
This is an alternative to manual section-by-section entry — AI fills ALL fields at once.

```
Browser → SignalR → ChatHub.GenerateFromBrief(sessionId, brief)
```

**Code Flow:**

1. **`ChatHub.GenerateFromBrief()`** — `Hubs/ChatHub.cs:767`
   ```csharp
   var briefService = Context.GetHttpContext()?.RequestServices.GetService<BriefToDocumentService>();
   var session = await _chatService.GetSessionBySessionIdAsync(sessionId);
   var result = await briefService.GenerateFromBriefAsync(sessionId, connectionId, brief, ...);
   ```
   - **DB:** `SELECT * FROM Sessions WHERE SessionId = @SessionId` — to get TemplateId and SelectedSections

2. **`BriefToDocumentService.GenerateFromBriefAsync()`** — `Services/BriefToDocumentService.cs:47`

   **Step 2a: Build template structure payload**
   ```csharp
   var templatePayload = await BuildTemplateStructureAsync(templateId, selectedSectionIds);
   ```
   - **DB:** `SELECT * FROM Sections WHERE TemplateId = @TemplateId`
   - **DB:** For each section: `SELECT * FROM Fields WHERE SectionId = @SectionId ORDER BY SortOrder`
   - **DB:** For fields with IncludeDynamicFields: `SELECT * FROM DynamicFields WHERE ParentFieldId = @FieldId`
   - **DB Tables:** `Sections`, `Fields`, `DynamicFields`
   - Builds `TemplateStructurePayload` with section codes, field codes, types, prompts, columns

   **Step 2b: Call n8n AI**
   ```csharp
   var aiResponse = await _n8nService.GenerateFromBriefAsync(brief, templatePayload);
   ```

3. **`N8nService.GenerateFromBriefAsync()`** — `Services/N8nService.cs:708`
   ```csharp
   var payload = new {
       action = "generate_from_brief",
       brief = brief,
       templateStructure = templatePayload,
       instructions = BuildBriefInstructions(templatePayload),  // ← Master Prompt
       modelHint = "heavy"
   };
   ```
   - **`BuildBriefInstructions()`** — `Services/N8nService.cs:804`
     - Builds ~120-line Arabic master prompt with:
       - Role definition (Senior Business Analyst for Saudi government systems)
       - Quality standards (5+ bullet points, Arabic only, no placeholders)
       - Output format rules (JSON structure matching template)
       - Field type rules with examples (Text, List, StructuredList, MessageStructure, DynamicFields, Mermaid)
       - Saudi domain knowledge
       - Dynamic section/field structure from template
       - Final quality reminders

   - **HTTP POST** to `http://localhost:5678/webhook/brief-to-document`
   - n8n workflow: Webhook → Parse Input → Validate → AI Agent (Gemini 2.5 Pro via OpenRouter) → Clean Response → Respond
   - Returns JSON: `{ "success": true, "output": "{...BRD JSON...}" }`

4. **Back in BriefToDocumentService — Parse AI Response**
   ```csharp
   var fieldValues = ParseAiResponse(aiResponse.Output, templatePayload);
   ```
   - Parses JSON like: `{ "sections": { "BASIC_INFO": { "PROJECT_NAME": "...", ... } } }`
   - Maps section codes → section IDs, field codes → field IDs
   - Returns `Dictionary<int, Dictionary<int, string>>` (sectionId → fieldId → value)

5. **Populate GeneratedFields**
   ```csharp
   var savedIds = await _documentRepository.SaveSectionFieldsAsync(sessionId, sectionId, document.Id, fields);
   ```
   - **DB:** For each field: `INSERT INTO GeneratedFields (GeneratedDocumentsId, FieldId, SectionId, FieldValue, SessionId, DisplayName, Prompt, DataProcessingTypeId, AiProcessingStatus=0)`
   - Or `UPDATE GeneratedFields SET FieldValue = @Value WHERE SessionId = @SessionId AND FieldId = @FieldId`
   - **DB Table:** `GeneratedFields` — **INSERT/UPDATE** (one row per field)

6. **Phase 2: Trigger per-field AI enhancement**
   ```csharp
   await TriggerPerFieldEnhancementAsync(sessionId, document.Id, selectedSectionIds, userId);
   ```
   - For each section: loads saved fields from `GeneratedFields`, fires `BackgroundAiProcessor`
   - This is the same pipeline as manual path (see Phase 3 below)

7. **SignalR events emitted during process:**
   - `BriefGenerationProgress` → status updates at 5%, 15%, 50%, 60%, 96%, 100%
   - `BriefGenerationComplete` → final result

---

### Phase 2: Section-by-Section Wizard

**When:** User fills in fields for each section and clicks "Submit Section".

```
Browser → SignalR → ChatHub.SubmitSection(sessionId, sectionId, fieldValuesJson)
```

**Code Flow:**

1. **`ChatHub.SubmitSection()`** — `Hubs/ChatHub.cs:472`
   ```csharp
   var fieldValues = JsonSerializer.Deserialize<Dictionary<int, string>>(fieldValuesJson);
   var updatedState = await _chatService.SubmitSectionAsync(sessionId, userId, sectionId, fieldValues);
   await Clients.Caller.SendAsync("WizardStateUpdated", updatedState);
   ```

2. **`ChatService.SubmitSectionAsync()`** — `Services/ChatService.cs:509`

   **Step 2a: Get document record**
   ```csharp
   var document = await _generatedDocumentRepository.GetDocumentBySessionIdAsync(sessionId);
   ```
   - **DB:** Stored Procedure `[dbo].[GeneratedDocuments_GetDocument]` with @SessionId
   - **DB Table:** `GeneratedDocuments`

   **Step 2b: Save all field values**
   ```csharp
   var fieldIdMap = await _generatedDocumentRepository.SaveSectionFieldsAsync(
       sessionId, sectionId, document.Id, fieldValues);
   ```
   - **DB:** For each field in the dictionary:
     - `INSERT INTO GeneratedFields (GeneratedDocumentsId, FieldId, SectionId, FieldValue, SessionId, ...)`
     - Or `UPDATE GeneratedFields SET FieldValue = @Value WHERE SessionId = @SessionId AND FieldId = @FieldId`
   - **DB Table:** `GeneratedFields` — **UPSERT**
   - Returns map of FieldId → GeneratedFieldId

   **Step 2c: Mark section complete and advance wizard**
   ```csharp
   await _wizardStateService.UpdateSectionStatusAsync(sessionId, sectionId, "complete");
   var state = await _wizardStateService.GetWizardStateAsync(sessionId);
   var nextIndex = state.CurrentSectionIndex + 1;
   await _wizardStateService.SetCurrentSectionAsync(sessionId, nextIndex);
   ```
   - **DB:** `UPDATE Sessions SET WizardState = @Json WHERE SessionId = @SessionId`
   - **DB Table:** `Sessions` — **UPDATE** (WizardState JSON)

   **Step 2d: Fire background AI processing**
   ```csharp
   var savedFields = await _generatedDocumentRepository.GetFieldsBySectionAsync(sessionId, sectionId);
   _backgroundAiProcessor.ProcessSectionFieldsAsync(sessionId, sectionId, savedFields, userId, projectName, null);
   ```
   - Gets all GeneratedFields for the section
   - Fires and forgets → Phase 3

---

### Phase 2.5: Loading Section Fields (Navigation)

**When:** User navigates to a section in the wizard sidebar.

```
Browser → SignalR → ChatHub.GetSectionFields(sessionId, sectionId)
```

**Code Flow:**

1. **`ChatService.GetSectionFieldsAsync()`** — `Services/ChatService.cs:562`

   **Step 1a: Get field definitions**
   ```csharp
   var section = await _templateService.GetSectionWithFieldsAsync(sectionId);
   ```
   - **DB:** `SELECT * FROM Sections WHERE Id = @SectionId`
   - **DB:** `SELECT * FROM Fields WHERE SectionId = @SectionId ORDER BY SortOrder`
   - **DB Tables:** `Sections`, `Fields`

   **Step 1b: Get saved values**
   ```csharp
   var savedFields = await _generatedDocumentRepository.GetFieldsBySectionAsync(sessionId, sectionId);
   ```
   - **DB:** `SELECT * FROM GeneratedFields WHERE SessionId = @SessionId AND SectionId = @SectionId`
   - **DB Table:** `GeneratedFields`

   **Step 1c: Get wizard state for section status**
   ```csharp
   var wizardState = await _wizardStateService.GetWizardStateAsync(sessionId);
   ```
   - **DB:** `SELECT WizardState FROM Sessions WHERE SessionId = @SessionId`
   - **DB Table:** `Sessions`

   **Step 1d: Merge template definitions with saved values**
   - For each field: combines template metadata (type, prompt, options) with saved data (value, AI enhanced value, AI status)
   - If field has `IncludeDynamicFields = true`:
     ```csharp
     var dynamicFields = await _dynamicFieldsRepository.GetDynamicFieldsByParentAsync(field.FieldId);
     ```
     - **DB:** `SELECT * FROM DynamicFields WHERE ParentFieldId = @FieldId ORDER BY SortOrder`
     - **DB Table:** `DynamicFields`

   Returns `SectionFieldsDto` → emits `SectionFieldsReceived`

---

### Phase 3: Background AI Enhancement

**When:** Triggered after SubmitSection (Phase 2) or Brief-to-Document (Phase 1B).
Runs in background — user continues working while AI processes fields.

**Code Flow:**

1. **`BackgroundAiProcessor.ProcessSectionFieldsAsync()`** — `Services/BackgroundAiProcessor.cs:43`
   ```csharp
   // Fire-and-forget — runs on Task.Run
   var aiFields = fields.Where(f => f.DataProcessingTypeId == 2).ToList(); // Only AI-type fields
   var semaphore = aiFields.Count >= 10 ? new SemaphoreSlim(2, 2) : _n8nSemaphore; // 2-3 concurrent
   var tasks = aiFields.Select(field => ProcessSingleFieldAsync(field, ...));
   var results = await Task.WhenAll(tasks);
   ```

2. **For each AI field — `ProcessSingleFieldAsync()`** — `Services/BackgroundAiProcessor.cs:108`

   **Step 2a: Mark field as processing**
   ```csharp
   await _generatedDocumentRepository.UpdateFieldAiStatusAsync(field.GeneratedFieldId, 1);
   ```
   - **DB:** `UPDATE GeneratedFields SET AiProcessingStatus = 1 WHERE Id = @Id`
   - **DB Table:** `GeneratedFields` — **UPDATE**

   **Step 2b: Call AI via DynamicDocumentGenerator**
   ```csharp
   var result = await _documentGenerator.ProcessFieldWithN8nAsync(field, projectName, documentType);
   ```

3. **`DynamicDocumentGenerator.ProcessFieldWithN8nAsync()`** — `Services/DynamicDocumentGenerator.cs:361`

   **Step 3a: Build context from previous fields**
   ```csharp
   var context = await _contextBuilderService.BuildContextAsync(sessionId, displayName, sectionName);
   ```
   - Fetches previously completed fields from `GeneratedFields` for cross-field context
   - **DB Table:** `GeneratedFields`

   **Step 3b: Call n8n with context**
   ```csharp
   var result = await _n8nService.ProcessDocumentFieldWithContextAsync(field, context, projectName, documentType);
   ```

4. **`N8nService.ProcessDocumentFieldWithContextAsync()`** — `Services/N8nService.cs:120`
   ```csharp
   var request = new N8nDocumentFieldRequest {
       SessionId, DisplayName, FieldValue, Prompt,
       DataProcessingTypeId, PreviousFields = context,
       ProjectName, DocumentType,
       ModelHint = ClassifyFieldComplexity(field)  // "heavy" or "light"
   };
   ```
   - **HTTP POST** to `http://localhost:5678/webhook/document-field-processor`
   - n8n workflow: Webhook → Route by ModelHint → AI Agent (Gemini Pro or Flash) → Clean → Respond
   - ModelHint: fields with long text or StructuredList/Mermaid get "heavy" (Gemini 2.5 Pro), simple fields get "light" (Gemini 2.0 Flash)
   - Returns: `{ "output": "enhanced text", "contradictions": [...], "suggestions": [...] }`

5. **Log AI interaction**
   ```csharp
   await _aiLogRepository.InsertLogAsync(new AiInteractionLog { ... });
   ```
   - **DB:** `INSERT INTO AiInteractionLogs (...)`
   - **DB Table:** `AiInteractionLogs` — **INSERT**

6. **On failure — enqueue for retry**
   ```csharp
   await _aiQueueRepository.EnqueueAsync(new AiQueueItem { ... MaxRetries = 3 });
   ```
   - **DB:** `INSERT INTO AiProcessingQueue (...)`
   - **DB Table:** `AiProcessingQueue` — **INSERT**

7. **Back in BackgroundAiProcessor — save result**

   **On success:**
   ```csharp
   await _generatedDocumentRepository.UpdateFieldAiResultAsync(generatedFieldId, enhancedValue, 2, DateTime.UtcNow);
   ```
   - **DB:** `UPDATE GeneratedFields SET AiEnhancedValue = @Value, AiProcessingStatus = 2, AiProcessedAt = @Date WHERE Id = @Id`
   - **DB Table:** `GeneratedFields` — **UPDATE**

   **On failure (after 1 retry):**
   ```csharp
   await _generatedDocumentRepository.UpdateFieldAiStatusAsync(generatedFieldId, 3, DateTime.UtcNow);
   ```
   - **DB:** `UPDATE GeneratedFields SET AiProcessingStatus = 3, AiProcessedAt = @Date WHERE Id = @Id`
   - **DB Table:** `GeneratedFields` — **UPDATE**

8. **SignalR notifications (per field):**
   ```csharp
   // On success:
   await _hubContext.Clients.Group($"user_{userId}").SendAsync("FieldProcessingComplete", new {
       SessionId, FieldId, SectionId, EnhancedValue, ProcessingTimeMs
   });
   // On failure:
   await _hubContext.Clients.Group($"user_{userId}").SendAsync("FieldProcessingFailed", new {
       SessionId, FieldId, SectionId, ErrorMessage
   });
   ```

9. **After all fields in section complete:**
   ```csharp
   await _hubContext.Clients.Group($"user_{userId}").SendAsync("SectionAiComplete", new {
       SessionId, SectionId, ProcessedCount, FailedCount
   });
   await wizardStateService.UpdateSectionAiCountsAsync(sessionId, sectionId);
   ```
   - Updates `WizardState` JSON with AI counts
   - **DB Table:** `Sessions` — **UPDATE** (WizardState)

---

### Phase 4: Preview & Review

**When:** User clicks "Preview" tab or "Review & Finalize".

#### 4a: Live Preview

```
Browser → SignalR → ChatHub.GetPreviewDocument(sessionId)
```

1. **`GeneratedDocumentService.GetPreviewDocumentAsync()`** — `Services/GeneratedDocumentService.cs:310`
   ```csharp
   var allFields = await _repository.GetAllFieldsForPreviewAsync(sessionId);
   ```
   - **DB:** Joins `GeneratedFields` + `Sections` to get all fields with section names
   - **DB Tables:** `GeneratedFields`, `Sections`
   - Assembles markdown document:
     - For status=2 (AI complete): uses `AiEnhancedValue`
     - For status=1 (processing): inserts `<!-- processing:fieldId -->` placeholder
     - For status=0 (pending): uses raw `FieldValue`
   - Returns `PreviewDocumentDto` with content, total/processed counts, pending IDs
   - Emits `PreviewDocumentReady`

#### 4b: Review Summary

```
Browser → SignalR → ChatHub.GetReviewSummary(sessionId)
```

1. **`WizardStateService.GetReviewSummaryAsync()`** — `Services/WizardStateService.cs:150`
   ```csharp
   var state = await GetWizardStateAsync(sessionId);
   var counts = await _generatedDocumentRepository.GetAiProcessingCountsAsync(sessionId);
   var allFields = await _generatedDocumentRepository.GetAllFieldsForPreviewAsync(sessionId);
   ```
   - **DB:** `SELECT AiProcessingStatus, COUNT(*) FROM GeneratedFields WHERE SessionId = @SessionId GROUP BY AiProcessingStatus`
   - **DB Table:** `GeneratedFields`, `Sessions`
   - Calculates: total sections, complete sections, total fields, AI processed, AI pending, AI failed, word count
   - Returns `ReviewSummaryDto`
   - Emits `ReviewSummaryReady`

---

### Phase 5: Document Generation & Export

**When:** User clicks "Generate Document" (for markdown) or "Download DOCX/PDF".

#### 5a: Generate Markdown Document

```
Browser → SignalR → ChatHub.GenerateDocument(sessionId, "markdown")
```

1. **`ChatService.GenerateDynamicDocumentAsync()`** — `Services/ChatService.cs:130`
   ```csharp
   var aiResult = await _generatedDocumentService.ProcessAndEnhanceDocumentFieldsAsync(sessionId);
   ```

2. **`GeneratedDocumentService.ProcessAndEnhanceDocumentFieldsAsync()`** — `Services/GeneratedDocumentService.cs:42`
   - **DB:** `EXEC [dbo].[GeneratedDocuments_GetGeneratedFields] @SessionId`
   - **DB Table:** `GeneratedFields` (via stored procedure)
   - For each field with `DataProcessingTypeId == 2`:
     - Calls `DynamicDocumentGenerator.ProcessFieldWithN8nAsync()` (same as Phase 3)
     - Saves AI enhanced value: `UPDATE GeneratedFields SET AiEnhancedValue = @Value WHERE Id = @Id`
   - Assembles final content from all fields (AI-enhanced where available)
   - Updates document: `EXEC [dbo].[GeneratedDocuments_UpdateContentAndVersion] @Id, @Content`
   - **DB Table:** `GeneratedDocuments` — **UPDATE** (Content, Version++)

3. **Back in ChatHub:** Emits `DocumentGenerated` with content and download URL

#### 5b: Generate DOCX File

```
Browser → HTTP GET → DocumentsController → DocxGeneratorService.GenerateDocxAsync()
```

1. **`DocxGeneratorService.GenerateDocxAsync()`** — `Services/DocxGeneratorService.cs:33`

   **Step 1a: Load all fields**
   ```csharp
   var fields = await _documentRepository.GetGeneratedFieldsAsync(sessionId);
   ```
   - **DB:** `EXEC [dbo].[GeneratedDocuments_GetGeneratedFields] @SessionId`
   - **DB Table:** `GeneratedFields`

   **Step 1b: Load DOCX template**
   ```csharp
   var document = LoadOrCreateTemplate(options.TemplatePath);
   ```
   - Loads `.docx` template from filesystem (Syncfusion DocIO)
   - If not found, creates default template programmatically with cover page, TOC, body section

   **Step 1c: Replace cover page placeholders**
   ```csharp
   ReplacePlaceholders(document, new Dictionary<string, string> {
       { "{{ProjectName}}", projectName },
       { "{{Date}}", DateTime.Now.ToString("yyyy-MM-dd") },
       { "{{Version}}", "1.0" }
   });
   ```

   **Step 1d: Build body content**
   - Groups fields by section name
   - For each section: adds Heading1, then for each field:
     - JSON arrays → Converts to Word tables (StructuredList) or bullet lists (List)
     - Markdown tables → Converts to Word tables
     - Mermaid diagrams → Renders as styled code blocks with note
     - Procedure instances (nested JSON) → Renders as Heading2 sub-sections
     - Plain text → Adds as paragraph

   **Step 1e: Update Table of Contents**
   ```csharp
   document.UpdateTableOfContents();
   ```

   **Step 1f: Save as byte array**
   ```csharp
   document.Save(docStream, FormatType.Docx);
   ```

   **Step 1g: Save bytes to DB**
   ```csharp
   await _documentRepository.SaveDocumentBytesAsync(documentId, bytes, "docx", bytes.Length);
   ```
   - **DB:** `UPDATE GeneratedDocuments SET FileBytes = @FileBytes, FileFormat = 'docx', FileSize = @Size WHERE Id = @DocumentId`
   - **DB Table:** `GeneratedDocuments` — **UPDATE**

#### 5c: Generate PDF

```csharp
public async Task<byte[]> GeneratePdfAsync(string sessionId, DocxGenerationOptions options)
{
    var docxBytes = await GenerateDocxAsync(sessionId, options);  // Build DOCX first
    // Then convert via Syncfusion DocIORenderer
    using var renderer = new DocIORenderer();
    using var pdfDoc = renderer.ConvertToPDF(document);
}
```

---

## 5. n8n Workflow Architecture

### Workflow 1: "Brief to Document Generator"

**Endpoint:** `POST /webhook/brief-to-document`

```
Webhook → Parse Brief Input → Has Error? ──true──→ Validation Error ──→ Respond
                                  │ false                                    ↑
                                  ▼                                          │
                           AI Generate BRD ──success──→ Clean AI Response ───┘
                           (Gemini 2.5 Pro)     │
                                                └──error──→ Handle AI Error ─┘
```

**Input payload:**
```json
{
  "brief": "وصف المشروع...",
  "instructions": "<master prompt ~120 lines>",
  "templateStructure": { "sections": [...] },
  "modelHint": "heavy"
}
```

**Output:** `{ "success": true, "output": "{JSON matching template structure}" }`

### Workflow 2: "Document AI Generator" (Per-Field Processor)

**Endpoint:** `POST /webhook/document-field-processor`

```
Webhook → Route by ModelHint ──heavy──→ AI Agent (Gemini 2.5 Pro) ──→ Clean ──→ Respond
                               └──light──→ AI Agent (Gemini 2.0 Flash) ──→ Clean ──┘
```

**Input payload:**
```json
{
  "sessionId": "...",
  "displayName": "أهداف المشروع",
  "fieldValue": "user input text",
  "prompt": "field-specific AI prompt",
  "previousFields": [{ "fieldName": "...", "value": "..." }],
  "projectName": "...",
  "modelHint": "heavy | light"
}
```

**Output:** `{ "output": "enhanced text", "contradictions": [...], "suggestions": [...] }`

### Model Selection Logic (ClassifyFieldComplexity)

| Condition | Model | ModelHint |
|-----------|-------|-----------|
| FieldValue > 500 chars | Gemini 2.5 Pro | "heavy" |
| FieldType = StructuredList, MessageStructure, Mermaid | Gemini 2.5 Pro | "heavy" |
| FieldType = List with > 5 items | Gemini 2.5 Pro | "heavy" |
| Everything else | Gemini 2.0 Flash | "light" |

---

## 6. SignalR Real-Time Events

All events are sent via `ChatHub` to the user's group `user_{userId}`.

| Event                      | When                              | Payload                            |
|---------------------------|-----------------------------------|------------------------------------|
| `TemplatesReceived`        | On connect                        | List of active templates           |
| `SessionsReceived`        | On connect                        | Grouped user sessions              |
| `BookmarksReceived`       | On connect                        | User bookmarks                     |
| `SectionsReceived`        | Template selected                 | Sections for template              |
| `SessionStarted`          | Session created                   | Session object                     |
| `SessionProgress`         | Session created / field submitted | Progress DTO                       |
| `WizardStateUpdated`      | Section submitted / state changed | Wizard state with section rail     |
| `SectionFieldsReceived`   | Section navigation                | Fields with saved values           |
| `FieldProcessingComplete` | AI field done (success)           | Enhanced value + timing            |
| `FieldProcessingFailed`   | AI field done (failure)           | Error message                      |
| `SectionAiComplete`       | All AI fields in section done     | Processed/failed counts            |
| `BriefGenerationProgress` | During brief-to-document          | Status + message + progress %      |
| `BriefGenerationComplete` | Brief generation done             | Result with field counts           |
| `PreviewDocumentReady`    | Preview requested                 | Markdown content + counts          |
| `ReviewSummaryReady`      | Review tab opened                 | Summary with AI counts + word count|
| `DocumentGenerated`       | Document export done              | Content + download URL             |
| `SuggestionsReady`        | Context AI suggestions            | Contradictions + suggestions       |
| `VersionCreated`          | Version saved                     | Version number + quality score     |
| `ReviewStarted`           | Quality review begins             | Session + timestamp                |
| `ReviewCompleted`         | Quality review done               | Overall score + timestamp          |

---

## 7. Key Services Reference

| Service                    | File                              | Responsibility                                  |
|---------------------------|-----------------------------------|-------------------------------------------------|
| `ChatHub`                 | Hubs/ChatHub.cs                   | SignalR entry point for all wizard events        |
| `ChatService`             | Services/ChatService.cs           | Orchestrator — routes to specialized services    |
| `DynamicSessionManager`   | Services/DynamicSessionManager.cs | Session lifecycle, field-by-field navigation     |
| `WizardStateService`      | Services/WizardStateService.cs    | Wizard navigation state (section rail)           |
| `BriefToDocumentService`  | Services/BriefToDocumentService.cs| Two-phase AI generation from brief               |
| `BackgroundAiProcessor`   | Services/BackgroundAiProcessor.cs | Concurrent background AI processing              |
| `DynamicDocumentGenerator`| Services/DynamicDocumentGenerator.cs | Field-level AI processing, document assembly   |
| `N8nService`              | Services/N8nService.cs            | HTTP client for all n8n webhook calls            |
| `GeneratedDocumentService`| Services/GeneratedDocumentService.cs | Document CRUD, preview assembly, content gen  |
| `DocxGeneratorService`    | Services/DocxGeneratorService.cs  | DOCX/PDF export with Syncfusion DocIO            |
| `ContextBuilderService`   | Services/ContextBuilderService.cs | Builds cross-field context for AI                |
| `DynamicTemplateService`  | Services/DynamicTemplateService.cs| Template/Section/Field CRUD                      |
| `QualityAnalysisService`  | Services/QualityAnalysisService.cs| AI-powered document quality scoring              |
| `VersioningService`       | Services/VersioningService.cs     | Document version management                      |

| Repository                    | File                                     | DB Tables Accessed                    |
|-------------------------------|------------------------------------------|---------------------------------------|
| `SessionRepository`           | Repositories/DocumentSessionRepository.cs | `Sessions`                           |
| `GeneratedDocumentRepository` | Repositories/GeneratedDocumentRepository.cs | `GeneratedDocuments`, `GeneratedSections`, `GeneratedFields` |
| `DynamicFieldsRepository`     | Repositories/DynamicFieldsRepository.cs  | `DynamicFields`                       |
| `BookmarkRepository`          | Repositories/BookmarkRepository.cs       | `Bookmarks`                           |
| `UserRepository`              | Repositories/UserRepository.cs           | `Users`                               |
| `AiLogRepository`             | Repositories/AiLogRepository.cs          | `AiInteractionLogs`                   |
| `AiQueueRepository`           | Repositories/AiQueueRepository.cs        | `AiProcessingQueue`                   |
| `QualityRepository`           | Repositories/QualityRepository.cs        | `QualityScores`                       |
| `VersionRepository`           | Repositories/VersionRepository.cs        | `DocumentVersions`                    |

---

*Generated for the Document AI Generator system — DynamicDocumentsAssistant10 database*
