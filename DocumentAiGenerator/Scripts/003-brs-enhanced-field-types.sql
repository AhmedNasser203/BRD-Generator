-- Migration: 003-brs-enhanced-field-types
-- Date: 2026-03-23
-- Description: Update BRS template fields to use structured input types
--              and populate DynamicFields for business procedures.

-- ============================================================
-- Step 1: Update table-type fields from Textarea(2) to StructuredList(8)
-- ============================================================

-- Field 22: قائمة التعديلات (Revision List)
UPDATE Fields SET FieldType = 8,
    FieldOptions = N'{"columns":["النسخة","تم التحليل بواسطة","تاريخ التسليم","الحالة","ملاحظات"]}'
WHERE Id = 22;

-- Field 23: قائمة المراجعة (Review List)
UPDATE Fields SET FieldType = 8,
    FieldOptions = N'{"columns":["الاسم","التاريخ","التوقيع","ملاحظات"]}'
WHERE Id = 23;

-- Field 24: قائمة الاعتماد (Approval List)
UPDATE Fields SET FieldType = 8,
    FieldOptions = N'{"columns":["الاسم","التاريخ","التوقيع","ملاحظات"]}'
WHERE Id = 24;

-- Field 31: المصطلحات والتعاريف (Terms & Definitions)
UPDATE Fields SET FieldType = 10,
    FieldOptions = N'{"columns":["المصطلح","التعريف"]}'
WHERE Id = 31;

-- Field 35: جدول الرسائل (Messages Table)
UPDATE Fields SET FieldType = 9,
    FieldOptions = N'{"columns":["الرمز","النص","النوع","القناة"]}'
WHERE Id = 35;

-- ============================================================
-- Step 2: Update list-type fields from Textarea(2) to List(7)
-- ============================================================

-- Field 27: الأهداف (Objectives)
UPDATE Fields SET FieldType = 7 WHERE Id = 27;

-- Field 29: الافتراضات (Assumptions)
UPDATE Fields SET FieldType = 7 WHERE Id = 29;

-- Field 30: خارج نطاق العمل (Out of Scope)
UPDATE Fields SET FieldType = 7 WHERE Id = 30;

-- ============================================================
-- Step 3: Populate DynamicFields for business procedures (Field 33)
-- ============================================================

-- Each DynamicField represents one sub-field within the procedure entry form.
-- The parent field (33) has IncludeDynamicFields=true.
-- When the user adds a procedure, they fill these sub-fields per procedure instance.

IF NOT EXISTS (SELECT 1 FROM DynamicFields WHERE ParentFieldId = 33)
BEGIN
    INSERT INTO DynamicFields (ParentFieldId, DisplayName, FieldType, IsRequired, SortOrder, Prompt, PlaceholderText, HelpText, ContentTemplate, FieldOptions, DataProcessingTypeId, CreatedAt)
    VALUES
    (33, N'اسم الإجراء', 1, 1, 1,
     N'صِغ اسم إجراء العمل بشكل احترافي ومختصر يصف العملية الرئيسية.',
     N'مثال: تقديم طلب التسجيل', N'اسم الإجراء الرئيسي', NULL, NULL, 2, GETUTCDATE()),

    (33, N'وصف الإجراء', 2, 1, 2,
     N'اكتب وصفاً موجزاً وشاملاً لإجراء العمل يوضح الغرض منه والأطراف المعنية.',
     N'يصف هذا الإجراء كيفية...', N'وصف مختصر للإجراء', NULL, NULL, 2, GETUTCDATE()),

    (33, N'تفاصيل الأنشطة', 8, 1, 3,
     N'أنت محلل أعمال محترف. وثّق أنشطة الإجراء بالتفصيل. لكل نشاط حدد: رمز النشاط، العنوان، الدور المسؤول، المدخلات، المخرجات، الوصف، نقاط التكامل، متطلبات التقارير، والملاحظات.',
     N'أدخل بيانات كل نشاط', N'تفاصيل كل نشاط في الإجراء',
     NULL,
     N'{"columns":["رمز النشاط","عنوان النشاط","الدور","المدخلات","المخرجات","الوصف","نقاط التكامل","متطلبات التقارير","ملاحظات"]}',
     2, GETUTCDATE()),

    (33, N'قواعد العمل', 7, 0, 4,
     N'حدد قواعد العمل المتعلقة بهذا الإجراء. كل قاعدة يجب أن تكون واضحة ومحددة.',
     N'أدخل كل قاعدة في سطر منفصل', N'قواعد العمل الخاصة بالإجراء', NULL, NULL, 2, GETUTCDATE()),

    (33, N'جدول الحقول', 8, 0, 5,
     N'أنت محلل أعمال محترف. أنشئ جدول حقول شامل يوضح جميع حقول الإدخال في هذا الإجراء مع نوع كل حقل ومتطلباته.',
     N'أدخل بيانات الحقول', N'حقول الإدخال الخاصة بالإجراء',
     NULL,
     N'{"columns":["عنوان الحقل","نوع الحقل","إجباري؟","ملاحظات","الرسائل"]}',
     2, GETUTCDATE());

    PRINT 'Inserted 5 DynamicFields for ParentFieldId=33 (إجراءات العمل).';
END
ELSE
    PRINT 'DynamicFields for ParentFieldId=33 already exist.';
GO

PRINT 'Migration 003-brs-enhanced-field-types completed successfully.';
