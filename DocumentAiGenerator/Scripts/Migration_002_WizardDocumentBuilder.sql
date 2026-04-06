-- Migration: 002-wizard-document-builder
-- Date: 2026-03-21
-- Description: Add wizard state tracking to Sessions and AI processing status to GeneratedFields
-- Run this against the DynamicDocumentsAssistant database BEFORE starting the application.

-- Step 1: Add WizardState JSON column to Sessions (nullable for backward compatibility)
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Sessions') AND name = 'WizardState')
BEGIN
    ALTER TABLE Sessions ADD WizardState NVARCHAR(MAX) NULL;
    PRINT 'Added WizardState column to Sessions table.';
END
ELSE
    PRINT 'WizardState column already exists on Sessions table.';

-- Step 2: Add AiProcessingStatus column to GeneratedFields
-- 0=pending, 1=processing, 2=complete, 3=failed
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('GeneratedFields') AND name = 'AiProcessingStatus')
BEGIN
    ALTER TABLE GeneratedFields ADD AiProcessingStatus INT NOT NULL DEFAULT 0;
    PRINT 'Added AiProcessingStatus column to GeneratedFields table.';
END
ELSE
    PRINT 'AiProcessingStatus column already exists on GeneratedFields table.';

-- Step 3: Add ProcessedAt column to GeneratedFields
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('GeneratedFields') AND name = 'ProcessedAt')
BEGIN
    ALTER TABLE GeneratedFields ADD ProcessedAt DATETIME2 NULL;
    PRINT 'Added ProcessedAt column to GeneratedFields table.';
END
ELSE
    PRINT 'ProcessedAt column already exists on GeneratedFields table.';

-- Step 4: Add SectionId column to GeneratedFields if not present (needed for section-level queries)
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('GeneratedFields') AND name = 'SectionId')
BEGIN
    ALTER TABLE GeneratedFields ADD SectionId INT NULL;
    PRINT 'Added SectionId column to GeneratedFields table.';
END
ELSE
    PRINT 'SectionId column already exists on GeneratedFields table.';
GO

-- Step 5: Index for efficient section-level AI status queries
-- Note: GeneratedFields uses GeneratedSectionId, not SessionId
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('GeneratedFields') AND name = 'IX_GeneratedFields_SectionId_AiProcessingStatus')
BEGIN
    CREATE NONCLUSTERED INDEX IX_GeneratedFields_SectionId_AiProcessingStatus
    ON GeneratedFields (GeneratedSectionId, AiProcessingStatus)
    INCLUDE (FieldId, FieldValue, AiEnhancedValue, SectionId);
    PRINT 'Created index IX_GeneratedFields_SectionId_AiProcessingStatus.';
END
ELSE
    PRINT 'Index IX_GeneratedFields_SectionId_AiProcessingStatus already exists.';
GO

-- Step 6: Backfill existing completed fields to status=complete
UPDATE GeneratedFields
SET AiProcessingStatus = 2, ProcessedAt = GETDATE()
WHERE AiEnhancedValue IS NOT NULL AND AiEnhancedValue != '' AND AiProcessingStatus = 0;

PRINT 'Migration 002-wizard-document-builder completed successfully.';
