-- Migration 002: Create new tables for BRD system revamp
-- Database: DynamicDocumentsAssistant10
-- Idempotent: safe to run multiple times

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

-- ============================================================
-- Organizations
-- ============================================================

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE object_id = OBJECT_ID('Organizations') AND type = 'U')
BEGIN
    CREATE TABLE Organizations (
        Id          INT           IDENTITY(1,1) PRIMARY KEY,
        Name        NVARCHAR(200) NOT NULL,
        Description NVARCHAR(1000) NULL,
        IsActive    BIT           NOT NULL DEFAULT 1,
        CreatedAt   DATETIME      NOT NULL DEFAULT GETDATE()
    );

    CREATE UNIQUE INDEX UX_Organizations_Name ON Organizations (Name);

    PRINT 'Created table: Organizations';
END

-- ============================================================
-- QualityScores
-- ============================================================

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE object_id = OBJECT_ID('QualityScores') AND type = 'U')
BEGIN
    CREATE TABLE QualityScores (
        Id                 INT          IDENTITY(1,1) PRIMARY KEY,
        SessionId          INT          NOT NULL,
        VersionNumber      INT          NOT NULL,
        OverallScore       DECIMAL(5,2) NOT NULL,
        CompletenessScore  DECIMAL(5,2) NOT NULL,
        ConsistencyScore   DECIMAL(5,2) NOT NULL,
        ClarityScore       DECIMAL(5,2) NOT NULL,
        BestPracticeScore  DECIMAL(5,2) NOT NULL,
        Contradictions     NVARCHAR(MAX) NULL,
        Gaps               NVARCHAR(MAX) NULL,
        Recommendations    NVARCHAR(MAX) NULL,
        ReviewedAt         DATETIME     NOT NULL DEFAULT GETDATE(),

        CONSTRAINT UX_QualityScores_Session_Version UNIQUE (SessionId, VersionNumber)
    );

    PRINT 'Created table: QualityScores';
END

-- ============================================================
-- DocumentVersions
-- ============================================================

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE object_id = OBJECT_ID('DocumentVersions') AND type = 'U')
BEGIN
    CREATE TABLE DocumentVersions (
        Id                  INT           IDENTITY(1,1) PRIMARY KEY,
        SessionId           INT           NOT NULL,
        VersionNumber       INT           NOT NULL,
        GeneratedDocumentId UNIQUEIDENTIFIER NOT NULL,
        FieldSnapshot       NVARCHAR(MAX) NOT NULL,
        ChangeSummary       NVARCHAR(MAX) NULL,
        CreatedAt           DATETIME      NOT NULL DEFAULT GETDATE(),
        CreatedByUserId     NVARCHAR(100) NOT NULL,

        CONSTRAINT UX_DocumentVersions_Session_Version UNIQUE (SessionId, VersionNumber)
    );

    PRINT 'Created table: DocumentVersions';
END

-- ============================================================
-- AiProcessingQueue
-- ============================================================

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE object_id = OBJECT_ID('AiProcessingQueue') AND type = 'U')
BEGIN
    CREATE TABLE AiProcessingQueue (
        Id               INT           IDENTITY(1,1) PRIMARY KEY,
        SessionId        INT           NOT NULL,
        FieldCode        NVARCHAR(100) NOT NULL,
        OriginalValue    NVARCHAR(MAX) NOT NULL,
        ProcessingTypeId INT           NOT NULL,
        Status           VARCHAR(20)   NOT NULL DEFAULT 'pending',
        RetryCount       INT           NOT NULL DEFAULT 0,
        MaxRetries       INT           NOT NULL DEFAULT 3,
        ErrorMessage     NVARCHAR(MAX) NULL,
        CreatedAt        DATETIME      NOT NULL DEFAULT GETDATE(),
        LastAttemptAt    DATETIME      NULL,
        CompletedAt      DATETIME      NULL
    );

    CREATE INDEX IX_AiProcessingQueue_Status_CreatedAt ON AiProcessingQueue (Status, CreatedAt);

    PRINT 'Created table: AiProcessingQueue';
END

-- ============================================================
-- AiInteractionLogs
-- ============================================================

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE object_id = OBJECT_ID('AiInteractionLogs') AND type = 'U')
BEGIN
    CREATE TABLE AiInteractionLogs (
        Id                BIGINT        IDENTITY(1,1) PRIMARY KEY,
        SessionId         INT           NOT NULL,
        FieldCode         NVARCHAR(100) NULL,
        OperationType     VARCHAR(30)   NOT NULL,
        ModelUsed         VARCHAR(100)  NOT NULL,
        PromptSent        NVARCHAR(MAX) NOT NULL,
        ResponseReceived  NVARCHAR(MAX) NULL,
        InputTokens       INT           NULL,
        OutputTokens      INT           NULL,
        ProcessingTimeMs  INT           NOT NULL,
        Success           BIT           NOT NULL,
        ErrorMessage      NVARCHAR(MAX) NULL,
        CreatedAt         DATETIME      NOT NULL DEFAULT GETDATE()
    );

    CREATE INDEX IX_AiInteractionLogs_Session_CreatedAt ON AiInteractionLogs (SessionId, CreatedAt);
    CREATE INDEX IX_AiInteractionLogs_OperationType_CreatedAt ON AiInteractionLogs (OperationType, CreatedAt);

    PRINT 'Created table: AiInteractionLogs';
END

-- ============================================================
-- KnowledgeEntries
-- ============================================================

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE object_id = OBJECT_ID('KnowledgeEntries') AND type = 'U')
BEGIN
    CREATE TABLE KnowledgeEntries (
        Id              INT           IDENTITY(1,1) PRIMARY KEY,
        OrganizationId  INT           NOT NULL,
        Category        VARCHAR(50)   NOT NULL,
        [Key]           NVARCHAR(200) NOT NULL,
        Value           NVARCHAR(MAX) NOT NULL,
        SourceSessionId INT           NULL,
        UsageCount      INT           NOT NULL DEFAULT 0,
        IsActive        BIT           NOT NULL DEFAULT 1,
        CreatedAt       DATETIME      NOT NULL DEFAULT GETDATE(),
        LastUsedAt      DATETIME      NULL,

        CONSTRAINT FK_KnowledgeEntries_Organizations FOREIGN KEY (OrganizationId) REFERENCES Organizations(Id)
    );

    CREATE INDEX IX_KnowledgeEntries_Org_Category_Active ON KnowledgeEntries (OrganizationId, Category, IsActive);

    PRINT 'Created table: KnowledgeEntries';
END

-- ============================================================
-- DocumentTemplateProfiles
-- ============================================================

IF NOT EXISTS (SELECT 1 FROM sys.objects WHERE object_id = OBJECT_ID('DocumentTemplateProfiles') AND type = 'U')
BEGIN
    CREATE TABLE DocumentTemplateProfiles (
        Id                     INT           IDENTITY(1,1) PRIMARY KEY,
        OrganizationId         INT           NOT NULL,
        BaseTemplateId         INT           NOT NULL,
        Name                   NVARCHAR(200) NOT NULL,
        CustomSections         NVARCHAR(MAX) NULL,
        BrandingConfig         NVARCHAR(MAX) NULL,
        DefaultPromptOverrides NVARCHAR(MAX) NULL,
        DocxTemplateBytes      VARBINARY(MAX) NULL,
        IsDefault              BIT           NOT NULL DEFAULT 0,
        CreatedAt              DATETIME      NOT NULL DEFAULT GETDATE(),
        UpdatedAt              DATETIME      NULL,
        CreatedByUserId        NVARCHAR(100) NOT NULL,

        CONSTRAINT FK_DocumentTemplateProfiles_Organizations FOREIGN KEY (OrganizationId) REFERENCES Organizations(Id),
        CONSTRAINT UX_DocumentTemplateProfiles_Org_Name UNIQUE (OrganizationId, Name)
    );

    PRINT 'Created table: DocumentTemplateProfiles';
END

PRINT 'Migration 002 applied successfully.';
