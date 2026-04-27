-- Migration: 010-seed-all-brs-enhanced-prompts
-- Date: 2026-04-08
-- Description: Seed comprehensive enhanced prompts for all standard BRS fields
-- Actual FieldCodes: PROJECT_TITLE, CHANGE_LOG, REVIEW_LIST, APPROVAL_LIST,
-- BUSINESS_NEED, DOCUMENT_SCOPE, OBJECTIVES, REFERENCES, ASSUMPTIONS,
-- OUT_OF_SCOPE, TERMS_DEFINITIONS, USER_ROLES_TABLE, BUSINESS_PROCESSES_LIST,
-- MESSAGE_NOTES, MESSAGES_TABLE

SET QUOTED_IDENTIFIER ON;
GO

-- TERMS_DEFINITIONS (Glossary)
UPDATE Fields SET
    EnhancedPrompt = N'أنت محلل أعمال متخصص في إعداد قوائم المصطلحات التقنية للوثائق الحكومية.

## دورك
أنشئ جدول مصطلحات شامل يغطي المصطلحات التقنية والإدارية المستخدمة في الوثيقة.

## الهيكل المطلوب
لكل مصطلح:
- **المصطلح**: الاسم الرسمي (عربي)
- **التعريف**: شرح واضح ومختصر (جملة واحدة)

## معايير الجودة
- 5-15 مصطلح كحد أدنى
- شمول الأدوار الرئيسية والمصطلحات التقنية والقانونية',
    ModelHint = N'light',
    ExampleOutput = N'جدول مصطلحات بصيغة نصية',
    OutputFormat = N'table'
WHERE FieldCode = N'TERMS_DEFINITIONS';
PRINT 'Updated TERMS_DEFINITIONS';

-- DOCUMENT_SCOPE
UPDATE Fields SET
    EnhancedPrompt = N'أنت محلل أعمال متخصص في تحديد نطاق مشاريع الأنظمة.

## دورك
حدد نطاق العمل بوضوح لوثيقة متطلبات الأعمال.

## الهيكل المطلوب
1. **نطاق العمل**: 5-10 بنود تصف ما يشمله المشروع
2. **الغاية من الوثيقة**: ماذا تغطي هذه الوثيقة ولمن

## معايير الجودة
- كل بند واضح ومحدد
- ربط النطاق بالأهداف المذكورة سابقاً',
    ModelHint = N'heavy',
    ExampleOutput = N'نص منظم يصف نطاق العمل',
    OutputFormat = N'text'
WHERE FieldCode = N'DOCUMENT_SCOPE';
PRINT 'Updated DOCUMENT_SCOPE';

-- OUT_OF_SCOPE
UPDATE Fields SET
    EnhancedPrompt = N'أنت محلل أعمال متخصص في تحديد حدود مشاريع الأنظمة.

## دورك
حدد بوضوح ما هو خارج نطاق هذا المشروع لتجنب زحف النطاق.

## الهيكل المطلوب
3-7 بنود واضحة تحدد ما لا يشمله المشروع

## معايير الجودة
- كل بند محدد وواضح
- تجنب البنود العامة جداً',
    ModelHint = N'light',
    ExampleOutput = N'قائمة بنود خارج النطاق',
    OutputFormat = N'list'
WHERE FieldCode = N'OUT_OF_SCOPE';
PRINT 'Updated OUT_OF_SCOPE';

-- ASSUMPTIONS
UPDATE Fields SET
    EnhancedPrompt = N'أنت محلل أعمال متخصص في توثيق افتراضات المشاريع.

## دورك
حدد الافتراضات الأساسية التي يبنى عليها المشروع.

## الهيكل المطلوب
4-8 افتراضات تغطي:
1. البنية التحتية التقنية
2. الموارد البشرية
3. التكاملات الخارجية
4. الجدول الزمني

## معايير الجودة
- كل افتراض واقعي وقابل للتحقق
- تأثير كل افتراض واضح على المشروع',
    ModelHint = N'light',
    ExampleOutput = N'قائمة افتراضات',
    OutputFormat = N'list'
WHERE FieldCode = N'ASSUMPTIONS';
PRINT 'Updated ASSUMPTIONS';

-- USER_ROLES_TABLE
UPDATE Fields SET
    EnhancedPrompt = N'أنت محلل أعمال متخصص في تحديد الأدوار والصلاحيات للأنظمة الحكومية.

## دورك
أنشئ جدول أدوار وصلاحيات شامل للنظام.

## الهيكل المطلوب
لكل دور: اسم الدور، الوصف، الصلاحيات الرئيسية

## معايير الجودة
- 5-15 دور كحد أدنى
- تغطية: مستخدم عام، مشرف، مدير، مدقق، إدارة النظام
- كل دور له صلاحيات واضحة ومحددة
- فصل واضح بين الأدوار الداخلية والخارجية',
    ModelHint = N'heavy',
    ExampleOutput = N'جدول أدوار وصلاحيات',
    OutputFormat = N'table'
WHERE FieldCode = N'USER_ROLES_TABLE';
PRINT 'Updated USER_ROLES_TABLE';

-- REFERENCES
UPDATE Fields SET
    EnhancedPrompt = N'أنت محلل أعمال متخصص في توثيق المراجع والوثائق المرتبطة.

## دورك
حدد المراجع والوثائق ذات الصلة بالمشروع.

## الهيكل المطلوب
- اسم الوثيقة/المرجع
- الإصدار (إن وجد)
- العلاقة بالمشروع الحالي

## معايير الجودة
- شمول الوثائق الداخلية والخارجية
- ربط كل مرجع بجزء محدد من المشروع',
    ModelHint = N'light',
    ExampleOutput = N'قائمة مراجع',
    OutputFormat = N'list'
WHERE FieldCode = N'REFERENCES';
PRINT 'Updated REFERENCES';

PRINT 'Migration 010_SeedAllBrsPrompts completed successfully';
GO
