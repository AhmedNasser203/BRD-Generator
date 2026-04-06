# شرح مبسط للكود وال Flow

---

## 1. الصورة الكاملة

```
المستخدم (Browser)
     ↓
ASP.NET App (localhost:5277)
     ↓
N8n Workflow (localhost:5678)
     ↓
OpenRouter AI (Gemini 2.5 Pro)
     ↓
SQL Server Database
```

---

## 2. Controllers — إيه دور كل واحد؟

### AuthController
**المسار:** `/Auth/Login` — `/Auth/Register` — `/Auth/ChangePassword`

- بيعمل Login/Logout للمستخدم
- بيشفر الباسورد بـ AES قبل ما يحطها في الـ DB
- بعد اللوجين بيعمل Cookie للمستخدم يفضل معاه 8 ساعات

---

### DocumentsController
**المسار:** `/api/Documents/...`

ده أهم كونترولر في التطبيق. بيتحكم في كل حاجة من بداية اختيار التمبلت لحد توليد الوثيقة.

| Endpoint | الوظيفة |
|----------|---------|
| `GET /api/Documents/types` | جيب قايمة الـ Templates الموجودة |
| `GET /api/Documents/types/{id}/sections` | جيب الـ Sections بتاعة تمبلت معين |
| `POST /api/Documents/sessions` | ابدأ جلسة جديدة لإنشاء وثيقة |
| `POST /api/Documents/sessions/process-field` | المستخدم بيدخل قيمة حقل → احفظه |
| `GET /api/Documents/sessions/{id}/progress` | جيب التقدم الحالي في الجلسة |
| `POST /api/Documents/sessions/{id}/generate` | ابعت كل الحقول لـ N8n وولّد الوثيقة |
| `GET /api/Documents/{id}/download` | حمّل الوثيقة |
| `GET /api/Documents/sessions` | جيب جلسات المستخدم السابقة |

---

### ChatController
**المسار:** `/Chat/...`

- بيعمل نفس وظيفة DocumentsController بس بواجهة Chat (محادثة)
- بيستخدم SignalR عشان يبعت تحديثات realtime للمستخدم
- مرتبط بـ `ChatHub.cs`

---

## 3. الـ Flow خطوة بخطوة

### المرحلة الأولى — اختيار التمبلت
```
User يفتح الصفحة
    → Browser يطلب: GET /api/Documents/types
    → DocumentsController يجيب التمبلتات من DB
    → User يختار Template + Sections
```

### المرحلة الثانية — إنشاء الجلسة
```
User يضغط "ابدأ"
    → POST /api/Documents/sessions
       { templateId: 9, projectName: "...", selectedSectionIds: [21,22,23] }

    → DocumentsController
        → ChatService
            → DynamicSessionManager.StartSessionAsync()
                1. بيتحقق البيانات
                2. بيحسب TotalSteps (عدد الحقول الكلي)
                3. بيحدد أول حقل المستخدم هيبدأ بيه
                4. بيحفظ Session في جدول Sessions
                5. بيحفظ GeneratedDocument في جدول GeneratedDocuments

    → الرسبونس: Session object فيه sessionId + أول حقل المطلوب
```

### المرحلة الثالثة — ملء الحقول (بيتكرر لكل حقل)
```
User يدخل قيمة الحقل ويضغط "التالي"
    → POST /api/Documents/sessions/process-field
       { sessionId: "...", fieldId: 21, fieldValue: "نظام إدارة المستندات" }

    → DocumentsController
        → ChatService
            → DynamicSessionManager.ProcessFieldAsync()
                1. يجيب الـ Session من DB
                2. يجيب تعريف الحقل (Prompt، ValidationRules)
                3. يتحقق من القيمة (minLength/maxLength)
                4. يحفظ الحقل في جدول GeneratedFields
                5. يحدد الحقل التالي

    → الرسبونس: SessionProgressDto فيه currentField التالي + % progress
```

### المرحلة الرابعة — توليد الوثيقة (الأهم)
```
User يضغط "ولّد الوثيقة" بعد ما يخلص كل الحقول
    → POST /api/Documents/sessions/{sessionId}/generate

    → DocumentsController
        → ChatService
            → GeneratedDocumentService.ProcessAndEnhanceDocumentFieldsAsync()

                1. يجيب كل الحقول المحفوظة للجلسة من DB

                2. لكل حقل → يبعته لـ N8n:
                   POST http://localhost:5678/webhook/document-field-processor
                   {
                     sessionId, displayName, fieldValue,
                     prompt: "أنت محلل أعمال...",
                     dataProcessingTypeId: 2
                   }

                3. N8n يرجع القيمة المحسّنة بالـ AI

                4. يحفظ القيمة المحسّنة في عمود AiEnhancedValue

                5. بعد ما يخلص كل الحقول يجمّعهم:
                   **اسم الحقل:**
                   القيمة المحسّنة

                6. يحفظ الـ Content النهائي في GeneratedDocuments

    → الرسبونس: GeneratedDocument object
```

---

## 4. الـ Services — دور كل واحد

| Service | الدور |
|---------|-------|
| `ChatService` | واجهة وسيطة بس — بيستقبل الطلبات ويحولها للـ Manager |
| `DynamicSessionManager` | المدير الأساسي للجلسة — تتبع التقدم والحقول والترتيب |
| `GeneratedDocumentService` | بيتحكم في الوثيقة النهائية — تجميع الحقول وتحسينها |
| `DynamicDocumentGenerator` | بيتكلم مع N8n لكل حقل على حدة |
| `N8nService` | بيبعت HTTP requests لـ N8n webhooks |
| `DynamicTemplateService` | بيجيب Templates وSections وFields من DB |
| `EncryptionService` | تشفير وفك تشفير الباسورد بـ AES |

---

## 5. الـ N8n Workflow — كل Node بتعمل إيه

### Webhook 1: document-field-processor
**بيستقبل الطلب من التطبيق — نقطة الدخول**

```json
{
  "sessionId": "abc-123",
  "displayName": "اسم المشروع",
  "fieldValue": "نظام إدارة المستندات",
  "prompt": "أنت محلل أعمال... قم بمعالجة هذا الحقل",
  "dataProcessingTypeId": 2
}
```

---

### Node: Data Analyzer (Code)
**بيقرأ البيانات الواردة ويجهزها للـ Nodes التالية**

```javascript
const requestData = $json.body;
// بيستخرج: sessionId, displayName, fieldValue, prompt, processingType
// processingType: 2 = AI  |  1 = Simple
```

---

### Node: Processing Router (IF)
**بيقرر المسار — AI ولا Simple؟**

```
if processingType == 2
    → اتجه لـ "AI Analysis Assistant"    (الحقول اللي تحتاج ذكاء اصطناعي)
else
    → اتجه لـ "Simple Text Processor"    (الحقول البسيطة)
```

---

### Node: AI Analysis Assistant (LangChain Agent)
**بيبعت الحقل لـ Gemini AI ويطلب منه يعالجه**

```
Input:
  text          = fieldValue   (اللي المستخدم كتبه)
  systemMessage = prompt       (التعليمات من DB)

Output:
  output = النص المحسّن من Gemini
```

> الـ Prompt موجود في DB في جدول Fields عمود Prompt
> مثال: "أنت محلل أعمال محترف، قم بإنشاء جدول التعديلات بالتنسيق التالي..."

---

### Node: OpenRouter Chat Model
**المودل اللي بيشغّل الـ AI**

- مرتبط بـ AI Analysis Assistant
- بيستخدم google/gemini-2.5-pro عن طريق OpenRouter
- لو عايز تغيّر المودل: افتح الـ Node وغيّر في حقل Model

---

### Node: Simple Text Processor (Code)
**للحقول اللي مش محتاجة AI — processingType = 1**

```javascript
output = fieldValue.trim()
// بيرجع النص كما هو بدون معالجة AI
```

---

### Node: Response Merger (Code)
**بيجمّع النتيجة في فورمات موحّد يفهمه التطبيق**

```javascript
return {
  success: true,
  output: data.output,
  metadata: { timestamp: "..." }
}
```

---

### Node: Webhook Response
**بيرجع الرد للتطبيق**

```json
{ "success": true, "output": "النص المحسّن من AI", "metadata": {} }
```

---

### Webhook 2: document-complete-generator
**بيستقبل طلب توليد الوثيقة الكاملة — حالياً بسيط**

```
Webhook → Code (return success) → Webhook Response 2
```

> ملاحظة: الـ Node ده حالياً بيرجع success بس
> في المستقبل ممكن تضيف فيه منطق لتجميع الوثيقة كاملة داخل N8n

---

## 6. قاعدة البيانات — الجداول المهمة

| جدول | الوظيفة |
|------|---------|
| `Users` | بيانات المستخدمين |
| `Templates` | أنواع الوثائق مثل وثيقة متطلبات الأعمال |
| `Sections` | الأقسام داخل كل Template |
| `Fields` | الحقول داخل كل Section مع الـ Prompt الخاص بكل حقل |
| `Sessions` | جلسات العمل الجارية وتتبع التقدم |
| `GeneratedDocuments` | الوثائق المنشأة والمحفوظة |
| `GeneratedFields` | قيم الحقول اللي أدخلها المستخدم والقيمة المحسّنة بـ AI |
| `DynamicFields` | حقول ديناميكية بتظهر بناءً على إجابة حقل تاني |

---

## 7. لو عايز تعدّل — شوف فين؟

| عايز تعدل إيه | الملف |
|---------------|-------|
| طريقة استقبال الطلبات | `Controllers/DocumentsController.cs` |
| منطق الجلسة والتقدم | `Services/DynamicSessionManager.cs` |
| إرسال الحقول لـ N8n | `Services/DynamicDocumentGenerator.cs` |
| تجميع الوثيقة النهائية | `Services/GeneratedDocumentService.cs` |
| HTTP calls لـ N8n | `Services/N8nService.cs` |
| URLs وإعدادات N8n | `appsettings.json` قسم N8nSettings |
| الـ AI Prompt لكل حقل | DB جدول Fields عمود Prompt |
| المودل المستخدم في AI | N8n Node: OpenRouter Chat Model |
| منطق معالجة الحقل في N8n | N8n Node: AI Analysis Assistant |

---

## 8. ملخص الـ Flow في سطر واحد

```
Login
  → اختار Template
  → حدد Sections
  → ابدأ Session
  → ادخل قيمة كل حقل واحد واحد
  → اضغط "ولّد"
  → التطبيق يبعت كل حقل لـ N8n
  → Gemini يحسّنه
  → التطبيق يجمّع الوثيقة
  → يحفظها
  → تقدر تحملها
```
