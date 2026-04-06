# دليل تشغيل وإعداد نظام الوثائق الديناميكية

## 📋 المتطلبات المسبقة

### متطلبات النظام
- **NET 8.0 SDK** أو أحدث
- **SQL Server 2019** أو أحدث (أو SQL Server LocalDB للتطوير)
- **Node.js 18+** (لتشغيل N8N)
- **Visual Studio 2022** أو **VS Code**

### الخدمات الخارجية
- **N8N Workflow Automation** 
- **OpenAI API** (للذكاء الاصطناعي)
- **SMTP Server** (للإشعارات - اختياري)

## 🚀 خطوات الإعداد

### 1. إعداد قاعدة البيانات

```sql
-- إنشاء قاعدة البيانات
CREATE DATABASE DynamicDocumentsAssistant;

-- تشغيل الـ Migration المرفق
-- استخدم الملف: DynamicDocumentsAssistant.sql
```

### 2. إعداد المشروع

```bash
# استنساخ المشروع
git clone [your-repo-url]
cd MultiAiAgentsApp

# استعادة الحزم
dotnet restore

# بناء المشروع
dotnet build
```

### 3. إعداد الإعدادات

قم بتحديث `appsettings.json`:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=(localdb)\\mssqllocaldb;Database=DynamicDocumentsAssistant;Trusted_Connection=true;MultipleActiveResultSets=true"
  },
  "N8nSettings": {
    "BaseUrl": "http://localhost:5678",
    "DocumentGeneratorEndpoint": "webhook/document-generator",
    "ApiKey": "",
    "TimeoutMinutes": 5,
    "EnableRetry": true,
    "MaxRetryAttempts": 3
  },
  "DocumentSettings": {
    "MaxDocumentSize": 5242880,
    "AllowedFormats": ["markdown", "html", "docx"],
    "DefaultFormat": "markdown",
    "EnableCaching": true,
    "CacheDurationMinutes": 30,
    "MaxSessionsPerUser": 10,
    "SessionTimeoutHours": 24
  },
  "OpenAI": {
    "ApiKey": "your-openai-api-key-here",
    "Model": "gpt-3.5-turbo",
    "MaxTokens": 4000,
    "Temperature": 0.3
  },
  "Authentication": {
    "Authority": "your-auth-authority",
    "ClientId": "your-client-id",
    "ClientSecret": "your-client-secret"
  },
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning",
      "MultiAiAgentsApp.Services": "Information"
    }
  }
}
```

### 4. إعداد N8N

```bash
# تثبيت N8N
npm install -g n8n

# تشغيل N8N
n8n start

# أو باستخدام Docker
docker run -it --rm \
  --name n8n \
  -p 5678:5678 \
  -v ~/.n8n:/home/node/.n8n \
  n8nio/n8n
```

#### إستيراد Workflow في N8N
1. افتح N8N في المتصفح: `http://localhost:5678`
2. اذهب إلى **Settings** > **Import from URL or File**
3. استورد الـ workflow المرفق: `n8n_workflow_example.json`
4. قم بتحديث **OpenAI API Key** في عقد الذكاء الاصطناعي
4. قم بتحديث **OpenAI API Key** في عقد الذكاء الاصطناعي
5. احفظ وقم بتنشيط الـ workflow


### 5. تشغيل التطبيق

```bash
# تشغيل في وضع التطوير
dotnet run --project MultiAiAgentsApp

# أو
dotnet watch run
```

