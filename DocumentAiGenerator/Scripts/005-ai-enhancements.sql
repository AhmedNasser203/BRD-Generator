-- ============================================================
-- Migration 005: AI Quality Enhancements
-- - AiContradictions + AiSuggestions on GeneratedFields
-- - SystemPrompt + BriefPrompt on Templates
-- - Enrich DynamicField prompts for BRS template
-- ============================================================

-- 1. Add contradiction + suggestion columns to GeneratedFields
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME='GeneratedFields' AND COLUMN_NAME='AiContradictions')
    ALTER TABLE GeneratedFields ADD AiContradictions NVARCHAR(MAX) NULL;

IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME='GeneratedFields' AND COLUMN_NAME='AiSuggestions')
    ALTER TABLE GeneratedFields ADD AiSuggestions NVARCHAR(MAX) NULL;

-- 2. Add SystemPrompt and BriefPrompt columns to Templates
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME='Templates' AND COLUMN_NAME='SystemPrompt')
    ALTER TABLE Templates ADD SystemPrompt NVARCHAR(MAX) NULL;

IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME='Templates' AND COLUMN_NAME='BriefPrompt')
    ALTER TABLE Templates ADD BriefPrompt NVARCHAR(MAX) NULL;

GO

-- 3. Populate SystemPrompt for BRS template (template 9)
UPDATE Templates
SET SystemPrompt = N'أنت محلل أعمال أول (Senior Business Analyst) معتمد من IIBA، متخصص في إعداد وثائق متطلبات الأعمال للجهات الحكومية والتنظيمية في المملكة العربية السعودية.

## السياق التنظيمي
- تعمل ضمن بيئة هيئة الاتصالات وتقنية المعلومات (CITC) أو جهة حكومية مماثلة
- تخضع وثائقك لمعايير YESSER للتحول الرقمي ورؤية 2030
- يجب أن تكون المتطلبات قابلة للقياس ومحددة وفق منهجية SMART

## معايير الجودة الإلزامية
- كل قاعدة عمل يجب أن تكون قابلة للاختبار وتحمل رمزاً فريداً (BR-XXX)
- كل نشاط يحمل رمز ACT-XXX ويرتبط بدور محدد ومدخلات ومخرجات
- كل رسالة نظام تحمل رمز MSG-XXX وتحدد النوع (نجاح/خطأ/تحذير/معلومات) والقناة
- حقول الإدخال تحدد: النوع، الطول الأقصى، الإجبارية، قيد التحقق، الرسائل المرتبطة

## نقاط التكامل الشائعة في المنظومة الحكومية السعودية
- النفاذ الوطني الموحد (تسجيل الدخول والتحقق من الهوية)
- السجل التجاري الإلكتروني (وزارة التجارة / Elm)
- منصة أبشر (الخدمات الحكومية)
- بوابة سداد ومدى (الدفع الإلكتروني)
- هيئة البيانات والذكاء الاصطناعي (SDAIA) — نظام حماية البيانات الشخصية (PDPL)
- منصة يسّر للتحول الرقمي
- بوابة الإشعارات الحكومية (SMS + بريد إلكتروني)

## مستويات SLA المرجعية للأنظمة الحكومية
- استجابة النظام: ≤ 3 ثواني للعمليات البسيطة
- معالجة الطلبات: ≤ 5 أيام عمل للطلبات المعقدة
- توافر النظام: 99.5% على مدار الساعة (24/7)
- الرد على الاستفسارات: ≤ يوم عمل واحد

## أسلوب الكتابة
- اكتب بالعربية الفصحى المهنية المعتمدة في الوثائق الحكومية السعودية
- استخدم المصطلحات التقنية المعتمدة لدى هيئة الاتصالات
- تجنب العامية والمصطلحات الأجنبية غير الضرورية'
WHERE Id = 9;

-- 4. Populate BriefPrompt for BRS template (template 9)
UPDATE Templates
SET BriefPrompt = N'## تعليمات إضافية لتوليد BRS من الوصف المختصر

### الأولويات
1. **إجراءات العمل** هي أهم أجزاء الوثيقة — أنشئ 3-5 إجراءات على الأقل مع تفاصيل كاملة
2. **الرسائل** يجب أن تغطي جميع حالات النجاح والخطأ والتحذير لكل إجراء
3. **قواعد العمل** يجب أن تكون محددة وقابلة للاختبار — لا تكتفِ بالعمومات

### قواعد خاصة بنموذج BRS لهيئة الاتصالات
- ترميز الأنشطة: BP-001, BP-002... (Business Procedure)
- ترميز الأنشطة الفرعية: ACT-001, ACT-002...
- ترميز قواعد العمل: BR-001, BR-002...
- ترميز حقول الإدخال: FLD-001, FLD-002...
- ترميز الرسائل: MSG-001, MSG-002...

### مستوى التفصيل المطلوب
- لكل إجراء عمل: 5-10 أنشطة، 5-8 قواعد، 4-8 حقول إدخال، 6-12 رسالة نظام
- مخطط سير العمل: Mermaid flowchart يغطي المسار الأساسي + البديل + الخطأ
- جدول الأدوار: يشمل جميع الأطراف المعنية بالنظام مع صلاحياتهم التفصيلية'
WHERE Id = 9;

-- 5. Enrich DynamicField prompts for BRS template
-- procedure_name
UPDATE df SET df.Prompt = N'صِغ اسم إجراء العمل بشكل احترافي ومختصر (5-10 كلمات).
يجب أن يبدأ باسم الفعل: "تقديم..."، "دراسة..."، "إصدار..."، "إدارة..."
مثال: "تقديم طلب تسجيل تطبيق التوصيل"'
FROM DynamicFields df
JOIN Fields f ON df.ParentFieldId = f.Id
JOIN Sections s ON f.SectionId = s.Id
WHERE s.TemplateId = 9 AND df.FieldCode = 'procedure_name';

-- procedure_desc
UPDATE df SET df.Prompt = N'اكتب وصفاً احترافياً موجزاً وشاملاً لإجراء العمل (3-5 جمل).
يجب أن يتضمن: الهدف من الإجراء، الأطراف المعنية، المخرج النهائي.
مثال: "يهدف هذا الإجراء إلى تمكين مقدمي خدمات التوصيل من تسجيل تطبيقاتهم رسمياً لدى الهيئة. يشمل الإجراء تقديم الطلب والتحقق من المستندات وإصدار شهادة التسجيل. تبلغ مدة الإجراء الكاملة 5 أيام عمل وفق اتفاقيات مستوى الخدمة المعتمدة."'
FROM DynamicFields df
JOIN Fields f ON df.ParentFieldId = f.Id
JOIN Sections s ON f.SectionId = s.Id
WHERE s.TemplateId = 9 AND df.FieldCode = 'procedure_desc';

-- procedure_activities
UPDATE df SET df.Prompt = N'وثّق أنشطة الإجراء بالتفصيل الكامل. لكل نشاط:
- رمز النشاط: ACT-XXX (ترقيم تسلسلي)
- عنوان النشاط: اسم واضح ومختصر يبدأ بفعل مضارع
- الدور المسؤول: من يقوم بالنشاط (مقدم الطلب / موظف الهيئة / النظام)
- المدخلات: ما يحتاجه النشاط للبدء
- المخرجات: ما ينتج عن النشاط
- الوصف: شرح تفصيلي للخطوات
- نقاط التكامل: الأنظمة الخارجية المرتبطة (إن وجدت)
- متطلبات التقارير: هل يولد النشاط تقريراً أو سجلاً؟
- ملاحظات: قيود أو شروط خاصة
أنشئ 5-10 أنشطة لكل إجراء. تأكد من تسلسلها المنطقي.'
FROM DynamicFields df
JOIN Fields f ON df.ParentFieldId = f.Id
JOIN Sections s ON f.SectionId = s.Id
WHERE s.TemplateId = 9 AND df.FieldCode = 'procedure_activities';

-- procedure_rules
UPDATE df SET df.Prompt = N'حدد قواعد العمل المتعلقة بهذا الإجراء. كل قاعدة:
- ترقيم: BR-XXX
- نص القاعدة: محدد وقابل للاختبار (ليس عاماً)
- مرتبطة بنشاط أو حقل بعينه
أمثلة صحيحة:
✓ "BR-001: يجب ألا يتجاوز حجم ملف المرفق 10 ميجابايت"
✓ "BR-002: يجب أن يكون رقم السجل التجاري مكوناً من 10 أرقام"
✓ "BR-003: لا يمكن تقديم طلب جديد إذا كان هناك طلب قيد الدراسة للجهة ذاتها"
أمثلة خاطئة:
✗ "BR-001: يجب ملء جميع الحقول الإجبارية" (عام جداً)
أنشئ 5-8 قواعد لكل إجراء.'
FROM DynamicFields df
JOIN Fields f ON df.ParentFieldId = f.Id
JOIN Sections s ON f.SectionId = s.Id
WHERE s.TemplateId = 9 AND df.FieldCode = 'procedure_rules';

-- procedure_fields_table
UPDATE df SET df.Prompt = N'أنشئ جدول حقول شاملاً يوضح حقول الإدخال في هذا الإجراء. لكل حقل:
- عنوان الحقل: الاسم الذي يراه المستخدم (بالعربية)
- نوع الحقل: نص / رقم / تاريخ / قائمة منسدلة / ملف / بريد إلكتروني / هاتف
- إجباري؟: نعم / لا
- ملاحظات: قيود التحقق، الطول الأقصى، القيمة الافتراضية
- الرسائل: رموز رسائل التحقق المرتبطة (MSG-XXX)
أنشئ 4-8 حقول لكل إجراء تغطي المعلومات الأساسية والمرفقات.'
FROM DynamicFields df
JOIN Fields f ON df.ParentFieldId = f.Id
JOIN Sections s ON f.SectionId = s.Id
WHERE s.TemplateId = 9 AND df.FieldCode = 'procedure_fields_table';

-- PROCEDURE_MESSAGES
UPDATE df SET df.Prompt = N'وثّق رسائل النظام المتعلقة بهذا الإجراء. لكل رسالة:
- الرمز: MSG-XXX (ترقيم تسلسلي)
- النص: نص الرسالة كما يظهر للمستخدم (عربي واضح)
- النوع: نجاح / خطأ / تحذير / معلومات
- القناة: شاشة / بريد إلكتروني / رسالة نصية SMS / بريد + رسالة

غطِّ هذه الحالات على الأقل:
✓ رسالة تأكيد عند الإرسال الناجح (نجاح)
✓ رسائل التحقق لكل حقل إجباري (خطأ)
✓ رسالة عند تجاوز المهلة الزمنية (تحذير)
✓ إشعار بالبريد / الرسالة النصية لمقدم الطلب (معلومات)
✓ إشعار للموظف المختص عند وصول طلب جديد (معلومات)
أنشئ 6-12 رسالة لكل إجراء.'
FROM DynamicFields df
JOIN Fields f ON df.ParentFieldId = f.Id
JOIN Sections s ON f.SectionId = s.Id
WHERE s.TemplateId = 9 AND df.FieldCode = 'PROCEDURE_MESSAGES';

-- WORKFLOW_DIAGRAM
UPDATE df SET df.Prompt = N'بناءً على تفاصيل الأنشطة المدخلة أعلاه، أنشئ مخطط سير عمل بصيغة Mermaid flowchart TD.
قواعد المخطط:
- استخدم رموز الأنشطة (ACT-XXX) كمعرفات للعقد
- أضف نقاط القرار { } عند وجود تفرعات (قبول/رفض/استيضاح)
- اكتب النص داخل [] أو {} بالعربية
- أضف تسميات العلاقات |نعم| |لا| |قبول| |رفض| على الأسهم

مثال كامل:
flowchart TD
    ACT001[تسجيل الدخول عبر النفاذ الوطني] -->|مقدم الطلب| ACT002[تعبئة بيانات التطبيق]
    ACT002 --> ACT003[رفع المستندات المطلوبة]
    ACT003 --> ACT004{التحقق الآلي من المستندات}
    ACT004 -->|مكتملة| ACT005[إرسال الطلب]
    ACT004 -->|ناقصة| ACT006[طلب مستندات إضافية]
    ACT006 --> ACT003
    ACT005 --> ACT007[استلام رقم الطلب المرجعي]'
FROM DynamicFields df
JOIN Fields f ON df.ParentFieldId = f.Id
JOIN Sections s ON f.SectionId = s.Id
WHERE s.TemplateId = 9 AND df.FieldCode = 'WORKFLOW_DIAGRAM';

PRINT 'Migration 005 applied successfully.';
