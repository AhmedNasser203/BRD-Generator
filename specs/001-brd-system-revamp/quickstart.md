# Quickstart: BRD System Production Revamp

**Branch**: `001-brd-system-revamp` | **Date**: 2026-03-20

## Prerequisites

- .NET 8.0 SDK
- SQL Server 2019+ or LocalDB
- n8n instance (local or remote)
- OpenRouter API key (for AI features)
- Visual Studio 2022+ or VS Code with C# Dev Kit

## Setup Steps

### 1. Database

The existing database `DynamicDocumentsAssistant10` will be extended. Run the migration script (to be created in tasks) that adds:

- New tables: `DocumentVersions`, `QualityScores`, `Organizations`, `KnowledgeEntries`, `AiProcessingQueue`, `DocumentTemplateProfiles`, `AiInteractionLogs`
- New columns on existing tables: `Sessions.CurrentVersion`, `Sessions.QualityScore`, `Sessions.OrganizationId`, `GeneratedDocuments.FileBytes`, `GeneratedDocuments.FileFormat`, etc.

```sql
-- Verify connection
sqlcmd -S . -d DynamicDocumentsAssistant10 -Q "SELECT COUNT(*) FROM Sessions"
```

### 2. NuGet Packages (New)

Add to `DocumentAiGenerator.csproj`:

```xml
<!-- Word document generation -->
<PackageReference Include="Syncfusion.DocIO.Net.Core" Version="*" />
<PackageReference Include="Syncfusion.DocIORenderer.Net.Core" Version="*" />

<!-- Testing (new) -->
<PackageReference Include="xunit" Version="*" />
<PackageReference Include="Moq" Version="*" />
```

Register Syncfusion community license in `Program.cs`:
```csharp
Syncfusion.Licensing.SyncfusionLicenseProvider.RegisterLicense("YOUR_COMMUNITY_LICENSE_KEY");
```

Get the free community license at: https://www.syncfusion.com/products/communitylicense

### 3. N8N Workflow Updates

The existing n8n workflow needs to be updated. Import the updated workflow JSON:

1. Open n8n at `http://localhost:5678`
2. Go to the "Document AI Generator" workflow
3. Import the updated workflow from `_Files/n8n/Document AI Generator.json`
4. Add a new workflow for the document review endpoint (`webhook/document-review`)
5. Add a new workflow for field suggestions (`webhook/field-suggestions`)
6. Configure OpenRouter credentials for new AI agent nodes (Claude Sonnet, Gemini Flash)

### 4. Configuration Updates

Add to `appsettings.json`:

```json
{
  "N8nSettings": {
    "DocumentReviewEndpoint": "webhook/document-review",
    "FieldSuggestionsEndpoint": "webhook/field-suggestions",
    "ReviewTimeoutMinutes": 5,
    "SuggestionTimeoutSeconds": 30
  },
  "DocxSettings": {
    "TemplatePath": "Templates/brd-template.docx",
    "DefaultIncludeToc": true,
    "DefaultIncludeHeaderFooter": true,
    "MaxGenerationTimeSeconds": 60
  },
  "QualitySettings": {
    "MinScoreForGeneration": 0,
    "WarnScoreThreshold": 85,
    "AutoReviewOnGenerate": true
  },
  "SyncfusionLicenseKey": "YOUR_COMMUNITY_LICENSE_KEY"
}
```

### 5. New Services Registration

The following services will be registered in `ServiceCollectionExtensions.cs`:

```csharp
// Document generation
services.AddScoped<IDocxGeneratorService, DocxGeneratorService>();
services.AddScoped<IPdfExportService, PdfExportService>();

// AI context & quality
services.AddScoped<IContextBuilderService, ContextBuilderService>();
services.AddScoped<IQualityAnalysisService, QualityAnalysisService>();

// Versioning & knowledge
services.AddScoped<IVersioningService, VersioningService>();
services.AddScoped<IKnowledgeBaseService, KnowledgeBaseService>();

// Repositories
services.AddScoped<QualityRepository>();
services.AddScoped<KnowledgeBaseRepository>();
services.AddScoped<VersionRepository>();
services.AddScoped<AiLogRepository>();
```

### 6. Word Template

Place the branded `.docx` template at `DocumentAiGenerator/Templates/brd-template.docx`. The template should contain:

- Cover page with placeholder content controls for: project name, date, version, author
- Style definitions: Heading 1-4, Body Text, Table Style, TOC Style
- Header with company name, footer with page numbers
- TOC placeholder (will be updated programmatically)
- At minimum, create a basic template in Word and save as `.docx`

### 7. Run

```bash
cd DocumentAiGenerator
dotnet restore
dotnet run
```

Application starts at `https://localhost:7004`

## Development Workflow

### Implementation order (by priority)

1. **P1 — DOCX generation** (`DocxGeneratorService`, `PdfExportService`)
   - Highest standalone impact — business analysts get professional output immediately
   - No dependency on other new features

2. **P1 — Context-aware AI** (`ContextBuilderService`, n8n workflow updates)
   - Core intelligence upgrade — makes AI significantly smarter
   - Requires n8n workflow changes alongside .NET code

3. **P2 — Versioning** (`VersioningService`, `DocumentVersions` table, version API endpoints)
   - Enables iterative refinement workflow
   - Depends on DOCX generation being in place

4. **P2 — Quality dashboard** (`QualityAnalysisService`, review webhook, quality API)
   - Key differentiator feature
   - Depends on context-aware AI for meaningful analysis

5. **P3 — Knowledge base** (`KnowledgeBaseService`, `Organizations` table, suggestions webhook)
   - Organizational stickiness feature
   - Can be developed independently but benefits from all other features being stable

### Testing strategy

- Unit tests: Service logic, context builder compression, quality score calculation
- Integration tests: N8n webhook round-trips, DOCX generation output validation
- Manual tests: Word document opens correctly in Microsoft Word, TOC is clickable, tables are formatted
