# Quickstart: BRS Agent Revamp

**Feature**: 004-brs-agent-revamp  
**Date**: 2026-04-07

## Prerequisites

- .NET 8.0 SDK installed
- SQL Server instance with DynamicDocumentsAssistant10 database
- n8n instance running (local or remote) with API key configured
- Node.js (for Mermaid CLI, used in DOCX export only)

## Getting Started

### 1. Run Database Migrations

Execute the new migration scripts in order against the DynamicDocumentsAssistant10 database:

```
Scripts/Migration_004_ProcessTables.sql
Scripts/Migration_005_EnhancedPromptColumns.sql
Scripts/Migration_006_AiProcessingLog.sql
Scripts/Migration_007_SeedEnhancedPrompts.sql
Scripts/Migration_008_ProcessStoredProcedures.sql
```

### 2. Update Configuration

Add the new n8n webhook endpoints to `appsettings.json`:

```json
{
  "N8nSettings": {
    "ActivityGeneratorEndpoint": "webhook/process-activity-generator",
    "QualityAuditEndpoint": "webhook/document-quality-audit"
  }
}
```

### 3. Deploy n8n Workflows

Import the three new n8n workflow JSON files from `_Files/n8n/`:

- `_Files/n8n/Process Activity Generator.json` — Generates complete activity data from title + role
- `_Files/n8n/Flow Diagram Generator.json` — Generates Mermaid flow diagrams
- `_Files/n8n/Document Quality Audit.json` — Runs quality audit on full document

**To import**:
1. Open your n8n instance
2. Go to Workflows → Import from File
3. Select each JSON file above
4. Activate the workflows
5. Note the webhook URLs (should be `/webhook/process-activity-generator`, etc.)

### 4. Build and Run

```bash
cd DocumentAiGenerator
dotnet build
dotnet run
```

### 5. Verify

1. Navigate to the application in a browser
2. Start a new BRS document session
3. Fill in basic fields (project name, business need)
4. Navigate to the "Business Processes" section
5. Add a new process with a title
6. Verify the AI enhancement button works on the process title
7. Add an activity and trigger AI generation
8. Verify business rules, screen fields, and messages are generated

## Testing Instructions

### Full Cycle Integration Test (T098)

1. **Import a BRS document** (US5):
   ```bash
   curl -X POST http://localhost:5000/api/documents/import \
     -F "file=@/path/to/brs-document.docx" \
     -F "sessionId=test_import_001" \
     -F "extractProcesses=true" \
     -F "extractBusinessRules=true"
   ```

2. **Review imported content**:
   - Navigate to the session in the browser
   - Verify all sections are populated
   - Check that processes and activities were imported

3. **Enhance fields with AI** (US2, US4):
   - Click the AI enhance button on key fields (Business Need, Objectives)
   - Verify suggestions appear and can be accepted/rejected

4. **Add/Edit processes** (US3):
   - Add a new process via the Process Editor
   - Add activities with AI generation
   - Verify business rules, screen fields, and messages are created

5. **Run quality audit** (US6):
   ```bash
   curl -X POST http://localhost:5000/api/audit/{sessionId}
   ```
   - Monitor SignalR events for audit progress
   - Verify issues are categorized (Completeness, Consistency, Syntax)
   - Check overall score is calculated

6. **Export to DOCX** (US7):
   ```bash
   curl -X POST http://localhost:5000/api/documents/{sessionId}/export \
     -o exported-document.docx
   ```
   - Open the exported document
   - Verify all content is present with proper RTL formatting
   - Check Mermaid diagram code is included

### Concurrency Testing (T099)

1. Open multiple browser tabs with the same session
2. Edit the same field in both tabs simultaneously
3. Verify optimistic concurrency prevents data loss
4. Check AiProcessingLog for concurrent request handling

### Deployment Checklist

- [ ] Database migrations executed successfully
- [ ] n8n workflows imported and activated
- [ ] appsettings.json updated with correct endpoints
- [ ] Syncfusion license key configured
- [ ] SQL Server connection string verified
- [ ] All new endpoints tested via Postman/curl
- [ ] SignalR events verified in browser console
- [ ] DOCX import/export tested with sample documents
- [ ] Quality audit detection rate verified (>95% for planted issues)

## Troubleshooting

### Import Fails
- Check Syncfusion DocIO license key is valid
- Verify DOCX file is not corrupted
- Check Logs for parsing errors

### AI Enhancement Not Working
- Verify n8n webhook URLs are correct
- Check n8n workflows are activated
- Review AiProcessingLog for API errors

### Export Missing Content
- Verify all required fields have values
- Check ProcessRepository is loading activities correctly
- Review Syncfusion template path configuration

### Testing AI Integration

1. Ensure n8n is running and accessible at the configured BaseUrl
2. Use the `/api/ai/enhance-field` endpoint directly to test field enhancement
3. Use the `/api/ai/generate-activity` endpoint to test activity generation
4. Check AiProcessingLog table for request/response details

### Testing Process CRUD

1. Use the `/api/processes` REST endpoints to create/read/update/delete processes
2. Use the `/api/processes/{processId}/activities` endpoints for activity management
3. Verify cascade deletes work correctly (deleting a process removes all children)

## Key Files to Know

| Area | Files |
| ---- | ----- |
| Process models | Models/DocumentProcess.cs, Models/ProcessActivity.cs, Models/ActivityBusinessRule.cs, Models/ActivityScreenField.cs, Models/ActivitySystemMessage.cs |
| Process repository | Repositories/ProcessRepository.cs |
| Process service | Services/DocumentProcessService.cs |
| Process controller | Controllers/ProcessController.cs |
| AI orchestration | Services/AiOrchestrationService.cs |
| Context builder | Services/ContextBuilderService.cs (extended) |
| Prompt repository | Repositories/PromptRepository.cs (new) |
| Process editor UI | Views/Chat/Partials/_ProcessEditor.cshtml |
| Activity card UI | Views/Chat/Partials/_ActivityCard.cshtml |
| Process editor JS | wwwroot/js/process-editor.js |
| Mermaid renderer JS | wwwroot/js/mermaid-renderer.js |
| Field AI enhancement JS | wwwroot/js/field-ai.js |
| Import service | Services/BrsImportService.cs |
| Export service | Services/BrsExportService.cs |
| Audit service | Services/BrsQualityAuditService.cs |
| Migrations | Scripts/Migration_004-008_*.sql |

## Architecture Notes

- **Process data** is stored in dedicated relational tables (not JSON blobs) for queryability
- **AI prompts** are stored in SectionFields.EnhancedPrompt column, loaded at runtime — no hardcoded prompts in code
- **AI processing** reuses the existing BackgroundAiProcessor pattern with SemaphoreSlim(3) concurrency
- **SignalR** events for process operations are added to the existing ChatHub
- **CRUD operations** use REST endpoints; real-time AI notifications use SignalR
- **DOCX export** uses Syncfusion DocIO with the existing template + programmatic table insertion
- **DOCX import** uses Syncfusion DocIO parser with two-pass extraction (structure then content)
