# مساعد الإيميلات - Email Assistant

مشروع مساعد إيميلات ذكي باستخدام .NET Core 8 وتكامل مع n8n لمعالجة الطلبات.

## المتطلبات

- .NET 8.0 SDK
- n8n مُثبت ويعمل على المنفذ 5678
- Visual Studio أو VS Code

## التثبيت والإعداد

### 1. إنشاء المشروع

```bash
mkdir EmailAssistant
cd EmailAssistant
dotnet new web
```

### 2. إضافة الحزم المطلوبة

```bash
dotnet add package Microsoft.AspNetCore.SignalR
dotnet add package Microsoft.Extensions.Http
dotnet add package Swashbuckle.AspNetCore
```

### 3. هيكل المشروع

```
EmailAssistant/
├── Controllers/
│   └── ChatController.cs
├── Hubs/
│   └── ChatHub.cs
├── Models/
│   └── ChatModels.cs
├── Services/
│   ├── ChatService.cs
│   ├── N8nService.cs
│   └── ChatCleanupService.cs
├── wwwroot/
│   └── chat.html
├── Program.cs
├── appsettings.json
└── EmailAssistant.csproj
```

### 4. إعداد n8n

1. تأكد من تشغيل n8n على `http://localhost:5678`
2. استورد workflow المرفق في n8n
3. تأكد من تفعيل webhook endpoint في n8n
4. حدّث الـ URL في `appsettings.json` إذا لزم الأمر

### 5. تشغيل التطبيق

```bash
dotnet run
```

التطبيق سيعمل على `https://localhost:5001` أو `http://localhost:5000`

## الاستخدام

### واجهة الشات

- اذهب إلى `https://localhost:5001` للوصول لواجهة الشات
- التطبيق سيعيد توجيهك تلقائياً إلى `/chat.html`

### API Endpoints

- `POST /api/chat/send` - إرسال رسالة جديدة
- `GET /api/chat/history/{sessionId}` - الحصول على تاريخ المحادثة
- `DELETE /api/chat/clear/{sessionId}` - مسح المحادثة
- `GET /api/chat/sessions` - الحصول على الجلسات النشطة
- `GET /api/chat/health` - فحص حالة التطبيق

### SignalR Hub

- Hub URL: `/chathub`
- Methods:
  - `SendMessage(sessionId, message, userId)`
  - `JoinSession(sessionId)`
  - `LeaveSession(sessionId)`
  - `ClearChat(sessionId)`

## إعداد n8n Workflow

### متطلبات الـ Workflow

يجب أن يحتوي workflow على:

1. **Webhook Trigger** يستقبل:
   ```json
   {
     "sessionId": "string",
     "userMessage": "string"
   }
   ```

2. **Response** يرسل:
   ```json
   {
     "output": "string"
   }
   ```

### مثال على Webhook URL

```
http://localhost:5678/webhook/email-assistant
```

## الإعدادات

### appsettings.json

```json
{
  "N8n": {
    "BaseUrl": "http://localhost:5678",
    "WorkflowEndpoint": "webhook/email-assistant",
    "TimeoutSeconds": 30
  },
  "Chat": {
    "MaxSessionAge": "24:00:00",
    "CleanupIntervalMinutes": 60,
    "MaxMessagesPerSession": 100
  }
}
```

## المميزات

### 🚀 المميزات الأساسية

- ✅ واجهة شات فورية باستخدام SignalR
- ✅ تكامل كامل مع n8n
- ✅ دعم اللغة العربية
- ✅ إدارة الجلسات والذاكرة
- ✅ تنظيف تلقائي للجلسات القديمة
- ✅ واجهة مستخدم متجاوبة
- ✅ مؤشرات الحالة والاتصال

### 🎨 المميزات المتقدمة

- ✅ رسائل متحركة
- ✅ مؤشر الكتابة
- ✅ تاريخ المحادثات
- ✅ إعادة الاتصال التلقائي
- ✅ معالجة الأخطاء
- ✅ API للتكامل الخارجي

## استكشاف الأخطاء

### مشاكل شائعة

1. **خطأ الاتصال بـ n8n**
   - تأكد من تشغيل n8n
   - تحقق من URL في الإعدادات
   - تأكد من تفعيل webhook

2. **مشاكل SignalR**
   - تحقق من console في المتصفح
   - تأكد من إعدادات CORS

3. **مشاكل الذاكرة**
   - الجلسات تُحفظ في الذاكرة
   - ستضيع عند إعادة تشغيل التطبيق

## التطوير والتوسيع

### إضافة مميزات جديدة

1. **قاعدة بيانات دائمة**
   - أضف Entity Framework
   - احفظ الجلسات والرسائل

2. **مصادقة المستخدمين**
   - أضف ASP.NET Identity
   - اربط الجلسات بالمستخدمين

3. **إشعارات**
   - أضف push notifications
   - إشعارات البريد الإلكتروني

### مثال على إضافة endpoint جديد

```csharp
[HttpGet("stats")]
public IActionResult GetStats()
{
    return Ok(new {
        totalSessions = _chatService.GetActiveSessionCount(),
        timestamp = DateTime.UtcNow
    });
}
```

## الأمان

- 🔒 تأكد من إعداد HTTPS في الإنتاج
- 🔒 أضف rate limiting
- 🔒 اعتمد مصادقة للمستخدمين
- 🔒 قم بتشفير البيانات الحساسة

## الدعم

للدعم والمساعدة:
- راجع الـ logs في console
- تحقق من n8n logs
- استخدم developer tools في المتصفح