-- Migration: 016-add-currentfieldtype-column
-- Date: 2026-04-09
-- Description: Add CurrentFieldType column to Sessions table (was missing, causing session creation failures)

USE [DynamicDocumentsAssistant10];
GO

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Sessions') AND name = 'CurrentFieldType')
BEGIN
    ALTER TABLE Sessions ADD CurrentFieldType NVARCHAR(50) NULL DEFAULT 'regular';
    PRINT 'Added CurrentFieldType column to Sessions table.';
END
ELSE
BEGIN
    PRINT 'CurrentFieldType column already exists on Sessions table.';
END
GO
