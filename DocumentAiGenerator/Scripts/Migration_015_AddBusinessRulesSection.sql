-- Migration: 015-AddBusinessRulesSection
-- Date: 2026-04-09
-- Description: Add Business Rules section (قواعد العمل العامة) to BRS template.
--   Identified gap: original BRS documents contain a top-level Business Rules section
--   covering integration requirements, timing rules, UI constraints, etc.
--   Currently missing from the 5-section template.

USE [DynamicDocumentsAssistant10];
GO

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

PRINT 'Starting Migration 015: Adding Business Rules section';
GO

-- ── Step 1: Shift MESSAGES section from SortOrder 5 → 6 ─────────────────────
UPDATE Sections
SET SortOrder = 6
WHERE TemplateId = 9 AND Code = 'MESSAGES';
PRINT 'Shifted MESSAGES section to SortOrder 6.';
GO

-- ── Step 2: Insert BUSINESS_RULES section ───────────────────────────────────
IF NOT EXISTS (SELECT 1 FROM Sections WHERE TemplateId = 9 AND Code = 'BUSINESS_RULES')
BEGIN
    INSERT INTO Sections (TemplateId, Code, DisplayName, Description, SortOrder, IsRequired, CreatedAt)
    VALUES (
        9,
        N'BUSINESS_RULES',
        N'قواعد العمل العامة',
        N'القواعد العامة والقيود التي تحكم عمل النظام، تشمل متطلبات التكامل والقيود الزمنية وقواعد واجهة المستخدم',
        5,
        0,
        GETDATE()
    );
    PRINT 'Inserted BUSINESS_RULES section.';
END
ELSE
    PRINT 'BUSINESS_RULES section already exists — skipping insert.';
GO

-- ── Step 3: Insert BUSINESS_RULES_LIST field ────────────────────────────────
DECLARE @SectionId INT = (SELECT Id FROM Sections WHERE TemplateId = 9 AND Code = 'BUSINESS_RULES');

IF @SectionId IS NULL
BEGIN
    PRINT 'ERROR: BUSINESS_RULES section not found — aborting field insert.';
    RETURN;
END

IF NOT EXISTS (SELECT 1 FROM Fields WHERE SectionId = @SectionId AND FieldCode = 'BUSINESS_RULES_LIST')
BEGIN
    INSERT INTO Fields (
        SectionId, FieldCode, DisplayName, FieldType, IsRequired, SortOrder,
        Prompt, HelpText, PlaceholderText, EnhancedPrompt, ModelHint, OutputFormat,
        ValidationRules, CreatedAt
    )
    VALUES (
        @SectionId,
        N'BUSINESS_RULES_LIST',
        N'قائمة قواعد العمل',
        2, -- Textarea
        0,
        1,
        N'قدّم قائمة شاملة بقواعد العمل العامة للنظام',
        N'اذكر القواعد العامة التي تحكم النظام: متطلبات التكامل، القيود الزمنية، قواعد واجهة المستخدم، متطلبات الصلاحيات، وأي قيود تشغيلية أخرى.',
        N'مثال: يجب أن يتكامل النظام مع خدمة نبأ لإرسال الإشعارات على الجوال...',
        N'أنت محلل أعمال أول متخصص في كتابة وثائق متطلبات الأعمال (BRS) للجهات الحكومية السعودية.

## دورك
اكتب قسم "قواعد العمل العامة" (General Business Rules) بشكل شامل ومنظم.

## هيكل المحتوى المطلوب
اكتب قواعد العمل في الفئات التالية حسب ما يتضح من السياق:

### 1. قواعد التكامل مع الأنظمة الأخرى
- متطلبات التكامل مع الأنظمة الخارجية (أبشر، نبأ، نفاذ، إلخ)
- بروتوكولات تبادل البيانات

### 2. القواعد الزمنية والمهل
- المهل النظامية للإجراءات المختلفة
- أوقات معالجة الطلبات

### 3. قواعد واجهة المستخدم والصلاحيات
- ما يظهر لكل دور مستخدم
- القيود على عرض البيانات
- إدارة الصلاحيات

### 4. القواعد التشغيلية العامة
- قواعد أيام العمل والمهل الرسمية
- متطلبات أمن البيانات
- متطلبات الطباعة والأرشفة

## معايير الجودة
- كل قاعدة يجب أن تكون: محددة، قابلة للقياس، غير قابلة للتفسير المزدوج
- استخدم صيغة "يجب أن" أو "يتعين" أو "لا يجوز"
- رقّم القواعد تسلسلياً

## ملاحظة
- اعتمد فقط على المعلومات المستخرجة من وصف المشروع
- إذا لم تتوفر معلومات كافية، وضع هيكلاً أساسياً مع إشارة "يحدد لاحقاً"',
        N'heavy',
        N'text',
        N'{"minLength": 50, "required": false}',
        GETDATE()
    );
    PRINT 'Inserted BUSINESS_RULES_LIST field.';
END
ELSE
    PRINT 'BUSINESS_RULES_LIST field already exists — skipping insert.';
GO

PRINT 'Migration 015 completed successfully.';
GO
