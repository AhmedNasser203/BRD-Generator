using Dapper;
using Microsoft.Data.SqlClient;
using DocumentAiGenerator.Models;
using System.Data;
using System.Text.Json;

namespace DocumentAiGenerator.Repositories
{
    public class GeneratedDocumentRepository
    {
        
        private readonly string _connectionString;
        private readonly ILogger<GeneratedDocumentRepository> _logger;

        public GeneratedDocumentRepository(string connectionString, ILogger<GeneratedDocumentRepository> logger)
        {
            _connectionString = connectionString;
            _logger = logger;
        }
        public async Task<Guid> SaveDocumentInitialDataAsync(string sessionId, string userId, StartSessionRequest request)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                var sql = @"
                    INSERT INTO GeneratedDocuments (
                        Id,
                        SessionId,
                        UserId,
                        TemplateId,
                        Title,
                        [Content],
                        Format,
                        FileSize,
                        Status,
                        IsActive,
                        Version,
                        DownloadCount,
                        GeneratedAt)
                    VALUES (
                        @Id,
                        @SessionId,
                        @UserId,
                        @TemplateId,
                        @Title,
                        @Content,
                        @Format,
                        @FileSize,
                        @Status,
                        @IsActive,
                        @Version,
                        @DownloadCount,
                        @GeneratedAt
                    )";

                var documentId = Guid.NewGuid();
                var parameters = new
                {
                    Id = documentId,
                    SessionId = sessionId,
                    UserId = userId,
                    TemplateId = request.TemplateId,
                    Title = request.ProjectName,
                    Content = "",
                    Format = "markdown",
                    FileSize = 0L,
                    Status = 1,
                    IsActive = true,
                    Version = 1,
                    DownloadCount = 0,
                    GeneratedAt = DateTime.UtcNow
                };

                await connection.ExecuteAsync(sql, parameters);
                await SaveSctionsInitialDataAsync(documentId, request);
                return documentId;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving generated document");
                throw;
            }
        }
        private async Task SaveSctionsInitialDataAsync(Guid documentId, StartSessionRequest request)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                const string sql = @"
                INSERT INTO GeneratedSections 
                (
                    GeneratedDocumentsId, 
                    SectionId, 
                    GeneratedContent, 
                    GeneratedAt 
                    )
                OUTPUT INSERTED.Id
                VALUES (@GeneratedDocumentsId, @SectionId, @GeneratedContent, @GeneratedAt)";

                foreach (var sectionId in request.SelectedSectionIds)
                {
                    await connection.ExecuteAsync(sql, new
                    {
                        GeneratedDocumentsId = documentId,
                        SectionId = sectionId,
                        GeneratedContent = "",
                        GeneratedAt = DateTime.UtcNow
                    });

                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving generated document");
                throw;
            }
        }
        public async Task<int> SaveFieldIntialDataAsync(int fieldId, string fieldValue, int sectionId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                await connection.OpenAsync();

                var parameters = new DynamicParameters();
                parameters.Add("@FieldId", fieldId, DbType.Int32);
                parameters.Add("@FieldValue", fieldValue, DbType.String);
                parameters.Add("@SectionId", sectionId, DbType.Int32);

                var result = await connection.QuerySingleAsync<int>(
                    "dbo.GeneratedFields_Create",
                    parameters,
                    commandType: CommandType.StoredProcedure
                );

                return result;
            }
            catch (SqlException ex)
            {
                // Log the exception (you might want to use ILogger here)
                throw new InvalidOperationException($"Database error occurred while creating generated field: {ex.Message}", ex);
            }
            catch (Exception ex)
            {
                // Log the exception
                throw new InvalidOperationException($"An error occurred while creating generated field: {ex.Message}", ex);
            }
        }
        public async Task<IEnumerable<GeneratedDocumentFieldDto>> GetGeneratedFieldsAsync(string sessionId)
        {
            if (string.IsNullOrWhiteSpace(sessionId))
                throw new ArgumentException("Session ID cannot be null or empty", nameof(sessionId));

            try
            {
                using var connection = new SqlConnection(_connectionString);
                await connection.OpenAsync();

                var parameters = new DynamicParameters();
                parameters.Add("@SessionId", sessionId, DbType.String, size: 100);

                var result = await connection.QueryAsync<GeneratedDocumentFieldDto>(
                    "dbo.[GeneratedDocuments_GetGeneratedFields]",
                    parameters,
                    commandType: CommandType.StoredProcedure
                );

                // Heal legacy rows that were stored before the write-side wrapper fix.
                foreach (var f in result)
                {
                    if (!string.IsNullOrEmpty(f.AiEnhancedValue))
                        f.AiEnhancedValue = SanitizeEnhancedValue(f.AiEnhancedValue);
                }
                return result;
            }
            catch (SqlException ex)
            {
                throw new InvalidOperationException($"Database error occurred while retrieving generated fields: {ex.Message}", ex);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"An error occurred while retrieving generated fields: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Updates the AiEnhancedValue for a single GeneratedField
        /// </summary>
        /// <param name="generatedFieldId">The ID of the GeneratedField to update</param>
        /// <param name="aiEnhancedValue">The new AI enhanced value</param>
        /// <returns>True if the update was successful, false if no record was found</returns>
        public async Task<bool> UpdateGeneratedFieldAiEnhancedValueAsync(int generatedFieldId, string aiEnhancedValue)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                await connection.OpenAsync();

                var parameters = new DynamicParameters();
                parameters.Add("@GeneratedFieldId", generatedFieldId, DbType.Int32);
                parameters.Add("@AiEnhancedValue", aiEnhancedValue, DbType.String);

                var sql = @"
                    UPDATE dbo.GeneratedFields 
                    SET AiEnhancedValue = @AiEnhancedValue
                    WHERE Id = @GeneratedFieldId";

                var rowsAffected = await connection.ExecuteAsync(sql, parameters);
                return rowsAffected > 0;
            }
            catch (SqlException ex)
            {
                throw new InvalidOperationException($"Database error occurred while updating AI enhanced value: {ex.Message}", ex);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"An error occurred while updating AI enhanced value: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// Updates the Content and auto-increments Version for a GeneratedDocument
        /// </summary>
        /// <param name="documentId">The ID of the GeneratedDocument to update</param>
        /// <param name="content">The new content</param>
        /// <returns>True if the update was successful, false if no record was found</returns>
        public async Task<bool> UpdateGeneratedDocumentContentAndVersionAsync(Guid documentId, string content)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                await connection.OpenAsync();

                var parameters = new DynamicParameters();
                parameters.Add("@Id", documentId, DbType.Guid);
                parameters.Add("@Content", content, DbType.String);

                var rowsAffected = await connection.QuerySingleAsync<int>(
                    "dbo.GeneratedDocuments_UpdateContentAndVersion",
                    parameters,
                    commandType: CommandType.StoredProcedure
                );

                return rowsAffected > 0;
            }
            catch (SqlException ex)
            {
                throw new InvalidOperationException($"Database error occurred while updating document content: {ex.Message}", ex);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"An error occurred while updating document content: {ex.Message}", ex);
            }
        }
        
        public async Task<Guid> SaveDocumentAsync(string sessionId, string title, string content, string format, string sectionMapping)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                var sql = @"
                    INSERT INTO GeneratedDocuments (Id, SessionId, DocumentTitle, DocumentContent,
                                                   DocumentFormat, DocumentSize, SectionMapping, GeneratedAt)
                    VALUES (@Id, @SessionId, @DocumentTitle, @DocumentContent,
                            @DocumentFormat, @DocumentSize, @SectionMapping, @GeneratedAt)";

                var documentId = Guid.NewGuid();
                var parameters = new
                {
                    Id = documentId,
                    SessionId = sessionId,
                    DocumentTitle = title,
                    DocumentContent = content,
                    DocumentFormat = format,
                    DocumentSize = System.Text.Encoding.UTF8.GetByteCount(content),
                    SectionMapping = sectionMapping,
                    GeneratedAt = DateTime.UtcNow
                };

                await connection.ExecuteAsync(sql, parameters);
                return documentId;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving generated document");
                throw;
            }
        }

        public async Task<GeneratedDocument> GetDocumentAsync(Guid documentId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);

                var sql = @"
                    SELECT Content, Format 
                    FROM GeneratedDocuments 
                    WHERE Id = @DocumentId";

                var document = await connection.QuerySingleOrDefaultAsync<GeneratedDocument>(sql,
                    new { DocumentId = documentId });


                return document;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving document {DocumentId}", documentId);
                throw;
            }
        }

        public async Task<GeneratedDocument> GetDocumentBySessionIdAsync(string sessionId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                var document = await connection.QueryFirstOrDefaultAsync<GeneratedDocument>(
                     "[dbo].[GeneratedDocuments_GetDocument]",
                     new { SessionId = sessionId },
                     commandType: CommandType.StoredProcedure);
                return document;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving document {SessionId}", sessionId);
                throw;
            }
        }

        // T033: Save binary DOCX/PDF bytes to FileBytes column (US2)
        public async Task<bool> SaveDocumentBytesAsync(Guid documentId, byte[] fileBytes, string format, long fileSize)
        {
            const string sql = @"
                UPDATE GeneratedDocuments
                SET FileBytes  = @FileBytes,
                    FileFormat = @FileFormat,
                    FileSize   = @FileSize,
                    GeneratedAt = GETDATE()
                WHERE Id = @DocumentId";

            try
            {
                using var connection = new SqlConnection(_connectionString);
                var rows = await connection.ExecuteAsync(sql, new
                {
                    DocumentId = documentId,
                    FileBytes  = fileBytes,
                    FileFormat = format,
                    FileSize   = fileSize
                });
                return rows > 0;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving document bytes for document {DocumentId}", documentId);
                return false;
            }
        }

        // T033: Retrieve binary file content from FileBytes column
        public async Task<(byte[]? Bytes, string? Format)?> GetDocumentBytesAsync(Guid documentId)
        {
            const string sql = "SELECT FileBytes, FileFormat FROM GeneratedDocuments WHERE Id = @DocumentId";

            try
            {
                using var connection = new SqlConnection(_connectionString);
                var result = await connection.QueryFirstOrDefaultAsync<dynamic>(sql, new { DocumentId = documentId });
                if (result == null) return null;
                return ((byte[]?)result.FileBytes, (string?)result.FileFormat);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving document bytes for document {DocumentId}", documentId);
                return null;
            }
        }

        // ── Wizard Document Builder (002) ─────────────────────────────────────

        /// <summary>
        /// Fetch a single GeneratedField row by its primary key, joined with Fields metadata.
        /// Used by ChatService.UpdateFieldAsync to obtain DataProcessingTypeId for re-queuing AI.
        /// </summary>
        public async Task<GeneratedDocumentFieldDto?> GetGeneratedFieldByIdAsync(int generatedFieldId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                var sql = @"
                    SELECT gf.Id AS GeneratedFieldId,
                           gf.FieldId,
                           gd.SessionId,
                           gf.FieldValue,
                           gf.AiEnhancedValue,
                           gf.AiProcessingStatus,
                           gf.SectionId,
                           f.DisplayName,
                           f.Prompt,
                           f.ContentTemplate,
                           f.DataProcessingTypeId
                    FROM GeneratedFields gf
                    INNER JOIN Fields f ON gf.FieldId = f.Id
                    INNER JOIN GeneratedDocuments gd ON gf.GeneratedDocumentsId = gd.Id
                    WHERE gf.Id = @GeneratedFieldId";

                return await connection.QueryFirstOrDefaultAsync<GeneratedDocumentFieldDto>(sql, new { GeneratedFieldId = generatedFieldId });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching GeneratedField {GeneratedFieldId}", generatedFieldId);
                throw;
            }
        }

        /// <summary>
        /// Get all generated fields for a specific section within a session,
        /// including AiProcessingStatus for live preview assembly.
        /// </summary>
        public async Task<IEnumerable<GeneratedDocumentFieldDto>> GetFieldsBySectionAsync(string sessionId, int sectionId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                var sql = @"
                    SELECT
                        gf.Id            AS GeneratedFieldId,
                        gf.FieldId,
                        gd.SessionId,
                        gf.FieldValue,
                        gf.AiEnhancedValue,
                        gf.AiProcessingStatus,
                        gf.AiContradictions,
                        gf.AiSuggestions,
                        gf.ProcessedAt,
                        gf.SectionId,
                        gf.ValueSource,
                        f.DisplayName,
                        f.Prompt,
                        f.ContentTemplate,
                        f.DataProcessingTypeId,
                        gd.Id AS GeneratedDocumentsId,
                        gd.TemplateId,
                        s.DisplayName AS SectionName,
                        s.Code AS SectionCode
                    FROM GeneratedFields gf
                    INNER JOIN Fields f ON gf.FieldId = f.Id
                    INNER JOIN GeneratedDocuments gd ON gf.GeneratedDocumentsId = gd.Id
                    INNER JOIN Sections s ON gf.SectionId = s.Id
                    WHERE gd.SessionId = @SessionId AND gf.SectionId = @SectionId
                    ORDER BY f.SortOrder";

                var rows = (await connection.QueryAsync<GeneratedDocumentFieldDto>(sql, new { SessionId = sessionId, SectionId = sectionId })).ToList();
                foreach (var f in rows)
                {
                    if (!string.IsNullOrEmpty(f.AiEnhancedValue))
                    {
                        var before = f.AiEnhancedValue;
                        f.AiEnhancedValue = SanitizeEnhancedValue(f.AiEnhancedValue);
                        if (!ReferenceEquals(before, f.AiEnhancedValue) && before.Length != f.AiEnhancedValue.Length)
                            _logger.LogInformation("Sanitized wrapper JSON on field {FieldId} ({Before}b → {After}b)", f.FieldId, before.Length, f.AiEnhancedValue.Length);
                    }
                }
                return rows;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving fields by section {SectionId} for session {SessionId}", sectionId, sessionId);
                throw;
            }
        }

        /// <summary>
        /// Bulk-save field values for a whole section at once.
        /// Creates or updates GeneratedFields rows for each fieldId→value pair.
        /// Load GeneratedFields for a section with full metadata (Prompt, DataProcessingTypeId).
        /// Used by Phase 2 of Describe & Generate to feed BackgroundAiProcessor.
        /// </summary>
        /// <summary>
        /// One GeneratedFields row by session + template field id. The enhance endpoint receives only the
        /// field id, while every write path (status, AI result) is keyed by GeneratedFields.Id.
        /// </summary>
        public async Task<GeneratedDocumentFieldDto?> GetGeneratedFieldAsync(string sessionId, int fieldId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                const string sql = @"
                    SELECT TOP 1 gf.Id as GeneratedFieldId, gf.FieldId, gd.SessionId,
                           gf.FieldValue, f.DisplayName, f.Prompt, f.ContentTemplate,
                           f.DataProcessingTypeId, gf.GeneratedDocumentsId,
                           gd.TemplateId, gf.AiProcessingStatus, gf.SectionId,
                           s.DisplayName as SectionName, s.Code as SectionCode,
                           f.FieldType, f.FieldOptions
                    FROM GeneratedFields gf
                    INNER JOIN Fields f ON gf.FieldId = f.Id
                    INNER JOIN GeneratedDocuments gd ON gf.GeneratedDocumentsId = gd.Id
                    INNER JOIN Sections s ON f.SectionId = s.Id
                    WHERE gd.SessionId = @SessionId AND gf.FieldId = @FieldId
                    ORDER BY gf.Id DESC";

                var dto = await connection.QueryFirstOrDefaultAsync<GeneratedDocumentFieldDto>(
                    sql, new { SessionId = sessionId, FieldId = fieldId });

                if (dto != null) PopulateColumnsFromFieldOptions(dto);
                return dto;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading generated field {FieldId} for session {SessionId}", fieldId, sessionId);
                return null;
            }
        }

        public async Task<List<GeneratedDocumentFieldDto>> GetSectionFieldsWithMetadataAsync(string sessionId, int sectionId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                const string sql = @"
                    SELECT gf.Id as GeneratedFieldId, gf.FieldId, gd.SessionId,
                           gf.FieldValue, f.DisplayName, f.Prompt, f.ContentTemplate,
                           f.DataProcessingTypeId, gf.GeneratedDocumentsId,
                           gd.TemplateId, gf.AiProcessingStatus, gf.SectionId,
                           s.DisplayName as SectionName, s.Code as SectionCode,
                           f.FieldType, f.FieldOptions
                    FROM GeneratedFields gf
                    INNER JOIN Fields f ON gf.FieldId = f.Id
                    INNER JOIN GeneratedDocuments gd ON gf.GeneratedDocumentsId = gd.Id
                    INNER JOIN Sections s ON f.SectionId = s.Id
                    WHERE gd.SessionId = @SessionId AND f.SectionId = @SectionId";

                var result = (await connection.QueryAsync<GeneratedDocumentFieldDto>(sql, new
                {
                    SessionId = sessionId,
                    SectionId = sectionId
                })).ToList();

                // Parse FieldOptions JSON → Columns for structured field types
                foreach (var dto in result)
                    PopulateColumnsFromFieldOptions(dto);

                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading section fields with metadata for session {SessionId}, section {SectionId}", sessionId, sectionId);
                return new List<GeneratedDocumentFieldDto>();
            }
        }

        /// <summary>
        /// Returns the mapping of fieldId → generatedFieldId.
        /// </summary>
        /// <param name="keepSourceFieldIds">006: fields whose content is unchanged in meaning; they keep their current ValueSource.</param>
        public async Task<Dictionary<int, int>> SaveSectionFieldsAsync(
            string sessionId, int sectionId, Guid documentId, Dictionary<int, string> fieldValues,
            IReadOnlySet<int>? keepSourceFieldIds = null)
        {
            var result = new Dictionary<int, int>();
            try
            {
                using var connection = new SqlConnection(_connectionString);
                await connection.OpenAsync();

                // Resolve the GeneratedSectionId (FK required by GeneratedFields)
                var generatedSectionId = await connection.QueryFirstOrDefaultAsync<int?>(
                    "SELECT Id FROM GeneratedSections WHERE GeneratedDocumentsId = @DocumentId AND SectionId = @SectionId",
                    new { DocumentId = documentId, SectionId = sectionId });

                if (generatedSectionId == null)
                    throw new InvalidOperationException(
                        $"GeneratedSections row not found for DocumentId={documentId}, SectionId={sectionId}");

                foreach (var (fieldId, value) in fieldValues)
                {
                    // Upsert: update if exists, insert otherwise
                    // GeneratedFields has no SessionId column — match via GeneratedDocumentsId
                    var upsertSql = @"
                        IF EXISTS (SELECT 1 FROM GeneratedFields WHERE GeneratedDocumentsId = @DocumentId AND FieldId = @FieldId)
                        BEGIN
                            -- 006: a changed value becomes BA-owned; an unchanged one keeps its source (e.g. agent-drafted)
                            UPDATE GeneratedFields
                            SET ValueSource = CASE
                                    WHEN @KeepSource = 1 OR ISNULL(FieldValue, N'') = ISNULL(@FieldValue, N'') THEN ValueSource
                                    ELSE N'ba_edited'
                                END,
                                FieldValue = @FieldValue,
                                AiEnhancedValue = NULL,
                                AiProcessingStatus = 0,
                                ProcessedAt = NULL,
                                SectionId = @SectionId
                            WHERE GeneratedDocumentsId = @DocumentId AND FieldId = @FieldId;
                            SELECT Id FROM GeneratedFields WHERE GeneratedDocumentsId = @DocumentId AND FieldId = @FieldId;
                        END
                        ELSE
                        BEGIN
                            INSERT INTO GeneratedFields (FieldId, FieldValue, AiProcessingStatus, SectionId, GeneratedDocumentsId, GeneratedSectionId, GeneratedAt, ValueSource)
                            OUTPUT INSERTED.Id
                            VALUES (@FieldId, @FieldValue, 0, @SectionId, @DocumentId, @GeneratedSectionId, GETUTCDATE(),
                                    CASE WHEN ISNULL(@FieldValue, N'') = N'' THEN NULL ELSE N'ba_edited' END);
                        END";

                    var generatedFieldId = await connection.QuerySingleAsync<int>(upsertSql, new
                    {
                        FieldId = fieldId,
                        FieldValue = value,
                        SectionId = sectionId,
                        DocumentId = documentId,
                        GeneratedSectionId = generatedSectionId.Value,
                        KeepSource = keepSourceFieldIds?.Contains(fieldId) == true ? 1 : 0
                    });

                    result[fieldId] = generatedFieldId;
                }

                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving section fields for section {SectionId}, session {SessionId}", sectionId, sessionId);
                throw;
            }
        }

        /// <summary>
        /// 006: writes values drafted by the conversation builder. Only fields that are empty or were drafted by the agent
        /// are written; BA-owned content is left untouched and its field ids are returned so the drafts can be offered
        /// as proposals instead.
        /// </summary>
        /// <param name="emptyFieldIds">Fields whose current value carries no content; they are written even when BA-owned.</param>
        public async Task<List<int>> SaveAgentSectionFieldsAsync(
            string sessionId, int sectionId, Guid documentId, Dictionary<int, string> fieldValues,
            IReadOnlySet<int>? emptyFieldIds = null)
        {
            var skipped = new List<int>();
            try
            {
                using var connection = new SqlConnection(_connectionString);
                await connection.OpenAsync();

                var generatedSectionId = await connection.QueryFirstOrDefaultAsync<int?>(
                    "SELECT Id FROM GeneratedSections WHERE GeneratedDocumentsId = @DocumentId AND SectionId = @SectionId",
                    new { DocumentId = documentId, SectionId = sectionId });

                if (generatedSectionId == null)
                    throw new InvalidOperationException(
                        $"GeneratedSections row not found for DocumentId={documentId}, SectionId={sectionId}");

                const string upsertSql = @"
                    IF EXISTS (SELECT 1 FROM GeneratedFields WHERE GeneratedDocumentsId = @DocumentId AND FieldId = @FieldId)
                    BEGIN
                        UPDATE GeneratedFields
                        SET FieldValue = @FieldValue,
                            ValueSource = N'agent',
                            AiEnhancedValue = NULL,
                            AiProcessingStatus = 0,
                            ProcessedAt = NULL,
                            SectionId = @SectionId
                        WHERE GeneratedDocumentsId = @DocumentId AND FieldId = @FieldId
                          AND (ValueSource = N'agent' OR ISNULL(FieldValue, N'') = N'' OR @TreatAsEmpty = 1);
                        SELECT @@ROWCOUNT;
                    END
                    ELSE
                    BEGIN
                        INSERT INTO GeneratedFields (FieldId, FieldValue, AiProcessingStatus, SectionId, GeneratedDocumentsId, GeneratedSectionId, GeneratedAt, ValueSource)
                        VALUES (@FieldId, @FieldValue, 0, @SectionId, @DocumentId, @GeneratedSectionId, GETUTCDATE(), N'agent');
                        SELECT 1;
                    END";

                foreach (var (fieldId, value) in fieldValues)
                {
                    var written = await connection.QuerySingleAsync<int>(upsertSql, new
                    {
                        FieldId = fieldId,
                        FieldValue = value,
                        SectionId = sectionId,
                        DocumentId = documentId,
                        GeneratedSectionId = generatedSectionId.Value,
                        TreatAsEmpty = emptyFieldIds?.Contains(fieldId) == true ? 1 : 0
                    });
                    if (written == 0) skipped.Add(fieldId);
                }

                return skipped;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving agent-drafted fields for section {SectionId}, session {SessionId}", sectionId, sessionId);
                throw;
            }
        }

        /// <summary>
        /// Update a single field's value and reset its AI processing status to pending.
        /// </summary>
        public async Task<bool> UpdateFieldValueAsync(int generatedFieldId, string newValue)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                var sql = @"
                    UPDATE GeneratedFields
                    SET ValueSource = CASE
                            WHEN ISNULL(FieldValue, N'') = ISNULL(@FieldValue, N'') THEN ValueSource
                            ELSE N'ba_edited'
                        END,
                        FieldValue = @FieldValue,
                        AiEnhancedValue = NULL,
                        AiProcessingStatus = 0,
                        ProcessedAt = NULL
                    WHERE Id = @GeneratedFieldId";

                var rows = await connection.ExecuteAsync(sql, new { GeneratedFieldId = generatedFieldId, FieldValue = newValue });
                return rows > 0;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating field value for GeneratedField {GeneratedFieldId}", generatedFieldId);
                throw;
            }
        }

        /// <summary>
        /// Update the AiProcessingStatus (and optionally ProcessedAt) for a single generated field.
        /// Status: 0=pending, 1=processing, 2=complete, 3=failed
        /// </summary>
        public async Task<bool> UpdateFieldAiStatusAsync(int generatedFieldId, int status, DateTime? processedAt = null)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                var sql = @"
                    UPDATE GeneratedFields
                    SET AiProcessingStatus = @Status,
                        ProcessedAt = @ProcessedAt
                    WHERE Id = @GeneratedFieldId";

                var rows = await connection.ExecuteAsync(sql, new
                {
                    GeneratedFieldId = generatedFieldId,
                    Status = status,
                    ProcessedAt = processedAt
                });
                return rows > 0;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating AI status for GeneratedField {GeneratedFieldId}", generatedFieldId);
                throw;
            }
        }

        /// <summary>
        /// Update AiEnhancedValue and AiProcessingStatus in a single statement.
        /// Used by BackgroundAiProcessor when n8n returns a successful result.
        /// </summary>
        public async Task<bool> UpdateFieldAiResultAsync(
            int generatedFieldId,
            string enhancedValue,
            int status,
            DateTime processedAt,
            string? aiContradictions = null,
            string? aiSuggestions = null)
        {
            try
            {
                // Defensive sanitation: if the upstream parser missed an envelope and
                // we're about to persist a stringified `{"enhancedValue": "..."}` wrapper,
                // unwrap it here so the DB never stores the raw AI orchestration object.
                enhancedValue = SanitizeEnhancedValue(enhancedValue);

                using var connection = new SqlConnection(_connectionString);
                var sql = @"
                    UPDATE GeneratedFields
                    SET AiEnhancedValue     = @EnhancedValue,
                        AiProcessingStatus  = @Status,
                        ProcessedAt         = @ProcessedAt,
                        AiContradictions    = @AiContradictions,
                        AiSuggestions       = @AiSuggestions
                    WHERE Id = @GeneratedFieldId";

                var rows = await connection.ExecuteAsync(sql, new
                {
                    GeneratedFieldId = generatedFieldId,
                    EnhancedValue = enhancedValue,
                    Status = status,
                    ProcessedAt = processedAt,
                    AiContradictions = aiContradictions,
                    AiSuggestions = aiSuggestions
                });
                return rows > 0;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating AI result for GeneratedField {GeneratedFieldId}", generatedFieldId);
                throw;
            }
        }

        // Last-line-of-defense unwrap. Walks down through up to three layers of:
        //   {"enhancedValue": "..."}  /  [{ ...wrapper... }]  /  {"output": "..."}  /  {"data": {...}}
        // Returns the underlying string content, or — when JSON parsing fails — falls back to a regex
        // extraction of the inner enhancedValue/output text so malformed AI envelopes never leak into the UI.
        // Public so read paths can heal legacy rows that were stored before the write-side fix.
        public static string SanitizeEnhancedValue(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return value;
            var trimmed = value.TrimStart();
            if (!trimmed.StartsWith('{') && !trimmed.StartsWith('[')) return value;

            for (var depth = 0; depth < 3; depth++)
            {
                JsonDocument? doc;
                try { doc = JsonDocument.Parse(value); }
                catch
                {
                    // Parser bailed — fall back to regex extraction so we still strip the wrapper.
                    return ExtractWrapperByRegex(value) ?? value;
                }
                using (doc)
                {
                    var root = doc.RootElement;
                    if (root.ValueKind == JsonValueKind.Array && root.GetArrayLength() > 0)
                    {
                        // Only envelope arrays such as [{"output": ...}] are unwrapped. A real list or table (strings, or
                        // row objects) must stay intact: unwrapping it kept only the first row in exports and saved values.
                        var first = root[0];
                        if (first.ValueKind == JsonValueKind.Object &&
                            (first.TryGetProperty("enhancedValue", out _) || first.TryGetProperty("output", out _) || first.TryGetProperty("data", out _)))
                        {
                            value = first.GetRawText();
                            continue;
                        }
                        return value;
                    }
                    if (root.ValueKind != JsonValueKind.Object) return value;

                    if (root.TryGetProperty("enhancedValue", out var ev))
                    {
                        if (ev.ValueKind == JsonValueKind.String) return ev.GetString() ?? value;
                        return ev.GetRawText();
                    }
                    if (root.TryGetProperty("output", out var op))
                    {
                        if (op.ValueKind == JsonValueKind.String)
                        {
                            var s = op.GetString() ?? "";
                            var st = s.TrimStart();
                            if (st.StartsWith('{') || st.StartsWith('['))
                            { value = s; continue; }
                            return s;
                        }
                        if (op.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                        { value = op.GetRawText(); continue; }
                    }
                    if (root.TryGetProperty("data", out var data) &&
                        data.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                    { value = data.GetRawText(); continue; }
                    return value;
                }
            }
            return value;
        }

        // Regex fallback for malformed JSON envelopes. AI agents occasionally emit JSON that has
        // unescaped quotes or stray control chars inside the enhancedValue string; JsonDocument.Parse
        // rejects those, so we extract the value with a non-greedy regex tolerant of newlines.
        // Returns null if no recognized wrapper key is found.
        private static string? ExtractWrapperByRegex(string raw)
        {
            // Try enhancedValue first, then output. Both can contain escaped quotes inside.
            foreach (var key in new[] { "enhancedValue", "output" })
            {
                var pattern = "\"" + key + "\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"";
                var m = System.Text.RegularExpressions.Regex.Match(raw, pattern,
                    System.Text.RegularExpressions.RegexOptions.Singleline);
                if (m.Success)
                {
                    var inner = m.Groups[1].Value;
                    // Decode JSON string escapes manually since we extracted via regex.
                    inner = inner
                        .Replace("\\n", "\n")
                        .Replace("\\r", "\r")
                        .Replace("\\t", "\t")
                        .Replace("\\\"", "\"")
                        .Replace("\\\\", "\\");
                    return inner;
                }
            }
            return null;
        }

        /// <summary>
        /// Get counts of GeneratedFields by AiProcessingStatus for a session.
        /// Returns dictionary: { 0: pending, 1: processing, 2: complete, 3: failed }
        /// </summary>
        public async Task<Dictionary<int, int>> GetAiProcessingCountsAsync(string sessionId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                var sql = @"
                    SELECT gf.AiProcessingStatus, COUNT(*) AS Cnt
                    FROM GeneratedFields gf
                    INNER JOIN GeneratedDocuments gd ON gf.GeneratedDocumentsId = gd.Id
                    WHERE gd.SessionId = @SessionId
                    GROUP BY gf.AiProcessingStatus";

                var rows = await connection.QueryAsync<dynamic>(sql, new { SessionId = sessionId });
                var result = new Dictionary<int, int> { { 0, 0 }, { 1, 0 }, { 2, 0 }, { 3, 0 } };
                foreach (var row in rows)
                    result[(int)row.AiProcessingStatus] = (int)row.Cnt;
                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting AI processing counts for session {SessionId}", sessionId);
                throw;
            }
        }

        /// <summary>
        /// Get all generated fields for preview assembly, ordered by section and field sort order.
        /// </summary>
        public async Task<IEnumerable<dynamic>> GetAllFieldsForPreviewAsync(string sessionId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                var sql = @"
                    SELECT
                        gf.Id AS GeneratedFieldId,
                        gf.FieldId,
                        gf.FieldValue,
                        gf.AiEnhancedValue,
                        gf.AiProcessingStatus,
                        gf.SectionId,
                        f.DisplayName,
                        f.FieldType,
                        f.SortOrder AS FieldSortOrder,
                        f.ContentTemplate,
                        s.DisplayName AS SectionName,
                        s.SortOrder AS SectionSortOrder,
                        s.Code AS SectionCode
                    FROM GeneratedFields gf
                    INNER JOIN Fields f ON gf.FieldId = f.Id
                    INNER JOIN GeneratedDocuments gd ON gf.GeneratedDocumentsId = gd.Id
                    INNER JOIN Sections s ON gf.SectionId = s.Id
                    WHERE gd.SessionId = @SessionId
                    ORDER BY s.SortOrder, f.SortOrder";

                return await connection.QueryAsync<dynamic>(sql, new { SessionId = sessionId });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving all fields for preview, session {SessionId}", sessionId);
                throw;
            }
        }

        public async Task<GeneratedDocumentFieldDto?> GetGeneratedFieldWithMetadataAsync(int generatedFieldId)
        {
            try
            {
                using var connection = new SqlConnection(_connectionString);
                const string sql = @"
                    SELECT gf.Id as GeneratedFieldId, gf.FieldId, gd.SessionId,
                           gf.FieldValue, gf.AiEnhancedValue, gf.AiProcessingStatus, gf.SectionId,
                           f.DisplayName, f.Prompt, f.ContentTemplate,
                           f.DataProcessingTypeId, gf.GeneratedDocumentsId,
                           gd.TemplateId, s.DisplayName as SectionName, s.Code as SectionCode,
                           f.FieldType, f.FieldOptions
                    FROM GeneratedFields gf
                    INNER JOIN Fields f ON gf.FieldId = f.Id
                    INNER JOIN GeneratedDocuments gd ON gf.GeneratedDocumentsId = gd.Id
                    INNER JOIN Sections s ON f.SectionId = s.Id
                    WHERE gf.Id = @GeneratedFieldId";

                var dto = await connection.QueryFirstOrDefaultAsync<GeneratedDocumentFieldDto>(
                    sql, new { GeneratedFieldId = generatedFieldId });

                if (dto != null) PopulateColumnsFromFieldOptions(dto);
                return dto;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading generated field {GeneratedFieldId}", generatedFieldId);
                return null;
            }
        }

        public async Task<int?> GetGeneratedSectionIdAsync(Guid documentId, int sectionId)
        {
            using var connection = new SqlConnection(_connectionString);
            return await connection.QueryFirstOrDefaultAsync<int?>(
                "SELECT Id FROM GeneratedSections WHERE GeneratedDocumentsId = @DocumentId AND SectionId = @SectionId",
                new { DocumentId = documentId, SectionId = sectionId });
        }

        /// <summary>
        /// Saves DynamicField procedure instances as GeneratedField rows.
        /// Each procedure is a dictionary of sub-field code → value.
        /// Returns the number of sub-field values saved.
        /// </summary>
        public async Task<int> SaveDynamicProcedureInstancesAsync(
            Guid documentId,
            int parentGeneratedFieldId,
            int sectionId,
            int generatedSectionId,
            IList<FieldDto> dynamicSubFields,
            IList<Dictionary<string, string>> procedureInstances)
        {
            int saved = 0;
            try
            {
                using var connection = new SqlConnection(_connectionString);
                await connection.OpenAsync();

                // Build code → id AND displayName → id lookups so AI can use either key convention
                var codeToId = dynamicSubFields.ToDictionary(
                    df => df.FieldCode, df => df.Id, StringComparer.OrdinalIgnoreCase);
                var nameToId = dynamicSubFields
                    .Where(df => !string.IsNullOrWhiteSpace(df.DisplayName))
                    .ToDictionary(df => df.DisplayName, df => df.Id, StringComparer.OrdinalIgnoreCase);

                foreach (var procedure in procedureInstances)
                {
                    foreach (var kv in procedure)
                    {
                        if (!codeToId.TryGetValue(kv.Key, out var dynFieldId) &&
                            !nameToId.TryGetValue(kv.Key, out dynFieldId)) continue;
                        if (string.IsNullOrWhiteSpace(kv.Value)) continue;

                        await connection.ExecuteAsync(@"
                            INSERT INTO GeneratedFields
                                (FieldId, FieldValue, AiProcessingStatus, SectionId,
                                 GeneratedDocumentsId, GeneratedSectionId, GeneratedAt,
                                 IsDynamic, ParentGeneratedFieldId)
                            VALUES
                                (@FieldId, @FieldValue, 0, @SectionId,
                                 @DocumentId, @GeneratedSectionId, GETUTCDATE(),
                                 1, @ParentGeneratedFieldId)",
                            new
                            {
                                FieldId = dynFieldId,
                                FieldValue = kv.Value,
                                SectionId = sectionId,
                                DocumentId = documentId,
                                GeneratedSectionId = generatedSectionId,
                                ParentGeneratedFieldId = parentGeneratedFieldId
                            });
                        saved++;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error saving dynamic procedure instances for document {DocumentId}", documentId);
            }
            return saved;
        }

        private static void PopulateColumnsFromFieldOptions(GeneratedDocumentFieldDto dto)
        {
            if (string.IsNullOrWhiteSpace(dto.FieldOptions)) return;
            try
            {
                using var doc = JsonDocument.Parse(dto.FieldOptions);
                if (doc.RootElement.TryGetProperty("columns", out var cols) &&
                    cols.ValueKind == JsonValueKind.Array)
                {
                    dto.Columns = cols.EnumerateArray()
                        .Where(e => e.ValueKind == JsonValueKind.String)
                        .Select(e => e.GetString()!)
                        .ToList();
                }
            }
            catch { /* malformed JSON — leave Columns empty */ }
        }
    }
}

