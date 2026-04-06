-- Migration 001: Add versioning and quality columns to existing tables
-- Database: DynamicDocumentsAssistant10
-- Idempotent: safe to run multiple times

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

-- ============================================================
-- Sessions table: add new columns
-- ============================================================

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Sessions') AND name = 'CurrentVersion')
    ALTER TABLE Sessions ADD CurrentVersion INT NOT NULL DEFAULT 0;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Sessions') AND name = 'QualityScore')
    ALTER TABLE Sessions ADD QualityScore DECIMAL(5,2) NULL;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Sessions') AND name = 'OrganizationId')
    ALTER TABLE Sessions ADD OrganizationId INT NULL;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Sessions') AND name = 'LastReviewedAt')
    ALTER TABLE Sessions ADD LastReviewedAt DATETIME NULL;

-- ============================================================
-- GeneratedDocuments table: add new columns
-- ============================================================

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('GeneratedDocuments') AND name = 'FileBytes')
    ALTER TABLE GeneratedDocuments ADD FileBytes VARBINARY(MAX) NULL;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('GeneratedDocuments') AND name = 'FileFormat')
    ALTER TABLE GeneratedDocuments ADD FileFormat VARCHAR(10) NULL;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('GeneratedDocuments') AND name = 'IsActive')
BEGIN
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('GeneratedDocuments') AND name = 'IsActive')
        ALTER TABLE GeneratedDocuments ADD IsActive BIT NOT NULL DEFAULT 1;
END

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('GeneratedDocuments') AND name = 'DownloadCount')
BEGIN
    IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('GeneratedDocuments') AND name = 'DownloadCount')
        ALTER TABLE GeneratedDocuments ADD DownloadCount INT NOT NULL DEFAULT 0;
END

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('GeneratedDocuments') AND name = 'GeneratedAt')
    ALTER TABLE GeneratedDocuments ADD GeneratedAt DATETIME NULL;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('GeneratedDocuments') AND name = 'QualityScoreId')
    ALTER TABLE GeneratedDocuments ADD QualityScoreId INT NULL;

-- ============================================================
-- GeneratedFields table: add new columns
-- ============================================================

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('GeneratedFields') AND name = 'Version')
    ALTER TABLE GeneratedFields ADD Version INT NOT NULL DEFAULT 0;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('GeneratedFields') AND name = 'PreviousAiEnhancedValue')
    ALTER TABLE GeneratedFields ADD PreviousAiEnhancedValue NVARCHAR(MAX) NULL;

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('GeneratedFields') AND name = 'IsModifiedSinceLastGeneration')
    ALTER TABLE GeneratedFields ADD IsModifiedSinceLastGeneration BIT NOT NULL DEFAULT 0;

PRINT 'Migration 001 applied successfully.';
