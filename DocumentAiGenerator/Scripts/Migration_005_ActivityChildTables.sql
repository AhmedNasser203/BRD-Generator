-- Migration: 005-brs-agent-revamp-activity-child-tables
-- Date: 2026-04-07
-- Description: Create ActivityBusinessRules, ActivityScreenFields, ActivitySystemMessages tables

-- ============================================================
-- Table: ActivityBusinessRules
-- ============================================================
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'ActivityBusinessRules')
BEGIN
    CREATE TABLE ActivityBusinessRules (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        ActivityId INT NOT NULL,
        RuleCode NVARCHAR(20) NULL,
        RuleText NVARCHAR(MAX) NULL,
        SortOrder INT DEFAULT 0,
        CONSTRAINT FK_ActivityBusinessRules_ProcessActivity
            FOREIGN KEY (ActivityId) REFERENCES ProcessActivities(Id) ON DELETE CASCADE
    );

    CREATE NONCLUSTERED INDEX IX_ActivityBusinessRules_ActivityId
    ON ActivityBusinessRules(ActivityId);

    PRINT 'Created table ActivityBusinessRules';
END
ELSE
    PRINT 'Table ActivityBusinessRules already exists';
GO

-- ============================================================
-- Table: ActivityScreenFields
-- ============================================================
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'ActivityScreenFields')
BEGIN
    CREATE TABLE ActivityScreenFields (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        ActivityId INT NOT NULL,
        FieldCode NVARCHAR(20) NULL,
        FieldTitle NVARCHAR(500) NULL,
        FieldType NVARCHAR(100) NULL,
        IsMandatory BIT DEFAULT 1,
        Notes NVARCHAR(MAX) NULL,
        LinkedMessageCodes NVARCHAR(500) NULL,
        SortOrder INT DEFAULT 0,
        CONSTRAINT FK_ActivityScreenFields_ProcessActivity
            FOREIGN KEY (ActivityId) REFERENCES ProcessActivities(Id) ON DELETE CASCADE
    );

    CREATE NONCLUSTERED INDEX IX_ActivityScreenFields_ActivityId
    ON ActivityScreenFields(ActivityId);

    PRINT 'Created table ActivityScreenFields';
END
ELSE
    PRINT 'Table ActivityScreenFields already exists';
GO

-- ============================================================
-- Table: ActivitySystemMessages
-- ============================================================
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'ActivitySystemMessages')
BEGIN
    CREATE TABLE ActivitySystemMessages (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        ActivityId INT NOT NULL,
        MessageCode NVARCHAR(20) NULL,
        MessageText NVARCHAR(MAX) NULL,
        MessageType NVARCHAR(50) NULL,
        Channel NVARCHAR(200) NULL,
        SortOrder INT DEFAULT 0,
        CONSTRAINT FK_ActivitySystemMessages_ProcessActivity
            FOREIGN KEY (ActivityId) REFERENCES ProcessActivities(Id) ON DELETE CASCADE
    );

    CREATE NONCLUSTERED INDEX IX_ActivitySystemMessages_ActivityId
    ON ActivitySystemMessages(ActivityId);

    PRINT 'Created table ActivitySystemMessages';
END
ELSE
    PRINT 'Table ActivitySystemMessages already exists';
GO

PRINT 'Migration 005_ActivityChildTables completed successfully';
