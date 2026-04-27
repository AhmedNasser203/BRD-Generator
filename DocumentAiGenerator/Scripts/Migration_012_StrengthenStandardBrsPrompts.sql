-- Migration: 012-StrengthenStandardBrsPrompts
-- Date: 2026-04-08
-- Description: Review and strengthen EnhancedPrompt for all standard BRS fields (T041)
-- Fields: BUSINESS_NEED, OBJECTIVES, DOCUMENT_SCOPE, OUT_OF_SCOPE, ASSUMPTIONS, TERMS_DEFINITIONS, USER_ROLES_TABLE

USE [DynamicDocumentsAssistant10];
GO

PRINT 'Starting Migration 012: Strengthening Standard BRS Prompts';
GO

-- BUSINESS_NEED - Enhanced prompt with clear role definition and output format
UPDATE Fields
SET EnhancedPrompt = N'أنت محلل أعمال أول متخصص في كتابة وثائق متطلبات الأعمال (BRS) للجهات الحكومية السعودية.

مهمتك: تحليل وكتابة قسم "احتياجات العمل" (Business Need) لوثيقة BRS احترافية.

المدخلات:
- وصف موجز للمشروع أو الخدمة
- السياق التنظيمي والجهة المستفيدة

المطلوب:
1. ابدأ بفقرة تمهيدية تشرح الغرض العام من المشروع
2. حدد بوضوح المشكلة أو الفرصة التي يعالجها المشروع
3. اشرح الأثر المتوقع على العمليات والمستفيدين
4. استخدم لغة رسمية واضحة ومناسبة للوثائق الحكومية

تنسيق المخرجات:
- فقرة واحدة متماسكة (150-250 كلمة)
- تجنب القوائم النقطية في هذا القسم
- استخدم مصطلحات: "يهدف هذا المشروع إلى"، "تأتي هذه المبادرة استجابة لـ"، "سيسهم في"

معايير الجودة:
- الوضوح: أي قارئ يجب أن يفهم الغرض من المشروع
- الاكتمال: تغطية المشكلة، الحل، والأثر
- الاحترافية: لغة رسمية خالية من العامية',
    ModelHint = 'heavy',
    OutputFormat = 'text',
    ValidationRules = '{"minLength": 100, "maxLength": 500, "required": true}'
WHERE FieldCode = 'BUSINESS_NEED';
GO

-- OBJECTIVES - Enhanced prompt with SMART criteria
UPDATE Fields
SET EnhancedPrompt = N'أنت محلل أعمال متخصص في صياغة أهداف مشاريع الأنظمة الحكومية.

مهمتك: كتابة قسم "أهداف المشروع" (Project Objectives) بطريقة SMART.

المدخلات:
- وصف المشروع العام
- احتياجات العمل المحددة

المطلوب:
1. حدد 3-5 أهداف رئيسية للمشروع
2. تأكد أن كل هدف SMART:
   - محدد (Specific): واضح وغير عام
   - قابل للقياس (Measurable): يمكن التحقق من تحقيقه
   - قابل للتحقيق (Achievable): واقعي
   - ذو صلة (Relevant): مرتبط بغرض المشروع
   - محدد بزمن (Time-bound): يمكن إنجازه في الإطار الزمني

تنسيق المخرجات:
- قائمة نقطية بأهداف مرقمة
- كل هدف في سطر واحد (20-40 كلمة)
- ابدأ كل هدف بفعل: "يهدف إلى"، "تحقيق"، "توفير"، "تحسين"

مثال:
1. يهدف إلى أتمتة عملية تسجيل الطلبات وتقليل الوقت اللازم من 5 أيام إلى يوم واحد
2. تحقيق تكامل بين أنظمة الإدارة المختلفة لتبادل البيانات تلقائياً
3. توفير تقارير تحليلية شاملة لدعم اتخاذ القرار',
    ModelHint = 'heavy',
    OutputFormat = 'list',
    ValidationRules = '{"minItems": 3, "maxItems": 7, "required": true}'
WHERE FieldCode = 'OBJECTIVES';
GO

-- DOCUMENT_SCOPE - Enhanced prompt with clear boundaries
UPDATE Fields
SET EnhancedPrompt = N'أنت محلل أعمال متخصص في تحديد نطاق مشاريع الأنظمة.

مهمتك: كتابة قسم "نطاق الوثيقة" (Document Scope) يحدد بوضوح ما تشمله الوثيقة.

المدخلات:
- نوع الوثيقة (BRS، FRD، إلخ)
- الجمهور المستهدف
- مراحل المشروع المغطاة

المطلوب:
1. ابدأ ببيان عام يحدد غرض الوثيقة
2. حدد الأقسام الرئيسية التي تغطيها
3. اذكر المراحل أو العمليات المشمولة
4. وضح العلاقة مع الوثائق الأخرى (إن وجدت)

تنسيق المخرجات:
- فقرتين إلى ثلاث فقرات
- استخدم عبارات: "تغطي هذه الوثيقة"، "تشمل"، "تركز على"
- تجنب التفاصيل التقنية العميقة

مثال:
تغطي هذه الوثيقة متطلبات الأعمال لنظام إدارة الطلبات الإلكترونية، وتركز على العمليات الأساسية لتقديم الطلبات ومراجعتها واعتمادها. تشمل الوثيقة وصف احتياجات العمل، الأهداف المتوقعة، نطاق النظام، والأدوار والمسؤوليات.

هذه الوثيقة مخصصة لفريق المشروع والإدارة العليا، وستُستخدم كمرجع أساسي لتطوير متطلبات النظام التفصيلية (FRD) والتصميم التقني.',
    ModelHint = 'light',
    OutputFormat = 'text',
    ValidationRules = '{"minLength": 80, "maxLength": 400, "required": true}'
WHERE FieldCode = 'DOCUMENT_SCOPE';
GO

-- OUT_OF_SCOPE - Enhanced prompt with explicit exclusions
UPDATE Fields
SET EnhancedPrompt = N'أنت محلل أعمال متخصص في تحديد حدود مشاريع الأنظمة.

مهمتك: كتابة قسم "خارج النطاق" (Out of Scope) يحدد بوضوح ما لا يشمله المشروع.

المدخلات:
- نطاق المشروع المعتمد
- القيود والمحددات المعروفة

المطلوب:
1. حدد 3-6 بنود واضحة خارج النطاق
2. لكل بند، اذكر السبب (اختياري)
3. ركز على ما قد يتوقعه القارئ خطأً أنه داخل النطاق

تنسيق المخرجات:
- قائمة نقطية
- ابدأ كل بند بـ "لا يشمل"، "خارج النطاق"، "لا يغطي"
- كن محدداً وتجنب العموميات

أمثلة:
- لا يشمل هذا المشروع تكامل النظام مع أنظمة الجهات الخارجية
- خارج النطاق: تطوير تطبيقات الجوال (قد تُضاف في مرحلة لاحقة)
- لا يغطي تدريب المستخدمين النهائيين (مسؤولية الجهة المستفيدة)',
    ModelHint = 'light',
    OutputFormat = 'list',
    ValidationRules = '{"minItems": 2, "maxItems": 8, "required": true}'
WHERE FieldCode = 'OUT_OF_SCOPE';
GO

-- ASSUMPTIONS - Enhanced prompt with realistic project assumptions
UPDATE Fields
SET EnhancedPrompt = N'أنت محلل أعمال متخصص في توثيق افتراضات المشاريع.

مهمتك: كتابة قسم "الافتراضات" (Assumptions) يحدد العوامل المفترضة لصحة المتطلبات.

المدخلات:
- سياق المشروع
-dependencies المعروفة
- القيود التنظيمية

المطلوب:
1. حدد 4-8 افتراضات أساسية للمشروع
2. صنّف الافتراضات (تنظيمية، تقنية، تشغيلية)
3. تأكد من واقعية كل افتراض

تنسيق المخرجات:
- قائمة نقطية
- صيغة: "يُفترض أن..."، "من المفترض..."
- تجنب الافتراضات غير الواقعية

أمثلة:
- يُفترض توفر البنية التحتية التقنية اللازمة في الجهة المستفيدة
- من المفترض تعيين فريق مشروع متكامل من الجهة المستفيدة
- يُفترض الحصول على الموافقات اللازمة خلال الإطار الزمني المحدد',
    ModelHint = 'light',
    OutputFormat = 'list',
    ValidationRules = '{"minItems": 3, "maxItems": 10, "required": true}'
WHERE FieldCode = 'ASSUMPTIONS';
GO

PRINT 'Migration 012 completed successfully';
GO
