-- Migration: 006-brs-agent-revamp-ai-processing-log
-- Date: 2026-04-07
-- Description: Create AiProcessingLog table for AI audit trail

-- ============================================================
-- Table: AiProcessingLog
-- ============================================================
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'AiProcessingLog')
BEGIN
    CREATE TABLE AiProcessingLog (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        SessionId NVARCHAR(100) NOT NULL,
        EntityType NVARCHAR(50) NOT NULL,
        EntityId INT NULL,
        ActionType NVARCHAR(50) NULL,
        ModelUsed NVARCHAR(100) NULL,
        InputTokens INT NULL,
        OutputTokens INT NULL,
        ProcessingTimeMs INT NULL,
        Success BIT NOT NULL DEFAULT 1,
        ErrorMessage NVARCHAR(MAX) NULL,
        CreatedAt DATETIME2 DEFAULT GETDATE()
    );

    CREATE NONCLUSTERED INDEX IX_AiProcessingLog_SessionId
    ON AiProcessingLog(SessionId);

    CREATE NONCLUSTERED INDEX IX_AiProcessingLog_CreatedAt
    ON AiProcessingLog(CreatedAt);

    PRINT 'Created table AiProcessingLog';
END
ELSE
    PRINT 'Table AiProcessingLog already exists';
GO

PRINT 'Migration 006_AiProcessingLog completed successfully';
