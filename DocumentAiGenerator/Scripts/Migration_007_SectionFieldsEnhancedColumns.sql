-- Migration: 007-brs-agent-revamp-section-fields-enhanced-columns
-- Date: 2026-04-07
-- Description: Add enhanced prompt columns to Fields and GeneratedFields tables

-- ============================================================
-- Add EnhancedPrompt column to Fields
-- ============================================================
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME='Fields' AND COLUMN_NAME='EnhancedPrompt')
BEGIN
    ALTER TABLE Fields ADD EnhancedPrompt NVARCHAR(MAX) NULL;
    PRINT 'Added EnhancedPrompt column to Fields';
END
ELSE
    PRINT 'EnhancedPrompt column already exists';
GO

-- ============================================================
-- Add ModelHint column to Fields
-- ============================================================
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME='Fields' AND COLUMN_NAME='ModelHint')
BEGIN
    ALTER TABLE Fields ADD ModelHint NVARCHAR(20) DEFAULT 'light';
    PRINT 'Added ModelHint column to Fields';
END
ELSE
    PRINT 'ModelHint column already exists';
GO

-- ============================================================
-- Add ExampleOutput column to Fields
-- ============================================================
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME='Fields' AND COLUMN_NAME='ExampleOutput')
BEGIN
    ALTER TABLE Fields ADD ExampleOutput NVARCHAR(MAX) NULL;
    PRINT 'Added ExampleOutput column to Fields';
END
ELSE
    PRINT 'ExampleOutput column already exists';
GO

-- ============================================================
-- Add OutputFormat column to Fields
-- ============================================================
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME='Fields' AND COLUMN_NAME='OutputFormat')
BEGIN
    ALTER TABLE Fields ADD OutputFormat NVARCHAR(50) DEFAULT 'text';
    PRINT 'Added OutputFormat column to Fields';
END
ELSE
    PRINT 'OutputFormat column already exists';
GO

-- ============================================================
-- Add EnhancedPrompt column to GeneratedFields
-- ============================================================
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME='GeneratedFields' AND COLUMN_NAME='EnhancedPrompt')
BEGIN
    ALTER TABLE GeneratedFields ADD EnhancedPrompt NVARCHAR(MAX) NULL;
    PRINT 'Added EnhancedPrompt column to GeneratedFields';
END
ELSE
    PRINT 'EnhancedPrompt column already exists on GeneratedFields';
GO

-- ============================================================
-- Add ModelHint column to GeneratedFields
-- ============================================================
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME='GeneratedFields' AND COLUMN_NAME='ModelHint')
BEGIN
    ALTER TABLE GeneratedFields ADD ModelHint NVARCHAR(20) DEFAULT 'light';
    PRINT 'Added ModelHint column to GeneratedFields';
END
ELSE
    PRINT 'ModelHint column already exists on GeneratedFields';
GO

-- ============================================================
-- Add ExampleOutput column to GeneratedFields
-- ============================================================
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME='GeneratedFields' AND COLUMN_NAME='ExampleOutput')
BEGIN
    ALTER TABLE GeneratedFields ADD ExampleOutput NVARCHAR(MAX) NULL;
    PRINT 'Added ExampleOutput column to GeneratedFields';
END
ELSE
    PRINT 'ExampleOutput column already exists on GeneratedFields';
GO

-- ============================================================
-- Add OutputFormat column to GeneratedFields
-- ============================================================
IF NOT EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME='GeneratedFields' AND COLUMN_NAME='OutputFormat')
BEGIN
    ALTER TABLE GeneratedFields ADD OutputFormat NVARCHAR(50) DEFAULT 'text';
    PRINT 'Added OutputFormat column to GeneratedFields';
END
ELSE
    PRINT 'OutputFormat column already exists on GeneratedFields';
GO

PRINT 'Migration 007_SectionFieldsEnhancedColumns completed successfully';
