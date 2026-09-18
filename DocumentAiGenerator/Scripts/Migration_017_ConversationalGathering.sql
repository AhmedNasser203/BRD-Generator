-- Migration: 017-conversational-gathering
-- Date: 2026-09-15
-- Description: Conversational BRS builder (006). Adds the per-session gathering state, the conversation
--              message log, and field value ownership. CreationMode and ValueSource may already exist on this
--              shared database (added by the agent-platform migration); every step is idempotent.

USE [DynamicDocumentsAssistant10];
GO

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Sessions') AND name = 'CreationMode')
BEGIN
    ALTER TABLE Sessions ADD CreationMode NVARCHAR(20) NOT NULL CONSTRAINT DF_Sessions_CreationMode DEFAULT 'wizard';
    PRINT 'Added CreationMode column to Sessions table.';
END
ELSE
BEGIN
    PRINT 'CreationMode column already exists on Sessions table.';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Sessions') AND name = 'GatheringState')
BEGIN
    ALTER TABLE Sessions ADD GatheringState NVARCHAR(MAX) NULL;
    PRINT 'Added GatheringState column to Sessions table.';
END
ELSE
BEGIN
    PRINT 'GatheringState column already exists on Sessions table.';
END
GO

-- agent = drafted by the conversation builder; ba_edited = changed by the analyst (never overwritten by agents)
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('GeneratedFields') AND name = 'ValueSource')
BEGIN
    ALTER TABLE GeneratedFields ADD ValueSource NVARCHAR(20) NULL;
    PRINT 'Added ValueSource column to GeneratedFields table.';
END
ELSE
BEGIN
    PRINT 'ValueSource column already exists on GeneratedFields table.';
END
GO

IF OBJECT_ID('ConversationMessages') IS NULL
BEGIN
    CREATE TABLE ConversationMessages (
        Id          BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ConversationMessages PRIMARY KEY,
        SessionId   NVARCHAR(100) NOT NULL
                    CONSTRAINT FK_ConversationMessages_Sessions REFERENCES Sessions (SessionId) ON DELETE CASCADE,
        Scope       NVARCHAR(20) NOT NULL
                    CONSTRAINT CK_ConversationMessages_Scope CHECK (Scope IN ('gathering', 'section')),
        SectionCode NVARCHAR(100) NULL,
        Role        NVARCHAR(20) NOT NULL
                    CONSTRAINT CK_ConversationMessages_Role CHECK (Role IN ('user', 'assistant')),
        Content     NVARCHAR(MAX) NOT NULL,
        PayloadJson NVARCHAR(MAX) NULL,
        LatencyMs   INT NULL,
        CreatedAt   DATETIME2(7) NOT NULL CONSTRAINT DF_ConversationMessages_CreatedAt DEFAULT SYSUTCDATETIME()
    );
    CREATE NONCLUSTERED INDEX IX_ConversationMessages_Session_Scope
        ON ConversationMessages (SessionId, Scope, SectionCode, Id);
    PRINT 'Created ConversationMessages table.';
END
ELSE
BEGIN
    PRINT 'ConversationMessages table already exists.';
END
GO
