-- Migration: 011-update-get-generated-fields-sp
-- Date: 2026-04-08
-- Description: Update GeneratedDocuments_GetGeneratedFields to return EnhancedPrompt instead of Prompt

USE [DynamicDocumentsAssistant10];
GO

-- Drop and recreate the stored procedure to use EnhancedPrompt
IF EXISTS (SELECT 1 FROM sys.procedures WHERE name = 'GeneratedDocuments_GetGeneratedFields')
    DROP PROCEDURE [dbo].[GeneratedDocuments_GetGeneratedFields];
GO

CREATE PROCEDURE [dbo].[GeneratedDocuments_GetGeneratedFields]
    @SessionId NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        gf.Id as GeneratedFieldId,
        gf.GeneratedDocumentsId,
        gf.GeneratedSectionId,
        gf.FieldId,
        gf.FieldValue,
        gf.AiEnhancedValue,
        gf.GeneratedAt,

        -- Field information (use EnhancedPrompt if available, fallback to Prompt)
        f.FieldCode,
        f.DisplayName,
        f.FieldType,
        f.IsRequired,
        COALESCE(f.EnhancedPrompt, f.Prompt) as Prompt,
        f.PlaceholderText,
        f.HelpText,
        f.DefaultValue,
        f.ValidationRules,
        f.FieldOptions,
        f.DataProcessingTypeId,
        f.ContentTemplate,
        f.ProcessingInstructions,

        -- Section information
        s.Id as SectionId,
        s.DisplayName as SectionDisplayName,
        s.Code as SectionCode,

        -- Dynamic field information (if applicable)
        df.Id as DynamicFieldId,
        df.ParentFieldId,
        df.SortOrder as DynamicSortOrder,
        CASE WHEN df.Id IS NOT NULL THEN 1 ELSE 0 END as IsDynamic

    FROM GeneratedFields gf
    INNER JOIN GeneratedDocuments gd ON gf.GeneratedDocumentsId = gd.Id
    INNER JOIN GeneratedSections gs ON gf.GeneratedSectionId = gs.Id
    INNER JOIN Sections s ON gs.SectionId = s.Id
    LEFT JOIN Fields f ON gf.FieldId = f.Id
    LEFT JOIN DynamicFields df ON gf.FieldId = df.Id

    WHERE gd.SessionId = @SessionId

    ORDER BY
        s.SortOrder,
        ISNULL(f.SortOrder, 999),
        ISNULL(df.SortOrder, 999);
END
GO

PRINT 'Migration 011: Updated GeneratedDocuments_GetGeneratedFields to use EnhancedPrompt';
GO
