-- Migration: 013-StrengthenProcessPrompts
-- Date: 2026-04-08
-- Description: Add/improve prompts for business process sub-elements (T042)
-- Elements: Process description, Activity details, Business Rules, Screen Fields, System Messages

USE [DynamicDocumentsAssistant10];
GO

PRINT 'Starting Migration 013: Strengthening Business Process Prompts';
GO

-- Update enhanced prompts for process-related fields in the Fields table

-- PROCESS_DESCRIPTION - Enhanced prompt for business process descriptions
IF EXISTS (SELECT 1 FROM Fields WHERE FieldCode = 'PROCESS_DESCRIPTION')
BEGIN
    UPDATE Fields
    SET EnhancedPrompt = N'أنت محلل أعمال متخصص في توثيق إجراءات العمل للأنظمة الحكومية.

مهمتك: كتابة وصف شامل ومفصل لإجراء عمل (Business Process) ضمن وثيقة BRS.

المدخلات:
- اسم الإجراء
- النوع (إجراء رئيسي، إجراء فرعي)
- السياق العام للعملية

المطلوب:
1. ابدأ بفقرة تمهيدية تشرح الغرض من الإجراء
2. حدد الجهة المسؤولة عن التنفيذ
3. اذكر المدخلات والمخرجات الرئيسية
4. اشرح الخطوات العامة (بدون تفصيل مفرط)
5. حدد أي قيود أو شروط خاصة

تنسيق المخرجات:
- فقرتين إلى ثلاث فقرات (100-200 كلمة)
- استخدم لغة رسمية واضحة
- تجنب المصطلحات التقنية المعقدة

مثال:
إجراء "تسجيل طلب جديد" هو الإجراء الرئيسي الأولي في نظام إدارة الطلبات، يبدأ عند تقديم مقدم الطلب لطلبه إلكترونياً عبر البوابة، وينتهي بإحالة الطلب للدراسة.

الجهة المسؤولة عن التنفيذ هي إدارة الاستقبال والتسجيل، والمدخلات هي بيانات الطلب المقدمة من المستخدم، والمخرجات هي طلب مسجل برقم فريد في النظام.',
        ModelHint = 'heavy',
        OutputFormat = 'text',
        ValidationRules = '{"minLength": 80, "maxLength": 400, "required": true}'
    WHERE FieldCode = 'PROCESS_DESCRIPTION';
END
GO

-- ACTIVITY_DESCRIPTION - Enhanced prompt for activity details
IF EXISTS (SELECT 1 FROM Fields WHERE FieldCode = 'ACTIVITY_DESCRIPTION')
BEGIN
    UPDATE Fields
    SET EnhancedPrompt = N'أنت محلل أعمال متخصص في توثيق أنشطة إجراءات العمل.

مهمتك: كتابة وصف تفصيلي لنشاط (Activity) ضمن إجراء عمل.

المدخلات:
- اسم النشاط
- الدور المسؤول
- موقع النشاط في سير الإجراء

المطلوب:
1. اشرح الغرض من النشاط
2. حدد من ينفذ النشاط (الدور)
3. اذكر ما يحدث قبل النشاط وبعده
4. وضح أي قواعد أو شروط تطبق أثناء التنفيذ

تنسيق المخرجات:
- فقرة واحدة أو اثنتين (80-150 كلمة)
- استخدم أفعال مضارعة: "يقوم"، "يتم"، "يُنفذ"
- ربط النشاط بما قبله وبعده

مثال:
يقوم موظف الاستقبال بمراجعة اكتمال البيانات المقدمة في الطلب، والتحقق من مطابقتها للمتطلبات الأساسية. في حال اكتمال البيانات، يتم تحويل الطلب للدراسة. وفي حال وجود نقص، يُعاد الطلب لمقدمه لاستكمال النواقص.',
        ModelHint = 'light',
        OutputFormat = 'text',
        ValidationRules = '{"minLength": 50, "maxLength": 300, "required": true}'
END
GO

-- BUSINESS_RULES - Enhanced prompt for business rules generation
IF EXISTS (SELECT 1 FROM Fields WHERE FieldCode = 'BUSINESS_RULES')
BEGIN
    UPDATE Fields
    SET EnhancedPrompt = N'أنت محلل أعمال متخصص في استخراج وصياغة قواعد العمل.

مهمتك: كتابة قواعد عمل (Business Rules) واضحة وشاملة لنشاط أو إجراء.

المدخلات:
- وصف النشاط أو الإجراء
- الشروط والقيود المعروفة

المطلوب:
1. حدد 3-8 قواعد عمل أساسية
2. صغ كل قاعدة بشكل قابل للتنفيذ والتحقق
3. غطِّ الجوانب: الصلاحية، الشروط، القيود، الأولويات

تنسيق المخرجات:
- قائمة نقطية مرقمة
- صيغة شرطية: "إذا... فإن..."، "يجب أن..."، "لا يسمح بـ..."
- كل قاعدة في سطر واحد

أمثلة:
1. إذا كان الطلب ناقص البيانات، يجب إعادته لمقدمه خلال 24 ساعة
2. يجب ألا يتجاوز وقت دراسة الطلب 5 أيام عمل
3. لا يسمح بتعديل الطلب بعد اعتماده النهائي',
        ModelHint = 'heavy',
        OutputFormat = 'list',
        ValidationRules = '{"minItems": 2, "maxItems": 12, "required": true}'
END
GO

-- SCREEN_FIELDS - Enhanced prompt for screen field table generation
IF EXISTS (SELECT 1 FROM Fields WHERE FieldCode = 'SCREEN_FIELDS')
BEGIN
    UPDATE Fields
    SET EnhancedPrompt = N'أنت محلل أعمال متخصص في تصميم شاشات الأنظمة.

مهمتك: تحديد حقول شاشة (Screen Fields) لنشاط أو إجراء.

المدخلات:
- اسم النشاط
- نوع الشاشة (إدخال، عرض، تعديل)
- البيانات المطلوبة

المطلوب:
1. حدد جميع الحقول المطلوبة في الشاشة
2. لكل حقل حدد:
   - اسم الحقل
   - نوعه (نص، رقم، تاريخ، قائمة)
   - هل هو إلزامي؟
   - أي قواعد تحقق

تنسيق المخرجات:
- جدول أو قائمة كائنات
- كل حقل: {fieldTitle, fieldType, isMandatory, validation}

أمثلة:
- رقم الهوية: نص، إلزامي، 10 أرقام
- تاريخ الميلاد: تاريخ، إلزامي، لا يمكن أن يكون في المستقبل
- البريد الإلكتروني: نص، إلزامي، تنسيق بريد إلكتروني صالح',
        ModelHint = 'heavy',
        OutputFormat = 'table',
        ValidationRules = '{"minItems": 3, "required": true}'
END
GO

-- SYSTEM_MESSAGES - Enhanced prompt for system messages generation
IF EXISTS (SELECT 1 FROM Fields WHERE FieldCode = 'SYSTEM_MESSAGES')
BEGIN
    UPDATE Fields
    SET EnhancedPrompt = N'أنت محلل أعمال متخصص في تصميم رسائل النظام.

مهمتك: كتابة رسائل نظام (System Messages) واضحة ومفيدة للمستخدم.

المدخلات:
- النشاط أو الحدث
- أنواع الرسائل المطلوبة (نجاح، خطأ، تحذير، معلومات)

المطلوب:
1. حدد الرسائل المناسبة لكل حدث
2. صغ الرسائل بلغة واضحة ومباشرة
3. تجنب المصطلحات التقنية

تنسيق المخرجات:
- قائمة رسائل مع نوعها
- صيغة: [النوع] نص الرسالة

أمثلة:
- [نجاح] تم حفظ طلبك بنجاح. رقم الطلب: XXXXX
- [خطأ] حدث خطأ في حفظ البيانات. يرجى المحاولة مرة أخرى
- [تحذير] بعض الحقول الإلزامية لم يتم تعبئتها
- [معلومات] ستتم مراجعة طلبك خلال 5 أيام عمل',
        ModelHint = 'light',
        OutputFormat = 'list',
        ValidationRules = '{"minItems": 2, "maxItems": 10, "required": true}'
END
GO

PRINT 'Migration 013 completed successfully';
GO
