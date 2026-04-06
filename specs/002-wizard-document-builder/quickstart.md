# Quickstart: Wizard Document Builder

**Feature Branch**: `002-wizard-document-builder`

## Prerequisites

- .NET 8.0 SDK
- SQL Server with `DynamicDocumentsAssistant` database
- N8n workflow engine running at `localhost:5678`
- Connection string configured in `appsettings.json`

## Database Migration

Run the following SQL against the `DynamicDocumentsAssistant` database before starting the application:

```sql
-- Add wizard state to Sessions
ALTER TABLE Sessions ADD WizardState NVARCHAR(MAX) NULL;

-- Add AI processing status to GeneratedFields
ALTER TABLE GeneratedFields ADD AiProcessingStatus INT NOT NULL DEFAULT 0;
ALTER TABLE GeneratedFields ADD ProcessedAt DATETIME2 NULL;

-- Index for section-level AI status queries
CREATE NONCLUSTERED INDEX IX_GeneratedFields_SessionId_AiProcessingStatus
ON GeneratedFields (SessionId, AiProcessingStatus)
INCLUDE (FieldId, FieldValue, AiEnhancedValue, SectionId);

-- Backfill existing completed fields
UPDATE GeneratedFields
SET AiProcessingStatus = 2, ProcessedAt = GETDATE()
WHERE AiEnhancedValue IS NOT NULL AND AiEnhancedValue != '';
```

## Build & Run

```bash
cd DocumentAiGenerator
dotnet restore
dotnet build
dotnet run
```

Navigate to `https://localhost:{port}/Chat/Index` to access the wizard.

## Implementation Order

### Phase 1: Backend Foundation
1. Add new columns to database (migration script above)
2. Create `WizardStateDto`, `SubmitSectionRequest`, `SectionFieldsDto`, `ReviewSummaryDto`, `PreviewDocumentDto` models in `DocumentDocumentsModels.cs`
3. Create `WizardStateService.cs` — wizard state CRUD operations
4. Extend `GeneratedDocumentRepository.cs` — section-level field queries, AI status updates
5. Extend `SessionRepository.cs` — WizardState column read/write

### Phase 2: Background AI Processing
6. Create `BackgroundAiProcessor.cs` — fire-and-forget AI processing with SignalR callbacks
7. Extend `ChatService.cs` — `SubmitSectionAsync`, `UpdateFieldAsync`, `GetPreviewDocumentAsync`
8. Extend `DynamicSessionManager.cs` — wizard state initialization on session start

### Phase 3: SignalR & API Layer
9. Add new hub methods to `ChatHub.cs` — `SubmitSection`, `GetSectionFields`, `UpdateField`, `GetPreviewDocument`, `GetWizardState`, `GetReviewSummary`
10. Add new API endpoints to `ChatController.cs` — section submit, field update, preview, wizard state, review summary

### Phase 4: Frontend - Wizard Layout
11. Restructure `_MainDocument.cshtml` — two-panel wizard layout with tabs
12. Add wizard CSS styles (rail, tabs, section cards, badges)
13. Refactor `document-app.js` — wizard state machine, section navigation

### Phase 5: Frontend - Section Forms & Preview
14. Implement `renderSectionForm()` — all fields displayed simultaneously with guidance
15. Implement `renderSectionReadonly()` — read-only summary with edit buttons
16. Implement inline validation — live character count, format feedback
17. Implement `renderPreviewTab()` — preview document rendering with markdown-to-HTML
18. Implement notification badge — counter on Preview tab

### Phase 6: Frontend - Review & Finalize
19. Implement `renderReviewScreen()` — full document view + summary checklist
20. Wire up Finalize button to existing `GenerateDocument` flow
21. Implement section summary cards in wizard rail

## Key Files to Modify

| File | Change Type | Scope |
|------|------------|-------|
| `Models/DocumentDocumentsModels.cs` | Extend | Add 5 new DTO classes |
| `Services/WizardStateService.cs` | New | Wizard state management |
| `Services/BackgroundAiProcessor.cs` | New | Background AI processing |
| `Services/ChatService.cs` | Extend | 4 new public methods |
| `Services/DynamicSessionManager.cs` | Extend | Wizard initialization |
| `Services/GeneratedDocumentService.cs` | Extend | Preview assembly method |
| `Repositories/GeneratedDocumentRepository.cs` | Extend | Section-level queries |
| `Repositories/SessionRepository.cs` | Extend | WizardState CRUD |
| `Hubs/ChatHub.cs` | Extend | 6 new hub methods |
| `Controllers/ChatController.cs` | Extend | 5 new endpoints |
| `Views/Chat/_MainDocument.cshtml` | Rewrite | Wizard two-panel layout |
| `Views/Chat/_Scripts.cshtml` | Extend | Wizard initialization |
| `wwwroot/js/document-app.js` | Major refactor | Wizard state machine, forms, preview |
| `Program.cs` | Extend | Register 2 new services |

## Testing Checklist

- [ ] Create a new session → wizard rail shows all sections with "not started" status
- [ ] Fill all fields in section 1, click "Next Section" → section 1 shows "complete", wizard advances to section 2
- [ ] Switch to Preview tab → see section 1 content (AI-enhanced if processing done)
- [ ] Navigate back to section 1 → see read-only summary view with field values
- [ ] Click "Edit" on a field → field becomes editable, save triggers re-processing
- [ ] Complete all sections → Review & Finalize screen appears with checklist
- [ ] Click Finalize → document assembled and ready for download
- [ ] Close browser mid-session, reopen → wizard resumes at correct position
- [ ] Preview tab badge → shows count when AI content arrives while on Input tab
