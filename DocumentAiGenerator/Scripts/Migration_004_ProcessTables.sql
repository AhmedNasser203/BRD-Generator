-- Migration: 004-brs-agent-revamp-process-tables
-- Date: 2026-04-07
-- Description: Create DocumentProcesses and ProcessActivities tables for hierarchical BRS storage

-- ============================================================
-- Table: DocumentProcesses
-- ============================================================
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'DocumentProcesses')
BEGIN
    CREATE TABLE DocumentProcesses (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        SessionId NVARCHAR(100) NOT NULL,
        SortOrder INT NOT NULL DEFAULT 0,
        Title NVARCHAR(500) NULL,
        Description NVARCHAR(MAX) NULL,
        FlowDiagram NVARCHAR(MAX) NULL,
        AiEnhancedDescription NVARCHAR(MAX) NULL,
        AiEnhancedFlowDiagram NVARCHAR(MAX) NULL,
        Status NVARCHAR(50) DEFAULT 'Draft',
        CreatedAt DATETIME2 DEFAULT GETDATE(),
        UpdatedAt DATETIME2 DEFAULT GETDATE(),
        CONSTRAINT FK_DocumentProcesses_Session
            FOREIGN KEY (SessionId) REFERENCES Sessions(SessionId) ON DELETE CASCADE
    );

    CREATE NONCLUSTERED INDEX IX_DocumentProcesses_SessionId
    ON DocumentProcesses(SessionId);

    PRINT 'Created table DocumentProcesses';
END
ELSE
    PRINT 'Table DocumentProcesses already exists';
GO

-- ============================================================
-- Table: ProcessActivities
-- ============================================================
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'ProcessActivities')
BEGIN
    CREATE TABLE ProcessActivities (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        ProcessId INT NOT NULL,
        ActivityCode NVARCHAR(20) NULL,
        Title NVARCHAR(500) NULL,
        Role NVARCHAR(500) NULL,
        Inputs NVARCHAR(MAX) NULL,
        Outputs NVARCHAR(MAX) NULL,
        Description NVARCHAR(MAX) NULL,
        IntegrationPoints NVARCHAR(MAX) NULL,
        ReportingRequirements NVARCHAR(MAX) NULL,
        Notes NVARCHAR(MAX) NULL,
        SortOrder INT DEFAULT 0,
        AiEnhancedData NVARCHAR(MAX) NULL,
        Status NVARCHAR(50) DEFAULT 'Draft',
        CreatedAt DATETIME2 DEFAULT GETDATE(),
        UpdatedAt DATETIME2 DEFAULT GETDATE(),
        CONSTRAINT FK_ProcessActivities_DocumentProcess
            FOREIGN KEY (ProcessId) REFERENCES DocumentProcesses(Id) ON DELETE CASCADE
    );

    CREATE NONCLUSTERED INDEX IX_ProcessActivities_ProcessId
    ON ProcessActivities(ProcessId);

    PRINT 'Created table ProcessActivities';
END
ELSE
    PRINT 'Table ProcessActivities already exists';
GO

PRINT 'Migration 004_ProcessTables completed successfully';
