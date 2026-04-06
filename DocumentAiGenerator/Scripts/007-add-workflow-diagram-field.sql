-- Migration: 007-add-workflow-diagram-field
-- Date: 2026-04-06
-- Description: INSERT the WORKFLOW_DIAGRAM DynamicField under Business Procedures (ParentFieldId=33).
--              Migration 005 had an UPDATE for this field's prompt but never INSERTed it.
--              The JS UI already handles WORKFLOW_DIAGRAM (Mermaid live preview).

IF NOT EXISTS (SELECT 1 FROM DynamicFields WHERE ParentFieldId = 33 AND FieldCode = 'WORKFLOW_DIAGRAM')
BEGIN
    INSERT INTO DynamicFields (
        ParentFieldId, DisplayName, FieldType, IsRequired, SortOrder,
        Prompt, PlaceholderText, HelpText, ContentTemplate,
        FieldOptions, DataProcessingTypeId, FieldCode, IsConditional, CreatedAt
    )
    VALUES (
        33,
        N'مخطط سير عمل الإجراء',
        2,   -- Textarea (rendered as Mermaid live-preview by JS when FieldCode = WORKFLOW_DIAGRAM)
        0,   -- optional
        2,   -- Sort after procedure description, before activity details
        N'بناءً على تفاصيل الأنشطة المدخلة أعلاه، أنشئ مخطط سير عمل بصيغة Mermaid flowchart TD.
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
    ACT005 --> ACT007[استلام رقم الطلب المرجعي]',
        N'flowchart TD
    ACT001[البداية] --> ACT002[خطوة 1]
    ACT002 --> ACT003{قرار}
    ACT003 -->|نعم| ACT004[النهاية]
    ACT003 -->|لا| ACT002',
        N'أدخل كود Mermaid لمخطط سير العمل — سيظهر معاينة حية في الأسفل',
        NULL,
        NULL,
        2,   -- AI-processed
        N'WORKFLOW_DIAGRAM',
        0,
        GETUTCDATE()
    );
    PRINT 'Inserted DynamicField: مخطط سير عمل الإجراء (WORKFLOW_DIAGRAM) for ParentFieldId=33.';
END
ELSE
BEGIN
    -- Update sort order and prompt if field already exists
    UPDATE DynamicFields SET
        SortOrder = 2,
        DisplayName = N'مخطط سير عمل الإجراء',
        HelpText = N'أدخل كود Mermaid لمخطط سير العمل — سيظهر معاينة حية في الأسفل'
    WHERE ParentFieldId = 33 AND FieldCode = 'WORKFLOW_DIAGRAM';
    PRINT 'WORKFLOW_DIAGRAM DynamicField already exists — updated SortOrder and DisplayName.';
END
GO

-- Fix sort order for remaining dynamic fields after inserting WORKFLOW_DIAGRAM at position 2
-- New order: 1=اسم الإجراء, 2=مخطط سير عمل, 3=وصف الإجراء, 4=تفاصيل الأنشطة, 5=قواعد العمل, 6=جدول الحقول, 7=جدول الرسائل
UPDATE DynamicFields SET SortOrder = 1 WHERE ParentFieldId = 33 AND FieldCode = 'procedure_name';
UPDATE DynamicFields SET SortOrder = 2 WHERE ParentFieldId = 33 AND FieldCode = 'WORKFLOW_DIAGRAM';
UPDATE DynamicFields SET SortOrder = 3 WHERE ParentFieldId = 33 AND (FieldCode = 'procedure_desc' OR DisplayName = N'وصف الإجراء');
UPDATE DynamicFields SET SortOrder = 4 WHERE ParentFieldId = 33 AND (FieldCode = 'procedure_activities' OR DisplayName = N'تفاصيل الأنشطة');
UPDATE DynamicFields SET SortOrder = 5 WHERE ParentFieldId = 33 AND (FieldCode = 'procedure_rules' OR DisplayName = N'قواعد العمل');
UPDATE DynamicFields SET SortOrder = 6 WHERE ParentFieldId = 33 AND (FieldCode = 'procedure_fields_table' OR DisplayName = N'جدول الحقول');
UPDATE DynamicFields SET SortOrder = 7 WHERE ParentFieldId = 33 AND FieldCode = 'PROCEDURE_MESSAGES';

PRINT 'Sort orders updated for all DynamicFields under ParentFieldId=33.';
GO

PRINT 'Migration 007-add-workflow-diagram-field completed.';
