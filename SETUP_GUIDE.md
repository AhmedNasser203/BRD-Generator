# Document AI Generator - Complete Setup & Running Guide

This guide will take you from zero to a fully running application, step-by-step.

---

## Table of Contents

1. [Prerequisites](#1-prerequisites)
2. [Step 1: Install SQL Server](#2-step-1-install-sql-server)
3. [Step 2: Create the Database](#3-step-2-create-the-database)
4. [Step 3: Install Node.js and N8N](#4-step-3-install-nodejs-and-n8n)
5. [Step 4: Import the N8N Workflow](#5-step-4-import-the-n8n-workflow)
6. [Step 5: Configure AI API Keys in N8N](#6-step-5-configure-ai-api-keys-in-n8n)
7. [Step 6: Configure the .NET Application](#7-step-6-configure-the-net-application)
8. [Step 7: Build and Run the Application](#8-step-7-build-and-run-the-application)
9. [Step 8: Create Your First User Account](#9-step-8-create-your-first-user-account)
10. [Step 9: Test the Full Flow](#10-step-9-test-the-full-flow)
11. [Troubleshooting](#11-troubleshooting)
12. [Configuration Reference](#12-configuration-reference)

---

## 1. Prerequisites

Make sure you have these installed on your machine:

| Software | Version | Download Link | Purpose |
|----------|---------|--------------|---------|
| **.NET 8.0 SDK** | 8.0 or later | https://dotnet.microsoft.com/download/dotnet/8.0 | Run the .NET application |
| **SQL Server** | 2019 or later (or LocalDB) | https://www.microsoft.com/en-us/sql-server/sql-server-downloads | Database |
| **SQL Server Management Studio (SSMS)** | Latest | https://learn.microsoft.com/en-us/ssms/download-sql-server-management-studio-ssms | Manage DB |
| **Node.js** | 18 or later | https://nodejs.org/ | Required for N8N |
| **Visual Studio 2022** or **VS Code** | Latest | https://visualstudio.microsoft.com/ | Code editor |
| **Git** | Latest | https://git-scm.com/ | Clone repository |

### Verify installations

Open a terminal and run:

```bash
# Check .NET
dotnet --version
# Expected: 8.0.x or higher

# Check Node.js
node --version
# Expected: v18.x or higher

# Check npm
npm --version
# Expected: 9.x or higher

# Check SQL Server (Windows)
sqlcmd -S . -Q "SELECT @@VERSION"
# Expected: Shows SQL Server version info
```

---

## 2. Step 1: Install SQL Server

### Option A: SQL Server Developer Edition (Recommended)

1. Download **SQL Server 2022 Developer** (free) from Microsoft
2. Run the installer, choose "Basic" installation
3. Note the **server name** (usually `.` or `localhost` or `.\SQLEXPRESS`)
4. Install **SSMS** for database management

### Option B: SQL Server LocalDB (Lightweight)

If you don't want to install full SQL Server:

```bash
# Install via Visual Studio Installer (Workload: ASP.NET and web development)
# Or install standalone:
sqllocaldb create ProjectsV13
sqllocaldb start ProjectsV13
```

If using LocalDB, your connection string will be:
```
Server=(localdb)\ProjectsV13;Database=DynamicDocumentsAssistant10;Trusted_Connection=true;
```

---

## 3. Step 2: Create the Database

### 3.1 Open the SQL Script

The database creation script is located at:
```
_Files/db/DynamicDocumentsAssistant10.sql
```

This script (3,099 lines) creates:
- The database itself
- 9 tables (Templates, Sections, Fields, DynamicFields, Users, Sessions, GeneratedDocuments, GeneratedSections, GeneratedFields)
- 4 views
- 2 functions
- Stored procedures
- Seed data (6 document templates with 30+ sections and 90+ fields)

### 3.2 Execute the Script

**Using SSMS:**

1. Open **SQL Server Management Studio**
2. Connect to your SQL Server instance (Server name: `.` or `localhost` or `.\SQLEXPRESS`)
3. Click **File > Open > File** and navigate to `_Files/db/DynamicDocumentsAssistant10.sql`
4. **IMPORTANT:** Before executing, check the top of the script. If it starts with `CREATE DATABASE`, make sure the name matches `DynamicDocumentsAssistant10`
5. Click **Execute** (or press F5)
6. Wait for "Commands completed successfully"

**Using command line:**

```bash
# For default SQL Server instance
sqlcmd -S . -i "_Files/db/DynamicDocumentsAssistant10.sql"

# For SQL Server Express
sqlcmd -S .\SQLEXPRESS -i "_Files/db/DynamicDocumentsAssistant10.sql"

# For LocalDB
sqlcmd -S "(localdb)\ProjectsV13" -i "_Files/db/DynamicDocumentsAssistant10.sql"
```

### 3.3 Verify the Database

After execution, verify in SSMS:

1. Expand **Databases** in Object Explorer
2. You should see **DynamicDocumentsAssistant10**
3. Expand **Tables** - you should see:
   - dbo.Templates (6 rows - BRS, SRS, SDD, API, User Guide, Test Plan)
   - dbo.Sections (~30 rows)
   - dbo.Fields (90+ rows)
   - dbo.DynamicFields (empty - created at runtime)
   - dbo.Users (empty - created on registration)
   - dbo.Sessions (empty - created when users start documents)
   - dbo.GeneratedDocuments (empty)
   - dbo.GeneratedSections (empty)
   - dbo.GeneratedFields (empty)

Quick verification queries:

```sql
USE DynamicDocumentsAssistant10;

-- Check templates were seeded
SELECT Id, Code, DisplayName, IsActive FROM Templates;

-- Check sections exist
SELECT COUNT(*) AS SectionCount FROM Sections;

-- Check fields exist
SELECT COUNT(*) AS FieldCount FROM Fields;
```

---

## 4. Step 3: Install Node.js and N8N

N8N is the workflow automation tool that connects to AI models (OpenAI/Gemini) to enhance document content.

### 4.1 Install N8N globally

```bash
npm install -g n8n
```

### 4.2 Start N8N

Open a **new terminal** (keep it running throughout development):

```bash
# Set required environment variables (Windows CMD)
set NODE_FUNCTION_ALLOW_EXTERNAL=*
set NODE_TLS_REJECT_UNAUTHORIZED=0
set N8N_USER_MANAGEMENT_DISABLED=true

# Start N8N
n8n start
```

**For PowerShell:**
```powershell
$env:NODE_FUNCTION_ALLOW_EXTERNAL="*"
$env:NODE_TLS_REJECT_UNAUTHORIZED="0"
$env:N8N_USER_MANAGEMENT_DISABLED="true"
n8n start
```

**For bash (Git Bash):**
```bash
export NODE_FUNCTION_ALLOW_EXTERNAL=*
export NODE_TLS_REJECT_UNAUTHORIZED=0
export N8N_USER_MANAGEMENT_DISABLED=true
n8n start
```

### 4.3 Verify N8N is running

1. Open your browser and go to: **http://localhost:5678**
2. You should see the N8N interface
3. If this is your first time, you may need to create an N8N account (local only)

### Environment Variables Explained

| Variable | Value | Why |
|----------|-------|-----|
| `NODE_FUNCTION_ALLOW_EXTERNAL` | `*` | Allows N8N code nodes to use external npm packages |
| `NODE_TLS_REJECT_UNAUTHORIZED` | `0` | Skips SSL certificate verification (dev only) |
| `N8N_USER_MANAGEMENT_DISABLED` | `true` | Disables N8N login requirement for simplicity |

---

## 5. Step 4: Import the N8N Workflow

### 5.1 Import the workflow file

1. Open N8N in browser: **http://localhost:5678**
2. Click on the **menu icon** (three lines or your avatar)
3. Go to **Settings** or click **Import from File**
4. Navigate to: `_Files/n8n/Document AI Generator.json`
5. Click **Import**

### 5.2 Verify the workflow

After import, you should see a workflow called **"Document AI Generator"** with these nodes:

```
Webhook Start -> Data Analyzer -> Processing Router -> AI Analysis Assistant -> Response Merger -> Webhook Response
                                                    -> Simple Text Processor -> Response Merger
```

The workflow has 8-9 nodes total:
1. **Webhook Start** - Receives requests from the .NET app
2. **Data Analyzer** - Parses incoming data
3. **Processing Router** - Routes to AI or Simple path
4. **AI Analysis Assistant** - LangChain agent for AI processing
5. **OpenAI Chat Model** - GPT-4o
6. **OpenRouter Chat Model** - Google Gemini 2.5 Pro
7. **Simple Text Processor** - Basic text formatting
8. **Response Merger** - Combines results
9. **Webhook Response** - Sends response back

### 5.3 Activate the workflow

1. Open the imported workflow
2. Click the **toggle switch** in the top-right to activate it (should turn green/on)
3. The webhook URL will be: `http://localhost:5678/webhook/document-field-processor`

---

## 6. Step 5: Configure AI API Keys in N8N

The N8N workflow uses AI models to enhance document content. You need to set up at least ONE of these:

### Option A: OpenAI API Key (Recommended)

1. Go to https://platform.openai.com/api-keys
2. Create a new API key
3. In N8N, open the **"Document AI Generator"** workflow
4. Click on the **"OpenAI Chat Model"** node
5. Click **"Create New Credential"** (or edit existing)
6. Enter your OpenAI API key
7. Save

### Option B: OpenRouter API Key (Alternative - accesses multiple models)

1. Go to https://openrouter.ai/keys
2. Create a new API key
3. In N8N, click on the **"OpenRouter Chat Model"** node
4. Click **"Create New Credential"**
5. Enter your OpenRouter API key
6. Save

### Option C: No AI (Simple Mode Only)

If you don't have AI keys, the system will still work but:
- Fields with `DataProcessingTypeId = 2` (AI) will fail
- Fields with `DataProcessingTypeId = 1` (Simple) will work fine
- You can change all fields to Simple mode in the database:

```sql
UPDATE Fields SET DataProcessingTypeId = 1;
```

### Verify AI connection

1. In N8N, open the workflow
2. Click on the **"AI Analysis Assistant"** node
3. Click **"Test step"** or **"Execute Node"**
4. If the AI responds, your key is configured correctly

---

## 7. Step 6: Configure the .NET Application

### 7.1 Update the Connection String

Open `DocumentAiGenerator/appsettings.json` and update the connection string to match your SQL Server:

```json
{
  "ConnectionStrings": {
    "DynamicDocumentsAssistant": "Server=.;Database=DynamicDocumentsAssistant10;Trusted_Connection=true;MultipleActiveResultSets=true;TrustServerCertificate=True;"
  }
}
```

**Common connection string variations:**

```
# Default SQL Server instance
Server=.;Database=DynamicDocumentsAssistant10;Trusted_Connection=true;MultipleActiveResultSets=true;TrustServerCertificate=True;

# SQL Server Express
Server=.\SQLEXPRESS;Database=DynamicDocumentsAssistant10;Trusted_Connection=true;MultipleActiveResultSets=true;TrustServerCertificate=True;

# LocalDB
Server=(localdb)\ProjectsV13;Database=DynamicDocumentsAssistant10;Trusted_Connection=true;MultipleActiveResultSets=true;TrustServerCertificate=True;

# SQL Server with username/password
Server=.;Database=DynamicDocumentsAssistant10;User Id=sa;Password=YourPassword;MultipleActiveResultSets=true;TrustServerCertificate=True;
```

### 7.2 Verify N8N Settings

Make sure the N8N settings in `appsettings.json` match your N8N setup:

```json
{
  "N8nSettings": {
    "BaseUrl": "http://localhost:5678",
    "DocumentFieldProcessorEndpoint": "webhook/document-field-processor",
    "DocumentCompleteGeneratorEndpoint": "webhook/document-complete-generator",
    "ApiKey": "",
    "TimeoutMinutes": 10,
    "EnableRetry": true,
    "MaxRetryAttempts": 3,
    "RetryDelaySeconds": 5
  }
}
```

The key settings:
- `BaseUrl`: Where N8N is running (default: `http://localhost:5678`)
- `DocumentFieldProcessorEndpoint`: Must match the webhook path in N8N workflow (`webhook/document-field-processor`)
- `ApiKey`: Leave empty unless you configured N8N with API key authentication

### 7.3 Verify Encryption Key

The `EncryptionKey` in `appsettings.json` is used for password encryption. The default key is already set:

```json
{
  "EncryptionKey": "Zepghiclj3zn7EG8Unj0KxEJo4WmRTJ0"
}
```

For production, change this to a new random 32+ character string. All passwords are encrypted with this key, so changing it later will invalidate existing passwords.

---

## 8. Step 7: Build and Run the Application

### 8.1 Restore NuGet packages

```bash
cd DocumentAiGenerator
dotnet restore
```

### 8.2 Build the project

```bash
dotnet build
```

Expected output: `Build succeeded. 0 Warning(s) 0 Error(s)`

If you get build errors, common fixes:

```bash
# If package versions conflict, try:
dotnet nuget locals all --clear
dotnet restore

# If .NET 8 is not found:
dotnet --list-sdks
# Install .NET 8 SDK if missing
```

### 8.3 Run the application

```bash
dotnet run --project DocumentAiGenerator
```

Or from within the project directory:

```bash
cd DocumentAiGenerator
dotnet run
```

Expected output:
```
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: https://localhost:7xxx
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://localhost:5xxx
```

### 8.4 Alternative: Run from Visual Studio

1. Open `DocumentAiGenerator3.sln` in Visual Studio 2022
2. Press **F5** (Debug) or **Ctrl+F5** (Run without debugging)
3. The browser will open automatically

### 8.5 Open in browser

Navigate to: **https://localhost:7xxx** (the port shown in console output)

You should be redirected to the **Login** page.

---

## 9. Step 8: Create Your First User Account

1. On the Login page, click **"Register"** (or go to `/Auth/Register`)
2. Fill in:
   - **Arabic Name**: Your name in Arabic (e.g., "محمد أحمد")
   - **English Name**: Your name in English (e.g., "Mohammed Ahmed")
   - **Email**: Your email (e.g., "admin@test.com")
   - **Password**: At least 6 characters
   - **Confirm Password**: Same password
3. Click **Register**
4. You'll be redirected to Login
5. Login with your email and password

**Or create a user via SQL:**

```sql
-- Note: You need to encrypt the password using the AES key from appsettings.json
-- For testing, you can insert directly and use the app's registration instead
INSERT INTO Users (Id, Email, Password, ArabicName, EnglishName, IsActive, CreatedAt)
VALUES (NEWID(), 'admin@test.com', 'ENCRYPTED_PASSWORD_HERE', N'مدير النظام', 'System Admin', 1, GETUTCDATE());
```

---

## 10. Step 9: Test the Full Flow

### Prerequisites Check

Before testing, make sure ALL THREE services are running:

| Service | URL | Status |
|---------|-----|--------|
| .NET App | https://localhost:7xxx | Running in terminal |
| N8N | http://localhost:5678 | Running in separate terminal |
| SQL Server | localhost or . | Running as Windows service |

### Test Flow

1. **Login** with your registered account
2. You should see the **Document Generator** page with:
   - Templates in the left sidebar
   - Welcome message in the center
3. **Click a template** (e.g., "Business Requirements - BRS")
4. **Check the sections** you want to include (required ones are pre-checked)
5. **Enter a project name** (e.g., "HR Management System")
6. **Click "Start"**
7. The first field will appear (e.g., "Project Name")
8. **Type your answer** and click **Submit**
9. Watch the **progress bar** update
10. Continue answering fields until all are done
11. Click **"Generate Document"**
12. **Preview** the generated Markdown document
13. Click **"Download"** to save the file

### Expected Behavior

- Each field submission takes 2-10 seconds (faster for Simple fields, slower for AI fields)
- The progress bar updates in real-time
- AI-enhanced fields will have professionally written content
- The final document will be a well-structured Markdown file

---

## 11. Troubleshooting

### Problem: "Connection refused" when starting the app

**Cause:** SQL Server is not running or connection string is wrong.

**Fix:**
1. Open **Services** (Windows+R -> services.msc)
2. Find "SQL Server (MSSQLSERVER)" or "SQL Server (SQLEXPRESS)"
3. Make sure it's **Running**. If not, right-click -> Start
4. Verify your connection string in `appsettings.json`

### Problem: "Database not found" error

**Cause:** The SQL script hasn't been executed.

**Fix:**
1. Open SSMS and connect to your SQL Server
2. Execute `_Files/db/DynamicDocumentsAssistant10.sql`
3. Verify the database exists

### Problem: N8N webhook returns error or timeout

**Cause:** N8N is not running, workflow not activated, or AI API key not set.

**Fix:**
1. Check N8N is running: http://localhost:5678
2. Open the "Document AI Generator" workflow
3. Make sure the toggle is ON (activated)
4. Check the AI model credentials are configured
5. Check the webhook URL matches `appsettings.json`

### Problem: "401 Unauthorized" on the main page

**Cause:** Not logged in or cookie expired.

**Fix:**
1. Go to `/Auth/Login`
2. Login with your credentials
3. If you forgot your password, register a new account

### Problem: Fields not processing (stuck on loading)

**Cause:** N8N connection issue or AI API quota exceeded.

**Fix:**
1. Check N8N terminal for errors
2. Check OpenAI/OpenRouter account for API quota
3. Try setting fields to Simple mode:
   ```sql
   UPDATE Fields SET DataProcessingTypeId = 1 WHERE DataProcessingTypeId = 2;
   ```

### Problem: SignalR connection fails

**Cause:** HTTPS certificate issues in development.

**Fix:**
1. Trust the development certificate:
   ```bash
   dotnet dev-certs https --trust
   ```
2. Or use HTTP instead of HTTPS (update `launchSettings.json`)

### Problem: Build errors with package versions

**Fix:**
```bash
dotnet nuget locals all --clear
dotnet restore
dotnet build
```

### Problem: "Encryption key must be at least 32 characters"

**Cause:** The `EncryptionKey` in `appsettings.json` is too short.

**Fix:** Make sure `EncryptionKey` has at least 32 characters.

---

## 12. Configuration Reference

### appsettings.json - Complete Settings Reference

```
ConnectionStrings
  DynamicDocumentsAssistant    SQL Server connection string

N8nSettings
  BaseUrl                      N8N server URL (default: http://localhost:5678)
  DocumentFieldProcessorEndpoint   Webhook path for field processing
  DocumentCompleteGeneratorEndpoint  Webhook path for full document generation
  ApiKey                       N8N API key (empty if not using auth)
  TimeoutMinutes               HTTP timeout for N8N calls (default: 10)
  EnableRetry                  Enable automatic retry on failure (default: true)
  MaxRetryAttempts             Max retry count (default: 3)
  RetryDelaySeconds            Delay between retries (default: 5)

EncryptionKey                  AES-256 key for password encryption (32+ chars)

DocumentSettings
  MaxDocumentSize              Max document size in bytes (default: 10MB)
  AllowedFormats               Supported output formats
  DefaultFormat                Default output format (markdown)
  EnableCaching                Enable in-memory caching
  MaxSessionsPerUser           Max concurrent sessions per user (default: 50)
  SessionTimeoutHours          Session expiry time (default: 48)

DocumentGeneration
  DefaultLanguage              Default document language (ar = Arabic)
  SupportedLanguages           Available languages [ar, en]
  SectionProcessingTimeout     Timeout per section in seconds
  MaxConcurrentSessions        Max simultaneous sessions

Features                       Feature flags (all true by default)
  EnableMultipleSections       Allow selecting multiple sections
  EnableFieldValidation        Validate field inputs
  EnableContentGeneration      Enable document generation
  EnableDocumentPreview        Enable preview before download
  EnableBookmarks              Enable bookmark feature
  EnableSessionHistory         Show session history in sidebar
  EnableRealTimeProgress       Show real-time progress updates

Authentication
  ExpireTimeSpanHours          Cookie duration (default: 8 hours)
  SlidingExpiration             Extend on activity (default: true)
```

### Ports Used

| Service | Default Port | Protocol |
|---------|-------------|----------|
| .NET App (HTTPS) | 7xxx (dynamic) | HTTPS |
| .NET App (HTTP) | 5xxx (dynamic) | HTTP |
| N8N | 5678 | HTTP |
| SQL Server | 1433 | TCP |
| SignalR Hub | Same as .NET app | WebSocket |

### Launch Settings

You can customize the ports in `DocumentAiGenerator/Properties/launchSettings.json`.

---

## Quick Start Checklist

```
[ ] 1. SQL Server installed and running
[ ] 2. Database created (run DynamicDocumentsAssistant10.sql)
[ ] 3. Verified: Templates table has 6 rows
[ ] 4. Node.js 18+ installed
[ ] 5. N8N installed (npm install -g n8n)
[ ] 6. N8N started with environment variables
[ ] 7. N8N workflow imported (Document AI Generator.json)
[ ] 8. N8N workflow ACTIVATED (toggle ON)
[ ] 9. AI API key configured in N8N (OpenAI or OpenRouter)
[ ] 10. Connection string updated in appsettings.json
[ ] 11. dotnet restore + dotnet build succeeds
[ ] 12. dotnet run starts without errors
[ ] 13. User registered at /Auth/Register
[ ] 14. Login works
[ ] 15. Templates appear in sidebar
[ ] 16. Can start a document session
[ ] 17. Fields process successfully
[ ] 18. Document generates and can be downloaded
```
