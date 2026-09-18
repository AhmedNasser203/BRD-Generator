-- Migration: 018-review-scores-and-role-matrix
-- Date: 2026-09-17
-- Description: 1) QualityScores.SessionId must be a string: sessions are keyed by GUIDs. Script 002 created it as INT
--                 (DynamicDocumentsAssistant10 already has NVARCHAR, so this step is a no-op there), and
--                 QualityRepository parsed the GUID as an int, storing every review under SessionId 0.
--              2) USER_ROLES_TABLE no longer ships role columns from another project (مقدم الطلب، مدير الإدارة، الدارس،
--                 المدير التقني، الموظف التقني). The first column stays «الصلاحية»; the roles come from the analyst.
--              Every step is idempotent.

USE [DynamicDocumentsAssistant10];
GO

IF EXISTS (SELECT 1 FROM sys.columns
           WHERE object_id = OBJECT_ID('QualityScores') AND name = 'SessionId' AND system_type_id = TYPE_ID('int'))
BEGIN
    IF EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = 'UX_QualityScores_Session_Version')
        ALTER TABLE QualityScores DROP CONSTRAINT UX_QualityScores_Session_Version;

    -- Rows saved under the INT key cannot be attributed to a session.
    DELETE FROM QualityScores;

    ALTER TABLE QualityScores ALTER COLUMN SessionId NVARCHAR(100) NOT NULL;
    ALTER TABLE QualityScores ADD CONSTRAINT UX_QualityScores_Session_Version UNIQUE (SessionId, VersionNumber);
    PRINT 'QualityScores.SessionId changed to NVARCHAR(100).';
END
ELSE
BEGIN
    PRINT 'QualityScores.SessionId is already a string column.';
END
GO

UPDATE Fields SET
    FieldOptions = N'{"columns":["الصلاحية","الدور الأول","الدور الثاني","الدور الثالث"]}',
    EnhancedPrompt = N'أنت محلل أعمال متخصص في تحديد الأدوار والصلاحيات للأنظمة الحكومية.

## المطلوب
مصفوفة صلاحيات: العمود الأول «الصلاحية» (إجراء أو صلاحية في النظام)، ثم عمود لكل دور ذكره المحلل بالاسم العربي نفسه.
أسماء الأعمدة «الدور الأول / الثاني / الثالث» أمثلة فقط: استبدلها دائماً بأدوار هذا المشروع.

## قواعد
- صف لكل إجراء أو صلاحية ذكرها المحلل
- كل خلية دور تحتوي «نعم» أو «لا» فقط، أو تُترك فارغة عند عدم المعرفة
- لا تضف أدواراً أو صلاحيات لم يذكرها المحلل',
    ExampleOutput = N'| الصلاحية | مدير العمليات | المفتش |
|---|---|---|
| إنشاء طلب | نعم | لا |'
WHERE FieldCode = N'USER_ROLES_TABLE';
PRINT 'Updated USER_ROLES_TABLE columns and prompt.';
GO
