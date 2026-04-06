-- Migration: 004-p1-enhancements
-- Date: 2026-03-23
-- Description: P1 enhancements for BRS parity
--   1. Add per-procedure messages DynamicField (6th sub-field)
--   2. Upgrade USER_ROLES from Textarea(2) to StructuredList(8)
--   3. Fix activity details columns to include all 9 (matching original BRS)

-- ============================================================
-- Step 1: Add messages DynamicField under BUSINESS_PROCESSES (parent 33)
-- ============================================================
IF NOT EXISTS (SELECT 1 FROM DynamicFields WHERE ParentFieldId = 33 AND FieldCode = 'PROCEDURE_MESSAGES')
BEGIN
    INSERT INTO DynamicFields (
        ParentFieldId, DisplayName, FieldType, IsRequired, SortOrder,
        Prompt, PlaceholderText, HelpText, ContentTemplate,
        FieldOptions, DataProcessingTypeId, FieldCode, IsConditional, CreatedAt
    )
    VALUES (
        33, N'جدول الرسائل', 9, 0, 6,
        N'وثّق رسائل النظام المتعلقة بهذا الإجراء. لكل رسالة حدد: الرمز (مثل MSG01)، نص الرسالة، النوع (تحقق/نظام)، والقناة (شاشة/بريد إلكتروني).',
        N'أدخل بيانات الرسالة', N'رسائل التحقق والإشعارات الخاصة بالإجراء',
        NULL,
        N'{"columns":["الرمز","النص","النوع","القناة"]}',
        2, 'PROCEDURE_MESSAGES', 0, GETUTCDATE()
    );
    PRINT 'Inserted DynamicField: جدول الرسائل (PROCEDURE_MESSAGES) for ParentFieldId=33.';
END
ELSE
    PRINT 'DynamicField PROCEDURE_MESSAGES already exists.';
GO

-- ============================================================
-- Step 2: Upgrade USER_ROLES from Textarea(2) to StructuredList(8)
-- ============================================================
UPDATE Fields SET
    FieldType = 8,
    FieldOptions = N'{"columns":["الصلاحية","مقدم الطلب","مدير الإدارة","الدارس","المدير التقني","الموظف التقني"]}'
WHERE Id = 32 AND FieldType = 2;

IF @@ROWCOUNT > 0
    PRINT 'Updated USER_ROLES (Id=32) from Textarea to StructuredList with 6 role columns.';
ELSE
    PRINT 'USER_ROLES (Id=32) already updated or not found.';
GO

-- ============================================================
-- Step 3: Fix activity details columns (DynamicField Id=4)
-- Original BRS has 8 data points per activity; current DB only has 6 columns.
-- Add: نقاط التكامل, متطلبات التقارير, ملاحظات
-- ============================================================
UPDATE DynamicFields SET
    FieldOptions = N'{"columns":["رمز النشاط","عنوان النشاط","الدور","المدخلات","المخرجات","الوصف","نقاط التكامل","متطلبات التقارير","ملاحظات"]}'
WHERE Id = 4 AND ParentFieldId = 33;

IF @@ROWCOUNT > 0
    PRINT 'Updated Activity Details (DynamicField Id=4) to 9 columns.';
ELSE
    PRINT 'Activity Details (DynamicField Id=4) not found.';
GO

PRINT 'Migration 004-p1-enhancements completed successfully.';
