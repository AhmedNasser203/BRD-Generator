-- Migration: 008-brs-agent-revamp-process-stored-procedures
-- Date: 2026-04-07
-- Description: Create stored procedures for process CRUD operations

-- ============================================================
-- SP: GetProcessesBySessionId
-- ============================================================
IF EXISTS (SELECT 1 FROM sys.procedures WHERE name = 'GetProcessesBySessionId')
    DROP PROCEDURE GetProcessesBySessionId;
GO

CREATE PROCEDURE GetProcessesBySessionId
    @SessionId NVARCHAR(100)
AS
BEGIN
    SELECT
        p.Id, p.SessionId, p.SortOrder, p.Title, p.Description,
        p.FlowDiagram, p.AiEnhancedDescription, p.AiEnhancedFlowDiagram,
        p.Status, p.CreatedAt, p.UpdatedAt,
        (SELECT COUNT(*) FROM ProcessActivities pa WHERE pa.ProcessId = p.Id) AS ActivitiesCount
    FROM DocumentProcesses p
    WHERE p.SessionId = @SessionId
    ORDER BY p.SortOrder;
END
GO

-- ============================================================
-- SP: GetActivityWithDetails
-- ============================================================
IF EXISTS (SELECT 1 FROM sys.procedures WHERE name = 'GetActivityWithDetails')
    DROP PROCEDURE GetActivityWithDetails;
GO

CREATE PROCEDURE GetActivityWithDetails
    @ActivityId INT
AS
BEGIN
    -- Activity base data
    SELECT
        a.Id, a.ProcessId, a.ActivityCode, a.Title, a.Role, a.Inputs, a.Outputs,
        a.Description, a.IntegrationPoints, a.ReportingRequirements, a.Notes,
        a.SortOrder, a.AiEnhancedData, a.Status, a.CreatedAt, a.UpdatedAt
    FROM ProcessActivities a
    WHERE a.Id = @ActivityId;

    -- Business rules
    SELECT Id, ActivityId, RuleCode, RuleText, SortOrder
    FROM ActivityBusinessRules
    WHERE ActivityId = @ActivityId
    ORDER BY SortOrder;

    -- Screen fields
    SELECT Id, ActivityId, FieldCode, FieldTitle, FieldType, IsMandatory, Notes, LinkedMessageCodes, SortOrder
    FROM ActivityScreenFields
    WHERE ActivityId = @ActivityId
    ORDER BY SortOrder;

    -- System messages
    SELECT Id, ActivityId, MessageCode, MessageText, MessageType, Channel, SortOrder
    FROM ActivitySystemMessages
    WHERE ActivityId = @ActivityId
    ORDER BY SortOrder;
END
GO

-- ============================================================
-- SP: UpdateProcessSortOrder
-- ============================================================
IF EXISTS (SELECT 1 FROM sys.procedures WHERE name = 'UpdateProcessSortOrder')
    DROP PROCEDURE UpdateProcessSortOrder;
GO

CREATE PROCEDURE UpdateProcessSortOrder
    @SessionId NVARCHAR(100),
    @ProcessIdsJson NVARCHAR(MAX)
AS
BEGIN
    DECLARE @ProcessIds TABLE (Id INT, SortOrder INT);

    INSERT INTO @ProcessIds (Id, SortOrder)
    SELECT value, ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1
    FROM STRING_SPLIT(@ProcessIdsJson, ',');

    UPDATE p
    SET p.SortOrder = ps.SortOrder,
        p.UpdatedAt = GETDATE()
    FROM DocumentProcesses p
    INNER JOIN @ProcessIds ps ON p.Id = ps.Id
    WHERE p.SessionId = @SessionId;
END
GO

-- ============================================================
-- SP: UpdateActivitySortOrder
-- ============================================================
IF EXISTS (SELECT 1 FROM sys.procedures WHERE name = 'UpdateActivitySortOrder')
    DROP PROCEDURE UpdateActivitySortOrder;
GO

CREATE PROCEDURE UpdateActivitySortOrder
    @ProcessId INT,
    @ActivityIdsJson NVARCHAR(MAX)
AS
BEGIN
    DECLARE @ActivityIds TABLE (Id INT, SortOrder INT);

    INSERT INTO @ActivityIds (Id, SortOrder)
    SELECT value, ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1
    FROM STRING_SPLIT(@ActivityIdsJson, ',');

    UPDATE a
    SET a.SortOrder = ais.SortOrder,
        a.UpdatedAt = GETDATE()
    FROM ProcessActivities a
    INNER JOIN @ActivityIds ais ON a.Id = ais.Id
    WHERE a.ProcessId = @ProcessId;
END
GO

PRINT 'Migration 008_ProcessStoredProcedures completed successfully';
