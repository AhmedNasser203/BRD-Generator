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
            using var doc = JsonDocument.Parse(responseContent);
            var root = UnwrapEnvelope(doc.RootElement);

            var enhancedValue = ResolveEnhancedValue(root, field.FieldValue ?? string.Empty);
            var contradictions = ReadContradictions(root);
            var suggestions = ReadSuggestions(root);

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
        catch (JsonException jex)
        {
            _logger.LogWarning(jex, "n8n response for field {FieldId} was not JSON — using raw text", field.FieldId);
            return new N8nFieldProcessingResult
            {
                Success = true,
                FieldCode = field.FieldId.ToString(),
                OriginalValue = field.FieldValue ?? string.Empty,
                EnhancedValue = responseContent.Trim().Trim('"')
            };
        }
    }

    // Drill through common n8n envelopes to reach the payload that carries enhancedValue / output.
    // Handles: [{...}] → first element; {data:{...}} → inner; {output: "{...}"} → parsed inner.
    private static JsonElement UnwrapEnvelope(JsonElement el)
    {
        for (var depth = 0; depth < 4; depth++)
        {
            if (el.ValueKind == JsonValueKind.Array && el.GetArrayLength() > 0)
            {
                el = el[0];
                continue;
            }
            if (el.ValueKind != JsonValueKind.Object) break;

            if (HasEnhancedKeys(el)) return el;

            if (el.TryGetProperty("data", out var data) && data.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
            {
                el = data;
                continue;
            }
            if (el.TryGetProperty("output", out var outp))
            {
                if (outp.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                {
                    el = outp;
                    continue;
                }
                if (outp.ValueKind == JsonValueKind.String)
                {
                    var s = outp.GetString();
                    if (!string.IsNullOrEmpty(s) && LooksLikeJson(s))
                    {
                        try
                        {
                            using var inner = JsonDocument.Parse(s);
                            el = inner.RootElement.Clone();
                            continue;
                        }
                        catch { }
                    }
                }
            }
            break;
        }
        return el;
    }

    private static bool HasEnhancedKeys(JsonElement el) =>
        el.ValueKind == JsonValueKind.Object &&
        (el.TryGetProperty("enhancedValue", out _) ||
         el.TryGetProperty("contradictions", out _) ||
         el.TryGetProperty("suggestions", out _));

    private static bool LooksLikeJson(string s)
    {
        var t = s.TrimStart();
        return t.StartsWith('{') || t.StartsWith('[');
    }

    private static string ResolveEnhancedValue(JsonElement root, string fallback)
    {
        if (root.ValueKind == JsonValueKind.String)
            return UnwrapStringIfJsonWrapper(root.GetString() ?? fallback, fallback);
        if (root.ValueKind != JsonValueKind.Object) return fallback;

        if (root.TryGetProperty("enhancedValue", out var ev))
        {
            switch (ev.ValueKind)
            {
                case JsonValueKind.String:
                    var s = ev.GetString();
                    if (!string.IsNullOrWhiteSpace(s)) return UnwrapStringIfJsonWrapper(s!, fallback);
                    break;
                case JsonValueKind.Array:
                case JsonValueKind.Object:
                    return ev.GetRawText();
            }
        }

        if (root.TryGetProperty("output", out var op))
        {
            switch (op.ValueKind)
            {
                case JsonValueKind.String:
                    var s = op.GetString();
                    if (!string.IsNullOrWhiteSpace(s)) return UnwrapStringIfJsonWrapper(s!, fallback);
                    break;
                case JsonValueKind.Array:
                case JsonValueKind.Object:
                    return op.GetRawText();
            }
        }

        return fallback;
    }

    // Some n8n workflows stringify the whole enriched object into `output`. If so,
    // parse it and extract enhancedValue — never persist the wrapper verbatim.
    // When JSON parsing fails (malformed escapes from the LLM), we regex-extract
    // the inner string so the wrapper still gets stripped before persistence.
    private static string UnwrapStringIfJsonWrapper(string s, string fallback)
    {
        if (!LooksLikeJson(s)) return s;
        try
        {
            using var doc = JsonDocument.Parse(s);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("enhancedValue", out var inner))
            {
                return inner.ValueKind switch
                {
                    JsonValueKind.String => inner.GetString() ?? s,
                    JsonValueKind.Array or JsonValueKind.Object => inner.GetRawText(),
                    _ => s
                };
            }
        }
        catch
        {
            var fromRegex = ExtractEnhancedValueByRegex(s);
            if (fromRegex != null) return fromRegex;
        }
        return s;
    }

    // Regex fallback used when the LLM emits malformed JSON. Pulls the enhancedValue
    // (or output) string out of a wrapper without requiring a clean JSON parse.
    private static string? ExtractEnhancedValueByRegex(string raw)
    {
        foreach (var key in new[] { "enhancedValue", "output" })
        {
            var pattern = "\"" + key + "\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"";
            var m = System.Text.RegularExpressions.Regex.Match(raw, pattern,
                System.Text.RegularExpressions.RegexOptions.Singleline);
            if (m.Success)
            {
                return m.Groups[1].Value
                    .Replace("\\n", "\n").Replace("\\r", "\r").Replace("\\t", "\t")
                    .Replace("\\\"", "\"").Replace("\\\\", "\\");
            }
        }
        return null;
    }

    private static List<ContradictionDto> ReadContradictions(JsonElement root)
    {
        var list = new List<ContradictionDto>();
        if (root.ValueKind != JsonValueKind.Object) return list;
        if (!root.TryGetProperty("contradictions", out var arr) || arr.ValueKind != JsonValueKind.Array) return list;
        foreach (var item in arr.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var c = new ContradictionDto
            {
                ConflictingField = item.TryGetProperty("conflictingField", out var cf) ? cf.GetString() ?? "" : "",
                Description = item.TryGetProperty("description", out var desc) ? desc.GetString() ?? "" : "",
                Severity = item.TryGetProperty("severity", out var sev) ? sev.GetString() ?? "medium" : "medium"
            };
            // Skip empty entries — some AI responses include placeholder contradictions
            // with blank fields, which would render as empty bullets in the UI.
            if (string.IsNullOrWhiteSpace(c.ConflictingField) && string.IsNullOrWhiteSpace(c.Description))
                continue;
            list.Add(c);
        }
        return list;
    }

    private static List<string> ReadSuggestions(JsonElement root)
    {
        var list = new List<string>();
        if (root.ValueKind != JsonValueKind.Object) return list;
        if (!root.TryGetProperty("suggestions", out var arr) || arr.ValueKind != JsonValueKind.Array) return list;
        foreach (var item in arr.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
                list.Add(item.GetString() ?? "");
        }
        return list;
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

            // The review workflow answers 200 with { success: false } when the model fails; that is no review, not a
            // document scoring zero on every criterion.
            if (root.ValueKind != JsonValueKind.Object
                || (root.TryGetProperty("success", out var success) && success.ValueKind == JsonValueKind.False))
                return null;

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

    // ── Activity Generation ──────────────────────────────

    /// <summary>
    /// Generate complete activity from title + role using n8n webhook
    /// </summary>
    public async Task<N8nActivityGenerationResponse> GenerateActivityAsync(ActivityGenerationRequest request)
    {
        try
        {
            var payload = new
            {
                processTitle = request.ProcessTitle,
                processDescription = request.ProcessDescription,
                activityTitle = request.ActivityTitle,
                activityRole = request.ActivityRole,
                previousActivities = request.PreviousActivities.Select(a => new
                {
                    code = a.Code,
                    title = a.Title,
                    role = a.Role
                }).ToList(),
                projectName = request.ProjectName,
                documentContext = new
                {
                    businessNeed = request.DocumentContext.BusinessNeed,
                    objectives = request.DocumentContext.Objectives,
                    roles = request.DocumentContext.Roles
                },
                systemPrompt = BuildActivityGenerationPrompt(request)
            };

            var jsonContent = JsonSerializer.Serialize(payload, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                WriteIndented = false
            });

            var content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            _logger.LogInformation("Generating activity for process '{ProcessTitle}', activity '{ActivityTitle}'",
                request.ProcessTitle, request.ActivityTitle);

            var endpoint = "webhook/process-activity-generator";
            var response = await ExecuteWithRetryAsync(() => _httpClient.PostAsync(endpoint, content));

            if (response.IsSuccessStatusCode)
            {
                var responseContent = await response.Content.ReadAsStringAsync();
                var doc = JsonDocument.Parse(responseContent);
                var root = doc.RootElement;

                var result = new N8nActivityGenerationResponse
                {
                    Success = root.TryGetProperty("success", out var s) && s.GetBoolean(),
                    Error = root.TryGetProperty("error", out var e) ? e.GetString() : null
                };

                if (root.TryGetProperty("data", out var data))
                {
                    result.Data = data;
                }

                return result;
            }
            else
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                _logger.LogError("Activity generation failed: {StatusCode} - {Error}", response.StatusCode, errorContent);
                return new N8nActivityGenerationResponse
                {
                    Success = false,
                    Error = $"Generation failed: {response.StatusCode}"
                };
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating activity");
            return new N8nActivityGenerationResponse
            {
                Success = false,
                Error = ex.Message
            };
        }
    }

    /// <summary>
    /// Generate Mermaid flow diagram from process description
    /// </summary>
    public async Task<N8nFlowDiagramResponse> GenerateFlowDiagramAsync(FlowDiagramRequest request)
    {
        try
        {
            var payload = new
            {
                processTitle = request.ProcessTitle,
                processDescription = request.ProcessDescription,
                activities = request.Activities.Select(a => new
                {
                    code = a.Code,
                    title = a.Title,
                    role = a.Role
                }).ToList(),
                systemPrompt = $@"أنت محلل أعمال متخصص في رسم مخططات سير العمل.

## المهمة
أنشئ مخطط Mermaid flowchart لإجراء العمل ""{request.ProcessTitle}"".

## المتطلبات
- استخدم صيغة Mermaid flowchart TD (من الأعلى للأسفل)
- اجعل كل نشاط عقدة في المخطط
- أضف نقاط القرار (diamond shapes) عند الحاجة
- أضف بداية ونهاية واضحتين
- استخدم العربية للنصوص داخل العقد
- اجعل المخطط بسيطاً وقابلاً للقراءة

## التنسيق
أرجع JSON: {{""success"": true, ""data"": {{""mermaidCode"": ""flowchart TD\n..."", ""isValid"": true}}}}"
            };

            var jsonContent = JsonSerializer.Serialize(payload, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                WriteIndented = false
            });

            var content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            _logger.LogInformation("Generating flow diagram for process '{ProcessTitle}'", request.ProcessTitle);

            var endpoint = _settings.FlowDiagramEndpoint ?? "webhook/flow-diagram-generator";
            var response = await ExecuteWithRetryAsync(() => _httpClient.PostAsync(endpoint, content));

            if (response.IsSuccessStatusCode)
            {
                var responseContent = await response.Content.ReadAsStringAsync();
                return new N8nFlowDiagramResponse
                {
                    Success = true,
                    Data = new FlowDiagramData
                    {
                        MermaidCode = responseContent.Trim('"'),
                        IsValid = true
                    }
                };
            }
            else
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                _logger.LogError("Flow diagram generation failed: {StatusCode} - {Error}", response.StatusCode, errorContent);
                return new N8nFlowDiagramResponse
                {
                    Success = false,
                    Error = $"Generation failed: {response.StatusCode}"
                };
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating flow diagram");
            return new N8nFlowDiagramResponse
            {
                Success = false,
                Error = ex.Message
            };
        }
    }

    /// <summary>
    /// Build comprehensive system prompt for activity generation
    /// </summary>
    private static string BuildActivityGenerationPrompt(ActivityGenerationRequest request)
    {
        var sb = new StringBuilder();
        sb.AppendLine("أنت محلل أعمال أول متخصص في كتابة وثائق متطلبات الأعمال (BRS) للجهات الحكومية السعودية.");
        sb.AppendLine();
        sb.AppendLine("## المهمة");
        sb.AppendLine($"أنشئ تفاصيل كاملة لنشاط العمل \"{request.ActivityTitle}\" ضمن إجراء \"{request.ProcessTitle}\".");
        sb.AppendLine($"الدور المسؤول: {request.ActivityRole}");
        sb.AppendLine();
        sb.AppendLine("## المخرجات المطلوبة (JSON)");
        sb.AppendLine("أرجع كائن JSON واحد يحتوي على:");
        sb.AppendLine("1. **description**: وصف تفصيلي للنشاط (3-5 جمل)");
        sb.AppendLine("2. **inputs**: المدخلات المطلوبة");
        sb.AppendLine("3. **outputs**: المخرجات المتوقعة");
        sb.AppendLine("4. **integrationPoints**: نقاط التكامل مع أنظمة أخرى");
        sb.AppendLine("5. **reportingRequirements**: متطلبات التقارير");
        sb.AppendLine("6. **notes**: ملاحظات إضافية");
        sb.AppendLine("7. **businessRules**: مصفوفة من 5-15 قاعدة عمل، كل قاعدة: {code: \"BR-001\", text: \"نص القاعدة\"}");
        sb.AppendLine("8. **screenFields**: مصفوفة من 4-15 حقل شاشة، كل حقل: {code: \"FLD-001\", title: \"عنوان الحقل\", type: \"Text|Number|Date|Dropdown|File|Checkbox\", isMandatory: true/false, notes: \"ملاحظات\"}");
        sb.AppendLine("9. **systemMessages**: مصفوفة من 3-8 رسائل نظام، كل رسالة: {code: \"MSG-001\", text: \"نص الرسالة\", type: \"Success|Error|Warning|Info\", channel: \"Screen|Email|SMS\"}");
        sb.AppendLine();
        sb.AppendLine("## معايير الجودة");
        sb.AppendLine("- اكتب بالعربية الفصحى المهنية");
        sb.AppendLine("- قواعد العمل يجب أن تكون محددة وقابلة للتنفيذ");
        sb.AppendLine("- حقول الشاشة تعكس الحقول الحقيقية للنماذج الحكومية");
        sb.AppendLine("- رسائل النظام تغطي: نجاح العملية، أخطاء التحقق، تحذيرات، رسائل إعلامية");
        sb.AppendLine("- ترقيم متسلسل صحيح: BR-001, BR-002..., FLD-001, FLD-002..., MSG-001, MSG-002...");
        sb.AppendLine();

        if (!string.IsNullOrEmpty(request.DocumentContext.BusinessNeed))
        {
            sb.AppendLine("## سياق الوثيقة");
            sb.AppendLine($"**حاجة العمل**: {request.DocumentContext.BusinessNeed}");
        }
        if (request.DocumentContext.Objectives.Any())
        {
            sb.AppendLine($"**الأهداف**: {string.Join("، ", request.DocumentContext.Objectives)}");
        }
        if (request.DocumentContext.Roles.Any())
        {
            sb.AppendLine($"**الأدوار**: {string.Join("، ", request.DocumentContext.Roles)}");
        }

        if (request.PreviousActivities.Any())
        {
            sb.AppendLine();
            sb.AppendLine("## الأنشطة السابقة في هذا الإجراء");
            foreach (var prev in request.PreviousActivities)
            {
                sb.AppendLine($"- {prev.Code}: {prev.Title} (الدور: {prev.Role})");
            }
        }

        sb.AppendLine();
        sb.AppendLine("## تنبيه");
        sb.AppendLine("أرجع JSON صالح فقط بدون أي نص خارج البنية. تأكد أن success=true و data يحتوي على الحقول المطلوبة.");

        return sb.ToString();
    }

    /// <summary>
    /// Run quality audit via n8n webhook
    /// </summary>
    public async Task<AuditResult?> QualityAuditAsync(
        string sessionId,
        List<GeneratedDocumentFieldDto> fields,
        List<ProcessDto> processes,
        string projectName,
        string documentType)
    {
        try
        {
            // Build audit payload
            // Note: ProcessDto only contains summary data, so we send basic process info
            // Full activity details would require additional DB calls per process
            var payload = new
            {
                sessionId,
                projectName,
                documentType,
                fields = fields.Select(f => new
                {
                    fieldCode = f.FieldCode,
                    displayName = f.DisplayName,
                    value = f.AiEnhancedValue ?? f.FieldValue,
                    sectionName = f.SectionName
                }).ToList(),
                processes = processes.Select(p => new
                {
                    title = p.Title,
                    description = p.Description,
                    sortOrder = p.SortOrder,
                    activitiesCount = p.ActivitiesCount
                }).ToList()
            };

            var jsonContent = JsonSerializer.Serialize(payload, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                WriteIndented = false
            });

            var content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            _logger.LogInformation("Running quality audit for session {SessionId}", sessionId);

            var endpoint = _settings.QualityAuditEndpoint ?? "webhook/document-quality-audit";
            var response = await ExecuteWithRetryAsync(() => _httpClient.PostAsync(endpoint, content));

            if (response.IsSuccessStatusCode)
            {
                var responseContent = await response.Content.ReadAsStringAsync();
                _logger.LogInformation("Quality audit completed for session {SessionId}", sessionId);

                return ParseAuditResponse(responseContent);
            }
            else
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                _logger.LogWarning("Quality audit endpoint returned {StatusCode}: {Error}",
                    response.StatusCode, errorContent);

                return null;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error running quality audit for session {SessionId}", sessionId);
            return null;
        }
    }

    /// <summary>
    /// Parse audit response from n8n
    /// </summary>
    private AuditResult ParseAuditResponse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var result = new AuditResult();

            if (root.TryGetProperty("issues", out var issuesElem) && issuesElem.ValueKind == JsonValueKind.Array)
            {
                var issues = new List<AuditIssue>();
                foreach (var issueElem in issuesElem.EnumerateArray())
                {
                    issues.Add(new AuditIssue
                    {
                        Category = issueElem.GetProperty("category").GetString() ?? "Other",
                        Severity = issueElem.GetProperty("severity").GetString() ?? "Medium",
                        Code = issueElem.GetProperty("code").GetString() ?? "UNKNOWN",
                        Message = issueElem.GetProperty("message").GetString() ?? "",
                        Location = issueElem.GetProperty("location").GetString() ?? "",
                        Suggestion = issueElem.GetProperty("suggestion").GetString() ?? ""
                    });
                }
                result.AiIssues = issues;
            }

            if (root.TryGetProperty("overallScore", out var scoreElem))
            {
                result.OverallScore = scoreElem.GetInt32();
            }

            if (root.TryGetProperty("summary", out var summaryElem))
            {
                result.Summary = summaryElem.GetString() ?? "";
            }

            result.Success = true;
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error parsing audit response");
            return new AuditResult { Success = false, Error = ex.Message };
        }
    }

    // ── Use Case AI Agents (4 tabs) ───────────────────────────────────────────
    // All UC agents are called via ActiveBaseUrl so version switching works
    // by flipping UseOpenRouterAgents in appsettings.json only.

    /// <summary>
    /// Agent 1 — UC Main Data: generate/enrich role, description, inputs, outputs, etc.
    /// </summary>
    public async Task<UcAgentResponse> CallUcMainDataAgentAsync(UcMainDataAgentRequest request)
        => await PostToUcAgentAsync(_settings.UcMainDataEndpoint, request, "UC Main Data");

    /// <summary>
    /// Agent 2 — UC Business Rules: generate rule set based on UC type
    /// </summary>
    public async Task<UcAgentResponse> CallUcBusinessRulesAgentAsync(UcBusinessRulesAgentRequest request)
        => await PostToUcAgentAsync(_settings.UcBusinessRulesEndpoint, request, "UC Business Rules");

    /// <summary>
    /// Agent 3 — UC Screen Fields: generate screen fields (skipped for action-only UCs)
    /// </summary>
    public async Task<UcAgentResponse> CallUcScreenFieldsAgentAsync(UcScreenFieldsAgentRequest request)
        => await PostToUcAgentAsync(_settings.UcScreenFieldsEndpoint, request, "UC Screen Fields");

    /// <summary>
    /// Agent 4 — UC System Messages: generate messages with bidirectional field linking
    /// </summary>
    public async Task<UcAgentResponse> CallUcSystemMessagesAgentAsync(UcSystemMessagesAgentRequest request)
        => await PostToUcAgentAsync(_settings.UcSystemMessagesEndpoint, request, "UC System Messages");

    /// <summary>
    /// Fix bare control characters (0x00-0x1F) that LLMs emit inside JSON string values.
    /// Any control character inside a JSON string is illegal per RFC 8259 and causes parse errors.
    /// We scan char-by-char, tracking quote and backslash-escape state, to only escape characters
    /// that are genuinely inside a string literal.
    /// </summary>
    private static string SanitizeJsonControlChars(string raw)
    {
        // Quick exit: no control characters at all
        bool hasControl = false;
        foreach (char c in raw) { if (c < 0x20) { hasControl = true; break; } }
        if (!hasControl) return raw;

        var sb = new StringBuilder(raw.Length + 64);
        bool inString = false;
        bool escaped = false;

        foreach (char c in raw)
        {
            if (escaped)
            {
                // Any char following a backslash (inside or outside string) — emit verbatim
                sb.Append(c);
                escaped = false;
                continue;
            }

            if (c == '\\')
            {
                sb.Append(c);
                escaped = true; // track regardless of inString so we never mis-count quotes
                continue;
            }

            if (c == '"')
            {
                inString = !inString;
                sb.Append(c);
                continue;
            }

            if (inString && c < 0x20)
            {
                // All control characters MUST be escaped inside JSON strings (RFC 8259 §7)
                switch (c)
                {
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:   sb.Append($"\\u{(int)c:x4}"); break;
                }
                continue;
            }

            sb.Append(c);
        }

        return sb.ToString();
    }

    private async Task<UcAgentResponse> PostToUcAgentAsync(string endpointPath, object payload, string agentName)
    {
        try
        {
            var jsonContent = JsonSerializer.Serialize(payload, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                WriteIndented = false,
                // Omit null and empty-string optional fields — matches tester behavior
                DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
            });
            var content = new StringContent(jsonContent, Encoding.UTF8, "application/json");

            // Build absolute URL using ActiveBaseUrl (respects UseOpenRouterAgents toggle)
            var activeBase = _settings.ActiveBaseUrl.TrimEnd('/');
            var url = $"{activeBase}/{endpointPath.TrimStart('/')}";

            _logger.LogInformation("Calling {AgentName} agent at {Url}", agentName, url);

            var response = await ExecuteWithRetryAsync(() => _httpClient.PostAsync(url, content));

            if (!response.IsSuccessStatusCode)
            {
                var err = await response.Content.ReadAsStringAsync();
                _logger.LogError("{AgentName} agent failed: {StatusCode} — {Error}", agentName, response.StatusCode, err);
                return new UcAgentResponse { Success = false, Error = $"{response.StatusCode}: {err}" };
            }

            var raw = await response.Content.ReadAsStringAsync();
            _logger.LogInformation("{AgentName} agent responded ({Bytes} chars)", agentName, raw.Length);

            // Sanitize: LLMs sometimes embed bare control chars (newlines, tabs…) inside JSON strings,
            // which violates RFC 8259 and causes "Unterminated string" parse errors.
            var sanitized = SanitizeJsonControlChars(raw);

            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(sanitized);
            }
            catch (JsonException je)
            {
                _logger.LogError(je,
                    "{AgentName} agent returned unparseable JSON even after sanitization.\n" +
                    "Raw first 600: {Raw}\n" +
                    "Sanitized first 600: {San}",
                    agentName,
                    raw.Length > 600 ? raw[..600] : raw,
                    sanitized.Length > 600 ? sanitized[..600] : sanitized);
                return new UcAgentResponse { Success = false, Error = $"Agent returned malformed JSON: {je.Message}" };
            }

            // The agents return {success, data} envelope
            using (doc)
            {
                var root = doc.RootElement;
                var success = !root.TryGetProperty("success", out var sProp) || sProp.GetBoolean();
                var error = root.TryGetProperty("error", out var eProp) ? eProp.GetString() : null;
                object? data = null;
                if (root.TryGetProperty("data", out var dProp))
                    data = JsonSerializer.Deserialize<object>(dProp.GetRawText());

                return new UcAgentResponse { Success = success, Data = data, Error = error };
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error calling {AgentName} agent", agentName);
            return new UcAgentResponse { Success = false, Error = ex.Message };
        }
    }

    // ── Conversational BRS builder (006) ─────────────────────────────────────

    private static readonly JsonSerializerOptions AgentJsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString
    };

    /// <summary>One chat turn (kickoff, gathering or section chat). Short timeout; one retry only when n8n is unreachable.</summary>
    public Task<AgentCallOutcome<N8nConversationResult>> CallConversationAgentAsync(
        N8nConversationRequest request, string endpointPath, TimeSpan timeout, CancellationToken ct = default) =>
        PostAgentAsync<N8nConversationResult>(endpointPath, request, timeout, "BRS Conversation", ct);

    /// <summary>Drafts every field of one section from the gathered facts. Called from a background build.</summary>
    public Task<AgentCallOutcome<N8nSectionBuildResult>> CallSectionBuilderAsync(
        N8nSectionBuildRequest request, string endpointPath, TimeSpan timeout, CancellationToken ct = default) =>
        PostAgentAsync<N8nSectionBuildResult>(endpointPath, request, timeout, "BRS Section Builder", ct);

    private async Task<AgentCallOutcome<T>> PostAgentAsync<T>(
        string endpointPath, object payload, TimeSpan timeout, string agentName, CancellationToken ct) where T : class
    {
        var body = JsonSerializer.Serialize(payload, AgentJsonOptions);
        // An absolute endpoint pins a specific n8n instance; a relative one follows UseOpenRouterAgents.
        var url = Uri.TryCreate(endpointPath, UriKind.Absolute, out var absolute)
                  && absolute.Scheme.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? absolute.ToString()
            : $"{_settings.ActiveBaseUrl.TrimEnd('/')}/{endpointPath.TrimStart('/')}";
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        int Elapsed() => (int)stopwatch.ElapsedMilliseconds;

        for (var attempt = 1; ; attempt++)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeout);
            try
            {
                using var content = new StringContent(body, Encoding.UTF8, "application/json");
                using var response = await _httpClient.PostAsync(url, content, cts.Token);
                var raw = await response.Content.ReadAsStringAsync(cts.Token);

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("{AgentName} failed at {Url}: {StatusCode} {Body}", agentName, url, (int)response.StatusCode, ClipAgentText(raw, 600));
                    return AgentCallOutcome<T>.Fail(AgentErrorKind.Unavailable, $"HTTP {(int)response.StatusCode}: {ClipAgentText(raw, 600)}", Elapsed(), raw);
                }

                var (data, agentError) = ReadAgentEnvelope<T>(raw);
                if (agentError is not null)
                {
                    _logger.LogError("{AgentName} reported an error: {Error}", agentName, agentError);
                    return AgentCallOutcome<T>.Fail(AgentErrorKind.AgentError, agentError, Elapsed(), raw);
                }
                if (data is null)
                {
                    _logger.LogError("{AgentName} returned an unusable response: {Raw}", agentName, ClipAgentText(raw, 600));
                    return AgentCallOutcome<T>.Fail(AgentErrorKind.InvalidResponse, "Unusable agent response", Elapsed(), raw);
                }

                _logger.LogInformation("{AgentName} responded in {Elapsed} ms", agentName, Elapsed());
                return AgentCallOutcome<T>.Ok(data, Elapsed(), raw);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                _logger.LogWarning("{AgentName} timed out after {Timeout}s at {Url}", agentName, timeout.TotalSeconds, url);
                return AgentCallOutcome<T>.Fail(AgentErrorKind.Timeout, $"Timed out after {timeout.TotalSeconds:0}s", Elapsed());
            }
            catch (HttpRequestException ex) when (attempt == 1)
            {
                _logger.LogWarning(ex, "{AgentName} unreachable at {Url}; retrying once", agentName, url);
                await Task.Delay(TimeSpan.FromSeconds(1), ct);
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "{AgentName} unreachable at {Url}", agentName, url);
                return AgentCallOutcome<T>.Fail(AgentErrorKind.Unavailable, ex.Message, Elapsed());
            }
        }
    }

    /// <summary>
    /// Accepts the shapes n8n workflows return: {success, data, error}, a bare object, an array wrapper,
    /// or {output: "&lt;json text&gt;"} from an agent node wired straight to the response.
    /// </summary>
    private static (T? Data, string? Error) ReadAgentEnvelope<T>(string raw, int depth = 0) where T : class
    {
        if (string.IsNullOrWhiteSpace(raw) || depth > 2) return (null, null);
        try
        {
            using var document = JsonDocument.Parse(SanitizeJsonControlChars(StripAgentCodeFence(raw)));
            var element = document.RootElement;
            for (var level = 0; level < 4; level++)
            {
                if (element.ValueKind == JsonValueKind.Array && element.GetArrayLength() > 0)
                {
                    element = element[0];
                    continue;
                }
                if (element.ValueKind != JsonValueKind.Object) return (null, null);

                if (element.TryGetProperty("success", out var success) && success.ValueKind == JsonValueKind.False)
                    return (null, element.TryGetProperty("error", out var error) ? error.ToString() : "Agent reported failure");
                if (element.TryGetProperty("data", out var data) && data.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                {
                    element = data;
                    continue;
                }
                if (element.TryGetProperty("output", out var output))
                {
                    if (output.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                    {
                        element = output;
                        continue;
                    }
                    if (output.ValueKind == JsonValueKind.String)
                        return ReadAgentEnvelope<T>(output.GetString() ?? string.Empty, depth + 1);
                }
                break;
            }
            return element.ValueKind == JsonValueKind.Object ? (element.Deserialize<T>(AgentJsonOptions), null) : (null, null);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    private static string StripAgentCodeFence(string text)
    {
        var trimmed = text.Trim();
        if (!trimmed.StartsWith("```", StringComparison.Ordinal)) return trimmed;
        trimmed = trimmed.TrimStart('`');
        if (trimmed.StartsWith("json", StringComparison.OrdinalIgnoreCase)) trimmed = trimmed[4..];
        var end = trimmed.LastIndexOf("```", StringComparison.Ordinal);
        return (end >= 0 ? trimmed[..end] : trimmed).Trim();
    }

    private static string ClipAgentText(string? value, int limit) =>
        string.IsNullOrEmpty(value) ? string.Empty : value.Length <= limit ? value : value[..limit];

    // ─────────────────────────────────────────────────────────────────────────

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

