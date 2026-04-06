// Services/N8nService.cs - Updated for Document Focus
using DocumentAiGenerator.Models;
using Microsoft.Extensions.Options;
using System.Text;
using System.Text.Json;
using DocumentAiGenerator.Repositories;
using System.Net.Http;

namespace DocumentAiGenerator.Services;

public class N8nService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<N8nService> _logger;
    private readonly UserRepository _userRepository;
    private readonly N8nSettings _settings;

    public N8nService(HttpClient httpClient, ILogger<N8nService> logger, UserRepository userRepository, IOptions<N8nSettings> settings)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _userRepository = userRepository;
        _settings = settings?.Value ?? throw new ArgumentNullException(nameof(settings));

        // Set base address if not already set
        if (_httpClient.BaseAddress == null && !string.IsNullOrEmpty(_settings.BaseUrl))
        {
            _httpClient.BaseAddress = new Uri(_settings.BaseUrl);
        }

        // Set timeout
        if (_settings.TimeoutMinutes > 0)
        {
            _httpClient.Timeout = TimeSpan.FromMinutes(_settings.TimeoutMinutes);
        }
    }
    //[TODO]
    /*
    public async Task<N8nResponse> ProcessSectionAsync(string sessionId, Field field, object fieldValue, Dictionary<string, object> collectedData)
    {
        try
        {
            var request = new N8nDocumentFieldRequest
            {
                SessionId = sessionId,
                FieldCode = field.FieldCode,
                FieldName = field.DisplayName,
                FieldType = field.FieldType.ToString(),
                FieldValue = fieldValue,
                FieldPrompt = field.Prompt,
                FieldHelpText = field.HelpText,
                
                ProcessingType = GetFieldProcessingType(field),
                RequestTime = DateTime.UtcNow
            };
            var jsonContent = JsonSerializer.Serialize(request, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                WriteIndented = false
            });

            var content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            _logger.LogInformation("Processing document field {FieldCode} for session {SessionId} with N8N",
                field.FieldCode, sessionId);

            var endpoint = _settings.DocumentFieldProcessorEndpoint ?? "webhook/document-field-processor";
            var response = await ExecuteWithRetryAsync(() => _httpClient.PostAsync(endpoint, content));

            if (response.IsSuccessStatusCode)
            {
                var responseContent = await response.Content.ReadAsStringAsync();
                _logger.LogInformation("Document field {FieldCode} processed successfully by N8N", field.FieldCode);

                return ParseN8nResponse(responseContent);
            }
            else
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                _logger.LogError("N8N field processing failed: {StatusCode} - {Error}",
                    response.StatusCode, errorContent);

                return new N8nResponse
                {
                    Success = false,
                    Error = $"Field processing failed: {response.StatusCode} - {errorContent}",
                    Output = fieldValue?.ToString() ?? string.Empty
                };
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing field {FieldCode} with N8N for session {SessionId}",
                field.FieldCode, sessionId);

            return new N8nResponse
            {
                Success = false,
                Error = ex.Message,
                Output = fieldValue?.ToString() ?? string.Empty
            };
        }
    }
    */
    
    public async Task<N8nResponse> ProcessDocumentFieldAsync(GeneratedDocumentFieldDto generatedFieldDto)
    {
        var result = await ProcessDocumentFieldWithContextAsync(generatedFieldDto, null, null, null);
        return new N8nResponse
        {
            Success = result.Success,
            Output = result.EnhancedValue,
            Error = result.ErrorMessage ?? string.Empty
        };
    }

    /// <summary>
    /// Context-aware field processing — sends previous fields context to n8n (US1 T017/T022)
    /// </summary>
    public async Task<N8nFieldProcessingResult> ProcessDocumentFieldWithContextAsync(
        GeneratedDocumentFieldDto generatedFieldDto,
        List<ContextField>? previousFields,
        string? projectName,
        string? documentType)
    {
        try
        {
            var request = new N8nDocumentFieldRequest
            {
                SessionId = generatedFieldDto.SessionId,
                DisplayName = generatedFieldDto.DisplayName,
                FieldValue = generatedFieldDto.FieldValue,
                Prompt = generatedFieldDto.Prompt,
                DataProcessingTypeId = generatedFieldDto.DataProcessingTypeId,
                PreviousFields = previousFields ?? new List<ContextField>(),
                ProjectName = projectName ?? string.Empty,
                DocumentType = documentType ?? string.Empty,
                ModelHint = ClassifyFieldComplexity(generatedFieldDto),
                FieldType = generatedFieldDto.FieldType,
                Columns = generatedFieldDto.Columns
            };

            var jsonContent = JsonSerializer.Serialize(request, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                WriteIndented = false
            });

            var content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            _logger.LogInformation("Processing document field {GeneratedFieldId} for session {SessionId} with N8N (context: {ContextFields} fields)",
                generatedFieldDto.GeneratedFieldId, generatedFieldDto.SessionId, previousFields?.Count ?? 0);

            var endpoint = _settings.DocumentFieldProcessorEndpoint ?? "webhook/document-field-processor";
            var response = await ExecuteWithRetryAsync(() => _httpClient.PostAsync(endpoint, content));

            if (response.IsSuccessStatusCode)
            {
                var responseContent = await response.Content.ReadAsStringAsync();
                _logger.LogInformation("Document field {GeneratedFieldId} processed successfully by N8N", generatedFieldDto.GeneratedFieldId);
                return ParseEnrichedN8nResponse(responseContent, generatedFieldDto);
            }
            else
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                _logger.LogError("N8N field processing failed: {StatusCode} - {Error}", response.StatusCode, errorContent);

                return new N8nFieldProcessingResult
                {
                    Success = false,
                    FieldCode = generatedFieldDto.FieldId.ToString(),
                    OriginalValue = generatedFieldDto.FieldValue ?? string.Empty,
                    EnhancedValue = generatedFieldDto.FieldValue ?? string.Empty,
                    ErrorMessage = $"Field processing failed: {response.StatusCode} - {errorContent}"
                };
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing field {GeneratedFieldId} with N8N for session {SessionId}",
                generatedFieldDto.GeneratedFieldId, generatedFieldDto.SessionId);

            return new N8nFieldProcessingResult
            {
                Success = false,
                FieldCode = generatedFieldDto.FieldId.ToString(),
                OriginalValue = generatedFieldDto.FieldValue ?? string.Empty,
                EnhancedValue = generatedFieldDto.FieldValue ?? string.Empty,
                ErrorMessage = ex.Message
            };
        }
    }

    private N8nFieldProcessingResult ParseEnrichedN8nResponse(string responseContent, GeneratedDocumentFieldDto field)
    {
        try
        {
            var doc = JsonDocument.Parse(responseContent);
            var root = doc.RootElement;

            string enhancedValue = field.FieldValue ?? string.Empty;
            if (root.TryGetProperty("output", out var outputProp) && outputProp.ValueKind != JsonValueKind.Null)
                enhancedValue = outputProp.GetString() ?? enhancedValue;

            var contradictions = new List<ContradictionDto>();
            if (root.TryGetProperty("contradictions", out var contraProp) && contraProp.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in contraProp.EnumerateArray())
                {
                    contradictions.Add(new ContradictionDto
                    {
                        ConflictingField = item.TryGetProperty("conflictingField", out var cf) ? cf.GetString() ?? "" : "",
                        Description = item.TryGetProperty("description", out var desc) ? desc.GetString() ?? "" : "",
                        Severity = item.TryGetProperty("severity", out var sev) ? sev.GetString() ?? "medium" : "medium"
                    });
                }
            }

            var suggestions = new List<string>();
            if (root.TryGetProperty("suggestions", out var suggProp) && suggProp.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in suggProp.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String)
                        suggestions.Add(item.GetString() ?? "");
                }
            }

            return new N8nFieldProcessingResult
            {
                Success = true,
                FieldCode = field.FieldId.ToString(),
                OriginalValue = field.FieldValue ?? string.Empty,
                EnhancedValue = enhancedValue,
                Contradictions = contradictions,
                Suggestions = suggestions
            };
        }
        catch (JsonException)
        {
            // Fallback: treat the whole response as plain text output
            return new N8nFieldProcessingResult
            {
                Success = true,
                FieldCode = field.FieldId.ToString(),
                OriginalValue = field.FieldValue ?? string.Empty,
                EnhancedValue = responseContent.Trim('"')
            };
        }
    }

    /// <summary>
    /// توليد وثيقة كاملة باستخدام N8N
    /// </summary>
    public async Task<N8nResponse> GenerateCompleteDocumentAsync(string sessionId, Session session, Dictionary<string, object> collectedData, string format = "markdown")
    {
        try
        {
            var emp = await _userRepository.GetBaseEmployeeDateBySessionIdAsync(sessionId);

            var request = new N8nCompleteDocumentRequest
            {
                SessionId = sessionId,
                ProjectName = session.ProjectName,
                TemplateId = session.TemplateId,
                SelectedSections = JsonSerializer.Deserialize<List<int>>(session.SelectedSections),
                CollectedData = collectedData,
                OutputFormat = format,
                GenerationSettings = new DocumentGenerationSettings
                {
                    IncludeTableOfContents = true,
                    IncludeHeaderFooter = true,
                    IncludeMetadata = true,
                    Language = "ar",
                    Style = "professional"
                },
                EmployeeData = new EmployeeData
                {
                    EmployeeId = emp.EmployeeNumber,
                    ArabicName = emp.ArabicName,
                    EnglishName = emp.EnglishName,
                    NickName = emp.EnglishName,
                    SessionId = sessionId
                },
                RequestTime = DateTime.UtcNow
            };

            var jsonContent = JsonSerializer.Serialize(request, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                WriteIndented = false
            });

            var content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            _logger.LogInformation("Generating complete document for session {SessionId} with format {Format} using N8N",
                sessionId, format);

            var endpoint = _settings.DocumentCompleteGeneratorEndpoint ?? "webhook/document-complete-generator";
            var response = await ExecuteWithRetryAsync(() => _httpClient.PostAsync(endpoint, content));

            if (response.IsSuccessStatusCode)
            {
                var responseContent = await response.Content.ReadAsStringAsync();
                _logger.LogInformation("Complete document generated successfully for session {SessionId}", sessionId);

                return ParseN8nResponse(responseContent);
            }
            else
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                _logger.LogError("N8N document generation failed: {StatusCode} - {Error}",
                    response.StatusCode, errorContent);

                return new N8nResponse
                {
                    Success = false,
                    Error = $"Document generation failed: {response.StatusCode} - {errorContent}",
                    Output = "عذراً، حدث خطأ في توليد الوثيقة."
                };
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating complete document for session {SessionId}", sessionId);

            return new N8nResponse
            {
                Success = false,
                Error = ex.Message,
                Output = "حدث خطأ في توليد الوثيقة."
            };
        }
    }

    /// <summary>
    /// تحسين محتوى نص باستخدام N8N
    /// </summary>
    public async Task<N8nResponse> EnhanceContentAsync(string sessionId, string content, string enhancementType = "improve")
    {
        try
        {
            var emp = await _userRepository.GetBaseEmployeeDateBySessionIdAsync(sessionId);

            var request = new N8nContentEnhancementRequest
            {
                SessionId = sessionId,
                OriginalContent = content,
                EnhancementType = enhancementType,
                TargetLanguage = "ar",
                EmployeeData = new EmployeeData
                {
                    EmployeeId = emp.EmployeeNumber,
                    ArabicName = emp.ArabicName,
                    EnglishName = emp.EnglishName,
                    NickName = emp.EnglishName,
                    SessionId = sessionId
                },
                RequestTime = DateTime.UtcNow
            };

            var jsonContent = JsonSerializer.Serialize(request, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            });

            var content_body = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            _logger.LogInformation("Enhancing content for session {SessionId} with type {EnhancementType}",
                sessionId, enhancementType);

            var endpoint = "webhook/content-enhancer";
            var response = await ExecuteWithRetryAsync(() => _httpClient.PostAsync(endpoint, content_body));

            if (response.IsSuccessStatusCode)
            {
                var responseContent = await response.Content.ReadAsStringAsync();
                return ParseN8nResponse(responseContent);
            }
            else
            {
                _logger.LogWarning("Content enhancement failed, returning original content");
                return new N8nResponse
                {
                    Success = true,
                    Output = content,
                    Metadata = new Dictionary<string, object> { { "enhanced", false } }
                };
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error enhancing content for session {SessionId}", sessionId);
            return new N8nResponse
            {
                Success = true,
                Output = content,
                Error = ex.Message
            };
        }
    }

    /// <summary>
    /// توليد اقتراحات للحقول باستخدام N8N
    /// </summary>
    public async Task<N8nResponse> GenerateFieldSuggestionsAsync(string sessionId, FieldDto field, Dictionary<string, object> collectedData)
    {
        try
        {
            var emp = await _userRepository.GetBaseEmployeeDateBySessionIdAsync(sessionId);

            var request = new N8nFieldSuggestionRequest
            {
                SessionId = sessionId,
                FieldCode = field.FieldCode,
                FieldName = field.DisplayName,
                FieldType = field.FieldType.ToString(),
                FieldPrompt = field.Prompt,
                CollectedData = collectedData,
                EmployeeData = new EmployeeData
                {
                    EmployeeId = emp.EmployeeNumber,
                    ArabicName = emp.ArabicName,
                    EnglishName = emp.EnglishName,
                    NickName = emp.EnglishName,
                    SessionId = sessionId
                },
                RequestTime = DateTime.UtcNow
            };

            var jsonContent = JsonSerializer.Serialize(request, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            });

            var content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            var endpoint = "webhook/field-suggestions";
            var response = await ExecuteWithRetryAsync(() => _httpClient.PostAsync(endpoint, content));

            if (response.IsSuccessStatusCode)
            {
                var responseContent = await response.Content.ReadAsStringAsync();
                return ParseN8nResponse(responseContent);
            }
            else
            {
                return new N8nResponse
                {
                    Success = false,
                    Error = "Failed to generate suggestions",
                    Output = "[]"
                };
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating field suggestions for session {SessionId}", sessionId);
            return new N8nResponse
            {
                Success = false,
                Error = ex.Message,
                Output = "[]"
            };
        }
    }

    /// <summary>
    /// اختبار اتصال N8N
    /// </summary>
    public async Task<bool> TestConnectionAsync()
    {
        try
        {
            var testResponse = await _httpClient.GetAsync("healthz");
            return testResponse.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "N8N connection test failed");
            return false;
        }
    }

    /// <summary>
    /// الحصول على حالة N8N
    /// </summary>
    public async Task<N8nHealthStatus> GetHealthStatusAsync()
    {
        try
        {
            var response = await _httpClient.GetAsync("webhook/health");

            if (response.IsSuccessStatusCode)
            {
                var content = await response.Content.ReadAsStringAsync();
                var status = JsonSerializer.Deserialize<N8nHealthStatus>(content, new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase
                });

                return status ?? new N8nHealthStatus { IsHealthy = true, Message = "Connected" };
            }
            else
            {
                return new N8nHealthStatus
                {
                    IsHealthy = false,
                    Message = $"HTTP {response.StatusCode}"
                };
            }
        }
        catch (Exception ex)
        {
            return new N8nHealthStatus
            {
                IsHealthy = false,
                Message = ex.Message
            };
        }
    }

    // Helper Methods

    private async Task<HttpResponseMessage> ExecuteWithRetryAsync(Func<Task<HttpResponseMessage>> operation)
    {
        var attempts = 0;
        var maxAttempts = _settings.EnableRetry ? _settings.MaxRetryAttempts : 1;
        var retryDelay = TimeSpan.FromSeconds(_settings.RetryDelaySeconds > 0 ? _settings.RetryDelaySeconds : 5);

        while (attempts < maxAttempts)
        {
            try
            {
                attempts++;
                var response = await operation();

                if (response.IsSuccessStatusCode || attempts >= maxAttempts)
                {
                    return response;
                }

                if (attempts < maxAttempts)
                {
                    _logger.LogWarning("N8N request failed (attempt {Attempt}/{MaxAttempts}), retrying in {Delay}s",
                        attempts, maxAttempts, retryDelay.TotalSeconds);

                    await Task.Delay(retryDelay);
                }
            }
            catch (Exception ex) when (attempts < maxAttempts)
            {
                _logger.LogWarning(ex, "N8N request failed (attempt {Attempt}/{MaxAttempts}), retrying in {Delay}s",
                    attempts, maxAttempts, retryDelay.TotalSeconds);

                await Task.Delay(retryDelay);
            }
        }

        throw new HttpRequestException($"N8N request failed after {maxAttempts} attempts");
    }

    private N8nResponse ParseN8nResponse(string responseContent)
    {
        try
        {
            var response = JsonSerializer.Deserialize<N8nResponse>(responseContent, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                PropertyNameCaseInsensitive = true
            });

            return response ?? new N8nResponse { Success = true, Output = responseContent };
        }
        catch (JsonException)
        {
            return new N8nResponse { Success = true, Output = responseContent };
        }
    }

    private string GetFieldProcessingType(FieldDto field)
    {
        return ((DataProcessingTypes)field.DataProcessingTypeId).ToString();
    }

    // ── US5: Document Review Webhook (T056) ───────────────────────────────────

    public async Task<QualityScoreDto?> ReviewDocumentAsync(string sessionId, IEnumerable<GeneratedDocumentFieldDto> fields)
    {
        try
        {
            var sections = fields
                .GroupBy(f => f.SectionName ?? "General")
                .Select(g => new
                {
                    sectionName = g.Key,
                    fields = g.Select(f => new
                    {
                        displayName = f.DisplayName,
                        value = f.AiEnhancedValue ?? f.FieldValue
                    })
                });

            var payload = JsonSerializer.Serialize(new
            {
                sessionId,
                sections
            }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

            var content = new StringContent(payload, Encoding.UTF8, "application/json");

            using var cts = new System.Threading.CancellationTokenSource(
                TimeSpan.FromMinutes(_settings.ReviewTimeoutMinutes > 0 ? _settings.ReviewTimeoutMinutes : 5));

            var endpoint = _settings.DocumentReviewEndpoint ?? "webhook/document-review";
            var response = await _httpClient.PostAsync(endpoint, content, cts.Token);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("Document review failed: {StatusCode}", response.StatusCode);
                return null;
            }

            var responseContent = await response.Content.ReadAsStringAsync();
            return ParseQualityScoreResponse(responseContent, sessionId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error calling document review webhook for session {SessionId}", sessionId);
            return null;
        }
    }

    private static QualityScoreDto? ParseQualityScoreResponse(string json, string sessionId)
    {
        try
        {
            var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            decimal GetScore(string name) =>
                root.TryGetProperty(name, out var p) ? p.GetDecimal() : 0m;

            var dto = new QualityScoreDto
            {
                SessionId = sessionId,
                VersionNumber = 0,
                OverallScore = GetScore("overallScore"),
                CompletenessScore = GetScore("completenessScore"),
                ConsistencyScore = GetScore("consistencyScore"),
                ClarityScore = GetScore("clarityScore"),
                BestPracticeScore = GetScore("bestPracticeScore"),
                ReviewedAt = DateTime.UtcNow
            };

            if (root.TryGetProperty("contradictions", out var contraProp))
            {
                foreach (var item in contraProp.EnumerateArray())
                {
                    dto.Contradictions.Add(new ContradictionDto
                    {
                        ConflictingField = item.TryGetProperty("conflictingField", out var cf) ? cf.GetString() ?? "" : "",
                        Description = item.TryGetProperty("description", out var d) ? d.GetString() ?? "" : "",
                        Severity = item.TryGetProperty("severity", out var s) ? s.GetString() ?? "medium" : "medium"
                    });
                }
            }

            if (root.TryGetProperty("gaps", out var gapsProp))
            {
                foreach (var item in gapsProp.EnumerateArray())
                {
                    dto.Gaps.Add(new GapDto
                    {
                        Section = item.TryGetProperty("section", out var sec) ? sec.GetString() ?? "" : "",
                        Description = item.TryGetProperty("description", out var d) ? d.GetString() ?? "" : "",
                        SuggestedContent = item.TryGetProperty("suggestedContent", out var sc) ? sc.GetString() ?? "" : ""
                    });
                }
            }

            if (root.TryGetProperty("recommendations", out var recsProp))
            {
                foreach (var item in recsProp.EnumerateArray())
                {
                    dto.Recommendations.Add(new RecommendationDto
                    {
                        Category = item.TryGetProperty("category", out var cat) ? cat.GetString() ?? "" : "",
                        Description = item.TryGetProperty("description", out var d) ? d.GetString() ?? "" : "",
                        TargetField = item.TryGetProperty("targetField", out var tf) ? tf.GetString() ?? "" : "",
                        Priority = item.TryGetProperty("priority", out var p) ? p.GetString() ?? "medium" : "medium"
                    });
                }
            }

            return dto;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // ── Describe & Generate: Brief → Full BRD ──────────────────────────────

    /// <summary>
    /// Send a BA's brief description + template structure to AI for full BRD generation.
    /// Returns JSON with all field values populated.
    /// </summary>
    public async Task<N8nResponse> GenerateFromBriefAsync(
        string brief,
        TemplateStructurePayload templateStructure,
        string? systemPrompt = null,
        string? briefPrompt = null)
    {
        try
        {
            var instructions = BuildBriefInstructions(templateStructure);
            if (!string.IsNullOrWhiteSpace(briefPrompt))
                instructions = briefPrompt + "\n\n" + instructions;

            var payload = new
            {
                action = "generate_from_brief",
                brief = brief,
                templateStructure = templateStructure,
                instructions = instructions,
                systemPrompt = systemPrompt ?? string.Empty,
                modelHint = "heavy" // Brief→document always uses the most capable model
            };

            var jsonContent = JsonSerializer.Serialize(payload, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                WriteIndented = false
            });

            var content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            _logger.LogInformation("Sending brief ({BriefLength} chars) to n8n for full BRD generation with {SectionCount} sections",
                brief.Length, templateStructure.Sections.Count);

            var endpoint = _settings.BriefGeneratorEndpoint ?? "webhook/brief-to-document";
            var response = await ExecuteWithRetryAsync(() => _httpClient.PostAsync(endpoint, content));

            if (response.IsSuccessStatusCode)
            {
                var responseContent = await response.Content.ReadAsStringAsync();

                // Handle empty response (n8n AI agent failure)
                if (string.IsNullOrWhiteSpace(responseContent))
                {
                    _logger.LogWarning("Brief-to-document returned empty response — AI agent may have failed");
                    return new N8nResponse
                    {
                        Success = false,
                        Error = "AI returned empty response. Check n8n execution logs and OpenRouter credits.",
                        Output = ""
                    };
                }

                // Parse the structured response from updated workflow
                try
                {
                    var doc = JsonDocument.Parse(responseContent);
                    var root = doc.RootElement;

                    // Check if workflow returned an error
                    if (root.TryGetProperty("success", out var successProp) && !successProp.GetBoolean())
                    {
                        var error = root.TryGetProperty("error", out var errProp) ? errProp.GetString() : "Unknown error";
                        _logger.LogWarning("Brief generation returned error: {Error}", error);
                        return new N8nResponse { Success = false, Error = error ?? "AI generation failed", Output = "" };
                    }

                    // Extract output field if present, otherwise use whole response
                    string output;
                    if (root.TryGetProperty("output", out var outputProp) && outputProp.ValueKind == JsonValueKind.String)
                        output = outputProp.GetString() ?? responseContent;
                    else
                        output = responseContent;

                    _logger.LogInformation("Brief-to-document generation completed ({OutputLength} chars). Preview: {Preview}",
                        output.Length, output.Length > 300 ? output[..300] : output);
                    return new N8nResponse { Success = true, Output = output };
                }
                catch (JsonException)
                {
                    // Response is not JSON — could be raw AI output, use as-is
                    _logger.LogInformation("Brief-to-document generation completed (raw text, {Length} chars)", responseContent.Length);
                    return new N8nResponse { Success = true, Output = responseContent };
                }
            }

            var errorContent = await response.Content.ReadAsStringAsync();
            _logger.LogError("Brief generation failed: {StatusCode} - {Error}", response.StatusCode, errorContent);
            return new N8nResponse
            {
                Success = false,
                Error = $"Brief generation failed: {response.StatusCode} - {errorContent}",
                Output = ""
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in GenerateFromBriefAsync");
            return new N8nResponse { Success = false, Error = ex.Message, Output = "" };
        }
    }

    /// <summary>
    /// Build a comprehensive master prompt for BRD generation from a brief.
    /// This is the core system prompt that drives the quality of AI-generated documents.
    /// The prompt combines a fixed, well-crafted instruction set with dynamic template structure.
    /// </summary>
    private static string BuildBriefInstructions(TemplateStructurePayload template)
    {
        var sb = new StringBuilder();

        // ── 1. Role & Mission ──────────────────────────────────────────────
        sb.AppendLine("# الدور والمهمة");
        sb.AppendLine("أنت محلل أعمال أول (Senior Business Analyst) متخصص في إعداد وثائق متطلبات الأعمال (BRS/BRD) للأنظمة الحكومية والمؤسسية في المملكة العربية السعودية.");
        sb.AppendLine("مهمتك: تحويل الوصف المختصر المقدم إلى وثيقة متطلبات أعمال شاملة ومفصلة وعالية الجودة.");
        sb.AppendLine("يجب أن تكون الوثيقة الناتجة بمستوى احترافي يعادل ما يُعده محلل أعمال ذو خبرة 10+ سنوات.");
        sb.AppendLine();

        // ── 2. Quality Standards ───────────────────────────────────────────
        sb.AppendLine("# معايير الجودة المطلوبة");
        sb.AppendLine("اتبع هذه المعايير بدقة في كل حقل تنتجه:");
        sb.AppendLine();
        sb.AppendLine("## الشمولية");
        sb.AppendLine("- غطِّ جميع السيناريوهات: المسار الأساسي (Happy Path)، المسارات البديلة، وحالات الخطأ");
        sb.AppendLine("- لا تترك أي حقل فارغاً — إذا لم يذكر الوصف تفاصيل كافية، استنتج المتطلبات المنطقية بناءً على خبرتك");
        sb.AppendLine("- أنشئ على الأقل 3-5 إجراءات عمل (Business Procedures) لكل نظام، مع 5-15 نشاط لكل إجراء");
        sb.AppendLine();
        sb.AppendLine("## الدقة والتفصيل");
        sb.AppendLine("- كل قاعدة عمل يجب أن تكون محددة وقابلة للاختبار (مثال: 'يجب ألا يتجاوز الاسم 100 حرف' وليس 'الاسم مطلوب')");
        sb.AppendLine("- كل رسالة نظام يجب أن تحدد: رمز الرسالة، النص، النوع (خطأ/تحذير/نجاح/معلومات)، وشرط الظهور");
        sb.AppendLine("- حقول الإدخال يجب أن تحدد: النوع، الطول، القيود، القيمة الافتراضية، وما إذا كان إجبارياً");
        sb.AppendLine("- سير العمل (Workflow) يجب أن يكون مخطط Mermaid كامل يغطي جميع المسارات والقرارات");
        sb.AppendLine();
        sb.AppendLine("## الاتساق");
        sb.AppendLine("- استخدم ترميزاً موحداً: ACT-XXX للأنشطة، BR-XXX للقواعد، FLD-XXX للحقول، MSG-XXX للرسائل");
        sb.AppendLine("- تأكد من أن كل نشاط مذكور في سير العمل موجود في قائمة الأنشطة والعكس");
        sb.AppendLine("- تأكد من أن كل قاعدة عمل مرتبطة بنشاط أو حقل محدد");
        sb.AppendLine();

        // ── 3. Output Format ───────────────────────────────────────────────
        sb.AppendLine("# تنسيق الإخراج");
        sb.AppendLine("## القواعد الصارمة للتنسيق");
        sb.AppendLine("1. الرد يجب أن يكون JSON صالح فقط — لا تضع أي نص قبل أو بعد JSON");
        sb.AppendLine("2. ابدأ مباشرة بـ { — لا تستخدم ```json أو ``` أو أي غلاف");
        sb.AppendLine("3. جميع المحتوى النصي يجب أن يكون باللغة العربية الفصحى");
        sb.AppendLine("4. لا تستخدم أي HTML أو Markdown داخل القيم النصية");
        sb.AppendLine();
        sb.AppendLine("## هيكل JSON المطلوب");
        sb.AppendLine("```");
        sb.AppendLine("{");
        sb.AppendLine("  \"sections\": {");
        sb.AppendLine("    \"SECTION_CODE\": {");
        sb.AppendLine("      \"FIELD_CODE\": \"قيمة نصية أو JSON حسب نوع الحقل\"");
        sb.AppendLine("    }");
        sb.AppendLine("  }");
        sb.AppendLine("}");
        sb.AppendLine("```");
        sb.AppendLine();

        // ── 4. Field Type Rules ────────────────────────────────────────────
        sb.AppendLine("# قواعد أنواع الحقول");
        sb.AppendLine();
        sb.AppendLine("## Text (نص)");
        sb.AppendLine("أرجع نصاً عربياً مفصلاً. للحقول الوصفية، اكتب فقرة كاملة (50-200 كلمة). للحقول القصيرة (مثل اسم المشروع)، اكتب عبارة موجزة.");
        sb.AppendLine();
        sb.AppendLine("## List (قائمة)");
        sb.AppendLine("أرجع مصفوفة JSON من النصوص. مثال:");
        sb.AppendLine("[\"العنصر الأول مع شرح كافٍ\", \"العنصر الثاني مع شرح كافٍ\", \"العنصر الثالث مع شرح كافٍ\"]");
        sb.AppendLine("أنشئ 5-10 عناصر على الأقل لكل قائمة.");
        sb.AppendLine();
        sb.AppendLine("## StructuredList (قائمة منظمة / جدول)");
        sb.AppendLine("أرجع مصفوفة JSON من الكائنات. مفاتيح كل كائن = أسماء الأعمدة المحددة للحقل (انظر قسم 'هيكل القالب').");
        sb.AppendLine("⚠️ لا تستخدم أي أسماء أعمدة إلا الأسماء المحددة بالضبط لكل حقل.");
        sb.AppendLine("أنشئ 5-15 صفاً على الأقل لكل جدول منظم.");
        sb.AppendLine();
        sb.AppendLine("## MessageStructure (هيكل الرسائل)");
        sb.AppendLine("أرجع مصفوفة JSON من كائنات الرسائل باستخدام أسماء الأعمدة المحددة للحقل بالضبط.");
        sb.AppendLine("أنشئ 8-15 رسالة على الأقل تغطي النجاح والخطأ والتحذير والمعلومات.");
        sb.AppendLine();
        sb.AppendLine("## TermsStructure (هيكل المصطلحات)");
        sb.AppendLine("أرجع مصفوفة JSON من كائنات المصطلحات باستخدام الأعمدة المحددة.");
        sb.AppendLine();
        sb.AppendLine("## DynamicFields (إجراءات العمل — CRITICAL)");
        sb.AppendLine("⚠️ هذا النوع هو الأهم. القيمة يجب أن تكون مصفوفة JSON من 3-5 إجراءات عمل.");
        sb.AppendLine("مفاتيح كل كائن = FieldCode للحقول الفرعية (procedure_name, procedure_desc, ...).");
        sb.AppendLine("لا تكتب نصاً أو قائمة markdown — فقط JSON array.");
        sb.AppendLine();

        // Build a concrete schema example from the actual DynamicFields in the template
        var dynFieldExample = template.Sections
            .SelectMany(s => s.Fields)
            .FirstOrDefault(f => f.IncludeDynamicFields && f.DynamicFields.Count > 0);
        if (dynFieldExample != null)
        {
            sb.AppendLine($"### مثال JSON لحقل `{dynFieldExample.Code}`:");
            sb.AppendLine("[");
            sb.AppendLine("  {");
            foreach (var df in dynFieldExample.DynamicFields)
            {
                string exampleValue = df.Type switch
                {
                    "List" => "[\"عنصر 1\", \"عنصر 2\"]",
                    "StructuredList" when df.Columns.Count > 0 =>
                        "[{" + string.Join(", ", df.Columns.Take(3).Select(c => $"\"{c}\": \"...\"")) + "}]",
                    "MessageStructure" when df.Columns.Count > 0 =>
                        "[{" + string.Join(", ", df.Columns.Take(4).Select(c => $"\"{c}\": \"...\"")) + "}]",
                    _ => "\"نص تفصيلي هنا\""
                };
                sb.AppendLine($"    \"{df.Code}\": {exampleValue},");
            }
            sb.AppendLine("  },");
            sb.AppendLine("  { ... }");
            sb.AppendLine("]");
            sb.AppendLine();
        }

        sb.AppendLine("قواعد مخطط Mermaid (WORKFLOW_DIAGRAM):");
        sb.AppendLine("flowchart TD");
        sb.AppendLine("    ACT001[تقديم الطلب] --> ACT002{التحقق من البيانات}");
        sb.AppendLine("    ACT002 -->|صحيحة| ACT003[معالجة الطلب]");
        sb.AppendLine("    ACT002 -->|خاطئة| ACT004[إرجاع للمستخدم]");
        sb.AppendLine("    ACT003 --> ACT005[إرسال الإشعار]");
        sb.AppendLine("    ACT004 --> ACT001");
        sb.AppendLine();

        // ── 5. Domain Knowledge ────────────────────────────────────────────
        sb.AppendLine("# المعرفة المجالية");
        sb.AppendLine("عند الاستنتاج، استخدم معرفتك بـ:");
        sb.AppendLine("- أنظمة الحكومة الإلكترونية في المملكة العربية السعودية");
        sb.AppendLine("- معايير التحول الرقمي (يسّر، SDAIA)");
        sb.AppendLine("- أنظمة الهوية الرقمية (النفاذ الوطني الموحد، أبشر)");
        sb.AppendLine("- أنظمة الدفع الإلكتروني (سداد، مدى)");
        sb.AppendLine("- معايير أمن المعلومات والخصوصية (نظام حماية البيانات الشخصية)");
        sb.AppendLine("- أفضل ممارسات تحليل الأعمال (BABOK, IIBA)");
        sb.AppendLine();

        // ── 6. Dynamic Template Structure ──────────────────────────────────
        sb.AppendLine("# هيكل القالب المطلوب ملؤه");
        sb.AppendLine("فيما يلي الأقسام والحقول المطلوبة. يجب ملء كل حقل بمحتوى غني وشامل:");
        sb.AppendLine();

        foreach (var section in template.Sections)
        {
            sb.AppendLine($"## قسم: {section.Name} (الرمز: {section.Code})");
            foreach (var field in section.Fields)
            {
                sb.Append($"  - **{field.Name}** (`{field.Code}`): نوع=`{field.Type}`");
                if (field.IsRequired) sb.Append(" ✱إجباري");
                if (field.Columns.Count > 0)
                    sb.Append($" | أعمدة: [{string.Join(", ", field.Columns)}]");
                sb.AppendLine();

                if (!string.IsNullOrWhiteSpace(field.Prompt))
                    sb.AppendLine($"    📋 تعليمات الخبير: {field.Prompt}");
                if (!string.IsNullOrWhiteSpace(field.HelpText))
                    sb.AppendLine($"    💡 مساعدة: {field.HelpText}");

                if (field.IncludeDynamicFields && field.DynamicFields.Count > 0)
                {
                    sb.AppendLine($"    ⚠️ REQUIRED FORMAT: مصفوفة JSON من 3-5 إجراءات. القيمة يجب أن تبدأ بـ [{{");
                    sb.AppendLine($"    مفاتيح كل كائن (استخدم FieldCode بالضبط):");
                    foreach (var df in field.DynamicFields)
                    {
                        sb.Append($"      - \"{df.Code}\"");
                        if (df.Columns.Count > 0)
                            sb.Append($"  ← أعمدة JSON: [{string.Join(", ", df.Columns)}]");
                        if (!string.IsNullOrWhiteSpace(df.Prompt))
                        {
                            // Truncate long prompts to avoid bloating the brief prompt too much
                            var prompt = df.Prompt.Length > 150 ? df.Prompt[..150] + "..." : df.Prompt;
                            sb.AppendLine();
                            sb.Append($"          📋 {prompt}");
                        }
                        sb.AppendLine();
                    }
                }
            }
            sb.AppendLine();
        }

        // ── 7. Final Reminder ──────────────────────────────────────────────
        sb.AppendLine("# تذكير نهائي مهم");
        sb.AppendLine("- الجودة أهم من السرعة: أنشئ محتوى غنياً ومفصلاً لكل حقل");
        sb.AppendLine("- لا تكرر نفس المحتوى في حقول مختلفة");
        sb.AppendLine("- تأكد من الاتساق بين الأنشطة والقواعد والرسائل ومخططات سير العمل");
        sb.AppendLine("- أرجع JSON صالح فقط — هذا شرط تقني إلزامي وليس اختيارياً");

        return sb.ToString();
    }

    /// <summary>
    /// Classify a field's complexity to hint which AI model tier n8n should use.
    /// "heavy" → GPT-4o / Claude Opus (structured tables, procedures, long content)
    /// "light" → GPT-4o-mini / Claude Haiku (short text, simple lists)
    /// </summary>
    private static string ClassifyFieldComplexity(GeneratedDocumentFieldDto field)
    {
        // Fields with structured content (JSON arrays/objects) need the powerful model
        var value = field.FieldValue ?? "";
        var trimmed = value.TrimStart();

        // JSON structured data (tables, structured lists, procedure instances)
        if (trimmed.StartsWith('[') || trimmed.StartsWith('{'))
            return "heavy";

        // Long content (>500 chars) benefits from better reasoning
        if (value.Length > 500)
            return "heavy";

        // Fields with complex prompts (>200 chars) need stronger instruction following
        if (!string.IsNullOrEmpty(field.Prompt) && field.Prompt.Length > 200)
            return "heavy";

        // Everything else is simple text/short lists
        return "light";
    }
}

