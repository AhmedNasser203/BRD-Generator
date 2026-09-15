# Quickstart: Simplified BRS Builder

**Branch**: `005-simplify-brs-builder` | **Date**: 2026-04-08

## Prerequisites

- .NET 8.0 SDK
- SQL Server with `DynamicDocumentsAssistant10` database
- n8n running at `http://localhost:5678` with configured webhooks
- Reference BRS documents in `_Files/documents/` for template creation

## Development Setup

1. **Switch to feature branch**:
   ```bash
   git checkout 005-simplify-brs-builder
   ```

2. **Verify database** — existing migrations should already be applied:
   ```
   DocumentAiGenerator/Scripts/Migration_*.sql
   ```
   No new migrations are needed for this feature.

3. **Run the application**:
   ```bash
   cd DocumentAiGenerator
   dotnet run
   ```

4. **Verify n8n webhooks** — ensure these are active:
   - `POST /webhook/document-field-processor`
   - `POST /webhook/process-activity-generator`
   - `POST /webhook/flow-diagram-generator`

## Implementation Order

### Phase 1: Remove Brief Generation + Simplify Creation

**Goal**: User enters project name → wizard opens immediately.

1. Remove `BriefToDocumentService.cs`
2. Remove `GenerateFromBrief` from `ChatHub.cs` and `ChatController.cs`
3. Modify `StartSession` in `ChatHub.cs` to skip brief step
4. Remove brief-related UI code from `document-app.js`
5. Clean up `appsettings.json` (remove `BriefGeneratorEndpoint`)

**Test**: Create new BRS → wizard opens instantly with empty fields.

### Phase 2: Bootstrap 5 UI Overhaul

**Goal**: Professional light-only wizard using Bootstrap 5 components.

1. Add Bootstrap 5 CSS/JS references in `_Head.cshtml`
2. Remove `theme-toggle.js` and dark mode CSS
3. Rebuild wizard components using Bootstrap:
   - Sidebar → Bootstrap list-group + progress bars
   - Field forms → Bootstrap form controls
   - Tabs → Bootstrap nav-tabs
   - Cards → Bootstrap cards
   - Modals → Bootstrap modals
   - Buttons → Bootstrap btn variants
4. Update `_MainDocument.cshtml` with Bootstrap markup
5. Reduce `styles.css` to BRS-specific overrides only

**Test**: Wizard renders with clean, professional Bootstrap styling. No dark mode.

### Phase 3: Template-Based DOCX Generation

**Goal**: Generated documents match reference BRS formatting exactly.

1. Create master .docx template from reference documents
2. Place template in `DocumentAiGenerator/Templates/brs-template.docx`
3. Refactor `DocxGeneratorService.cs` to load and populate template
4. Implement section injection with proper heading styles
5. Implement table cloning from template styles
6. Test with full BRS data comparing to reference output

**Test**: Generated DOCX side-by-side with reference document shows matching formatting.

### Phase 4: Business Process Sub-Wizard

**Goal**: Guided nested wizard for Process → Activity → Rules → Fields.

1. Build process list UI with add/edit/delete/reorder
2. Build process detail form with AI enrichment
3. Build activity detail form with tabbed sub-sections
4. Connect to existing stored procedures and n8n endpoints
5. Add breadcrumb navigation

**Test**: Create process with activities, rules, screen fields — all AI-enriched.

### Phase 5: System Prompt Enhancement

**Goal**: Improve all field prompts for high-quality AI output.

1. Review each field's `EnhancedPrompt` content
2. Strengthen prompts with role definitions, output formats, examples
3. Add admin prompt viewing UI
4. Test AI enrichment quality for each field

**Test**: AI output requires minimal editing for all field types.

## Key Files to Modify

| File | Changes |
|------|---------|
| `Services/BriefToDocumentService.cs` | DELETE entirely |
| `Services/DocxGeneratorService.cs` | Refactor for template-based generation |
| `Controllers/ChatController.cs` | Remove brief endpoint, add prompt admin endpoints |
| `Hubs/ChatHub.cs` | Remove `GenerateFromBrief`, simplify `StartSession` |
| `Views/Chat/_Head.cshtml` | Add Bootstrap 5 CSS reference |
| `Views/Chat/_MainDocument.cshtml` | Rebuild with Bootstrap components |
| `Views/Chat/_Scripts.cshtml` | Add Bootstrap JS, remove theme-toggle |
| `wwwroot/css/styles.css` | Strip to BRS-specific overrides |
| `wwwroot/js/document-app.js` | Remove brief UI, update for Bootstrap |
| `wwwroot/js/theme-toggle.js` | DELETE entirely |
| `appsettings.json` | Remove BriefGeneratorEndpoint |

## Verification

After implementation, verify:
1. New BRS creation skips brief → wizard opens immediately
2. Each field can be submitted and AI-enriches independently
3. Business Processes section supports full hierarchy
4. Generated DOCX matches reference document formatting
5. UI is professional, light-only, Bootstrap 5
6. System prompts viewable by admin

## End-to-End Test Scenario

### Scenario: Create Complete BRS for "نظام تسجيل التطبيقات"

1. **Start Session**
   - Project Name: "نظام تسجيل التطبيقات في المنصة الموحدة"
   - Template: BRS
   - Expected: Wizard opens instantly

2. **Complete "الاحتياجات" Section**
   - BUSINESS_NEED: Enter "حاجة الجهة إلى أتمتة عملية التسجيل..."
   - Click AI Enhance → Accept enhanced version
   - OBJECTIVES: Enter 3-5 objectives → AI enhance
   - Expected: Section marked complete

3. **Complete "النطاق" Section**
   - DOCUMENT_SCOPE: Enter scope description
   - OUT_OF_SCOPE: List 3-4 exclusions
   - ASSUMPTIONS: List 4-5 assumptions
   - Expected: Section marked complete

4. **Add Business Process**
   - Navigate to "إجراءات العمل"
   - Add Process: "إجراء تقديم طلب التسجيل"
   - Add Activities:
     - ACT-001: "تقديم الطلب" (Applicant role)
     - ACT-002: "دراسة الطلب" (Reviewer role)
     - ACT-003: "إصدار الشهادة" (Approver role)
   - For each activity, add:
     - 2-3 business rules
     - 3-5 screen fields
     - 1-2 system messages
   - Generate flow diagram
   - Expected: Process shows complete with diagram

5. **Review & Generate**
   - Navigate to Review screen
   - Verify all sections show completion
   - Click section to navigate back (test navigation)
   - Click "إنهاء الوثيقة"
   - Download generated DOCX

6. **Validate DOCX**
   - Open in Word
   - Verify:
     - Cover page with project name, date, version
     - TOC with correct headings
     - RTL Arabic formatting preserved
     - Tables formatted correctly
     - Process activities rendered as cards
     - Flow diagram placeholder present

## Troubleshooting

### Issue: Brief screen still appears
**Solution**: Clear browser cache and reload. Verify T015 changes in document-app.js.

### Issue: AI enhancement not working
**Solution**: Check n8n webhook endpoint is running. Verify `/api/ai/enhance-field` returns 200.

### Issue: Process editor not visible
**Solution**: Verify process-editor.js and mermaid-renderer.js are loaded in _Scripts.cshtml.

### Issue: DOCX generation fails
**Solution**: Check Syncfusion license key in appsettings.json. Verify Templates folder exists.
