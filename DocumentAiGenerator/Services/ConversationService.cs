using System.Text.Json;
using System.Text.RegularExpressions;
using DocumentAiGenerator.Models;
using DocumentAiGenerator.Repositories;
using Microsoft.Extensions.Options;

namespace DocumentAiGenerator.Services;

public sealed record ConversationResult<T>(T? Value, string? Error = null, int StatusCode = StatusCodes.Status200OK)
{
    public static ConversationResult<T> Ok(T value) => new(value);

    public static ConversationResult<T> Fail(string error, int statusCode) => new(default, error, statusCode);
}

/// <summary>
/// Conversational BRS builder (006). The BA talks to the n8n expert agent; confirmed facts are kept per section in
/// Sessions.GatheringState, and when a section is ready it is drafted in the background into the wizard's fields.
/// Every user-facing message is Arabic; technical failure detail goes to the logs only.
/// </summary>
public class ConversationService
{
    public const string UseCasesSectionCode = "USE_CASES";

    private const string TimeoutMessage = "استغرق المحلل الذكي وقتاً أطول من المعتاد. حاول مرة أخرى.";
    private const string UnavailableMessage = "تعذر الحصول على رد من المحلل الذكي حالياً. حاول مرة أخرى بعد قليل.";
    private const string UnexpectedMessage = "حدث خطأ غير متوقع أثناء إعداد الرد. حاول مرة أخرى.";
    private const string BusyMessage = "المحلل ما زال يعد الرد السابق، انتظر لحظة.";
    private const string NoSectionsMessage = "لم يتم العثور على أقسام هذه الوثيقة.";
    private const string SectionMissingMessage = "القسم المطلوب غير موجود في هذه الوثيقة.";
    private const string BuildingSectionsToken = "{building_sections}";
    private const string ContinueAfterBuildNote =
        "[ملاحظة من النظام، وليست من المحلل] وافق المحلل على بناء قسم «" + BuildingSectionsToken + "» ويجري بناؤه الآن في الخلفية ولم يكتمل بعد. " +
        "انتقل إلى القسم الحالي المحدد في السياق دون ترحيب أو إعادة تقديم، واذكر في جملة قصيرة أن البناء جارٍ، " +
        "ثم اطرح أول سؤال عن معلومة لم يذكرها المحلل بعد في هذا القسم.";

    // Once every section is built, the only work left is reviewing and generating the document, so the expert must
    // hand over instead of inventing new questions.
    private const string AllSectionsBuiltNote =
        "\n\n[ملاحظة من النظام، وليست من المحلل] اكتملت جميع الأقسام أو يجري بناؤها الآن، ولا يوجد قسم آخر للانتقال إليه. " +
        "لا تطرح أسئلة جديدة عن محتوى الأقسام. إذا أضاف المحلل معلومة جديدة فسجلها كحقيقة في قسمها، وسيُحدَّث ذلك القسم تلقائياً. " +
        "ثم اسأل سؤالاً واحداً عمّا إذا كان يريد مراجعة الأقسام وتوليد الوثيقة الآن.";

    private const int MaxMessageLength = 4000;
    // One tagged fact is not enough: a single mis-tagged fact used to make a whole section ready and get it drafted from nothing.
    private const int MinFactsForSection = 2;
    private const int MinFactsForUseCases = 3;
    private const int UseCaseHistoryMessages = 40;
    // Longer replies answer a question; only a short reply to a yes/no build offer accepts the build.
    private const int MaxAcceptanceLength = 40;
    private const int GuidanceLimit = 600;
    private const int ValueExcerptLimit = 400;
    private const int FullValueLimit = 4000;
    private const int HistoryContentLimit = 1500;
    private const int FactsPerSectionInPrompt = 20;

    private readonly ConversationRepository _conversations;
    private readonly ChatService _chat;
    private readonly WizardStateService _wizard;
    private readonly GeneratedDocumentRepository _documents;
    private readonly N8nService _n8n;
    private readonly AiLogRepository _aiLog;
    private readonly SseConnectionManager _sse;
    private readonly ConversationSessionGate _gate;
    private readonly SectionBuildProcessor _builds;
    private readonly UseCaseRepository _useCases;
    private readonly UseCaseAgentRunner _useCaseAgents;
    private readonly ConversationAgentSettings _settings;
    private readonly ILogger<ConversationService> _logger;

    public ConversationService(
        ConversationRepository conversations,
        ChatService chat,
        WizardStateService wizard,
        GeneratedDocumentRepository documents,
        N8nService n8n,
        AiLogRepository aiLog,
        SseConnectionManager sse,
        ConversationSessionGate gate,
        SectionBuildProcessor builds,
        UseCaseRepository useCases,
        UseCaseAgentRunner useCaseAgents,
        IOptions<ConversationAgentSettings> settings,
        ILogger<ConversationService> logger)
    {
        _useCases = useCases;
        _useCaseAgents = useCaseAgents;
        _conversations = conversations;
        _chat = chat;
        _wizard = wizard;
        _documents = documents;
        _n8n = n8n;
        _aiLog = aiLog;
        _sse = sse;
        _gate = gate;
        _builds = builds;
        _settings = settings.Value;
        _logger = logger;
    }

    public Task<ConversationSessionRow?> GetOwnedSessionAsync(string sessionId, string userId) =>
        _conversations.GetSessionAsync(sessionId, userId);

    // ── State ────────────────────────────────────────────────────────────────

    public async Task<ConversationResult<ConversationStateResponse>> GetStateAsync(
        ConversationSessionRow session, string? scope, string? sectionCode)
    {
        var wizardState = await _wizard.GetWizardStateAsync(session.SessionId);
        if (wizardState is null || wizardState.Sections.Count == 0)
            return ConversationResult<ConversationStateResponse>.Fail(NoSectionsMessage, StatusCodes.Status404NotFound);

        var state = await LoadStateAsync(session.SessionId, wizardState);
        var isSection = scope == ConversationScopes.Section;
        var messages = await _conversations.GetMessagesAsync(
            session.SessionId,
            isSection ? ConversationScopes.Section : ConversationScopes.Gathering,
            isSection ? NormalizeCode(sectionCode) : null);

        return ConversationResult<ConversationStateResponse>.Ok(new ConversationStateResponse
        {
            SessionId = session.SessionId,
            ProjectName = session.ProjectName,
            CreationMode = session.CreationMode,
            CurrentSectionCode = state.CurrentSectionCode,
            Sections = BuildSectionViews(wizardState, state),
            Messages = messages
        });
    }

    /// <summary>Switches the session to conversation mode and runs the kickoff turn once.</summary>
    public async Task<ConversationResult<ConversationStateResponse>> StartAsync(
        ConversationSessionRow session, string baName, CancellationToken ct)
    {
        if (session.CreationMode != SessionCreationModes.Conversation)
        {
            await _conversations.SetCreationModeAsync(session.SessionId, SessionCreationModes.Conversation);
            session.CreationMode = SessionCreationModes.Conversation;
        }

        var started = await _conversations.GetMessagesAsync(session.SessionId, ConversationScopes.Gathering, null, 1);
        if (started.Count == 0)
        {
            var kickoff = await RunTurnAsync(session, baName, ConversationModes.Kickoff, ConversationScopes.Gathering,
                sectionCode: null, userText: null, agentMessage: string.Empty, ct);
            if (kickoff.Error is not null)
                return ConversationResult<ConversationStateResponse>.Fail(kickoff.Error, kickoff.StatusCode);
        }

        return await GetStateAsync(session, ConversationScopes.Gathering, null);
    }

    // ── Turns ────────────────────────────────────────────────────────────────

    public Task<ConversationResult<ConversationTurnResponse>> TurnAsync(
        ConversationSessionRow session, string baName, ConversationTurnRequest request, CancellationToken ct)
    {
        if (request.Action == ConversationActions.ContinueAfterBuild)
        {
            return RunTurnAsync(session, baName, ConversationModes.Gathering, ConversationScopes.Gathering,
                sectionCode: null, userText: null, agentMessage: ContinueAfterBuildNote, ct);
        }

        var message = (request.Message ?? string.Empty).Trim();
        if (message.Length == 0)
            return Task.FromResult(ConversationResult<ConversationTurnResponse>.Fail("اكتب رسالتك أولاً.", StatusCodes.Status400BadRequest));
        if (message.Length > MaxMessageLength)
            return Task.FromResult(ConversationResult<ConversationTurnResponse>.Fail("الرسالة طويلة جداً، اختصرها قليلاً.", StatusCodes.Status400BadRequest));

        var isSection = request.Scope == ConversationScopes.Section;
        var sectionCode = NormalizeCode(request.SectionCode);
        if (isSection && sectionCode is null)
            return Task.FromResult(ConversationResult<ConversationTurnResponse>.Fail("حدد القسم الذي تريد مناقشته.", StatusCodes.Status400BadRequest));

        return RunTurnAsync(session, baName,
            isSection ? ConversationModes.SectionChat : ConversationModes.Gathering,
            isSection ? ConversationScopes.Section : ConversationScopes.Gathering,
            sectionCode, userText: message, agentMessage: message, ct);
    }

    private async Task<ConversationResult<ConversationTurnResponse>> RunTurnAsync(
        ConversationSessionRow session, string baName, string mode, string scope, string? sectionCode,
        string? userText, string agentMessage, CancellationToken ct)
    {
        var sessionId = session.SessionId;
        if (!_gate.TryEnterTurn(sessionId))
            return ConversationResult<ConversationTurnResponse>.Fail(BusyMessage, StatusCodes.Status409Conflict);

        ConversationMessageDto? userMessage = null;
        try
        {
            var wizardState = await _wizard.GetWizardStateAsync(sessionId);
            if (wizardState is null || wizardState.Sections.Count == 0)
                return ConversationResult<ConversationTurnResponse>.Fail(NoSectionsMessage, StatusCodes.Status404NotFound);

            var sections = wizardState.Sections;
            var state = await LoadStateAsync(sessionId, wizardState);
            var focusCode = scope == ConversationScopes.Section ? sectionCode! : state.CurrentSectionCode!;

            // The BA may accept a build offer by typing «نعم» instead of pressing the build chip. Only the chip used to
            // start a build, so the section silently stayed unbuilt while the expert's next reply spoke as if it were.
            // A long answer that merely opens with «نعم» answers a question and must not start a build.
            if (mode == ConversationModes.Gathering && userText is not null && IsBuildAcceptance(userText)
                && await PendingBuildOfferAsync(sessionId, state) is { } offeredCode)
            {
                var started = await RequestBuildAsync(session, session.UserId, offeredCode);
                if (started.Error is null)
                {
                    state = await LoadStateAsync(sessionId, wizardState);
                    focusCode = state.CurrentSectionCode ?? focusCode;
                }
            }

            // The post-build note names the sections actually building, so the expert never guesses which one it was.
            if (agentMessage.Contains(BuildingSectionsToken))
            {
                var building = sections
                    .Where(s => state.Sections[SectionKey(s)].Status == GatheringStatuses.Building)
                    .Select(s => s.DisplayName)
                    .ToList();
                agentMessage = agentMessage.Replace(BuildingSectionsToken, building.Count > 0 ? string.Join("» و«", building) : "السابق");
            }

            // A section still building counts as done: after the last build is approved there is nothing left to gather.
            if (mode == ConversationModes.Gathering &&
                sections.All(s => state.Sections[SectionKey(s)].Status is GatheringStatuses.Built or GatheringStatuses.Building))
            {
                agentMessage += AllSectionsBuiltNote;
            }
            var focus = sections.FirstOrDefault(s => SectionKey(s) == focusCode);
            if (focus is null)
                return ConversationResult<ConversationTurnResponse>.Fail(SectionMissingMessage, StatusCodes.Status404NotFound);

            if (userText is not null)
            {
                userMessage = await _conversations.AddMessageAsync(new ConversationMessageDto
                {
                    SessionId = sessionId,
                    Scope = scope,
                    SectionCode = focusCode,
                    Role = ConversationRoles.User,
                    Content = userText
                });
            }

            var historyLimit = Math.Max(1, _settings.HistoryMessages);
            var history = (await _conversations.GetMessagesAsync(sessionId, scope,
                    scope == ConversationScopes.Section ? focusCode : null, historyLimit + 1))
                .Where(m => m.Id != userMessage?.Id)
                .TakeLast(historyLimit)
                .Select(m => new N8nHistoryMessage { Role = m.Role, Content = ClipText(m.Content, HistoryContentLimit) })
                .ToList();

            // Full field detail only for the section in focus (and, while gathering, the next one) keeps the payload small.
            var detailed = new List<WizardSectionDto> { focus };
            if (mode != ConversationModes.SectionChat && NextSection(sections, state, focusCode) is { } next)
                detailed.Add(next);
            var detailedCodes = detailed.Select(SectionKey).ToHashSet(StringComparer.OrdinalIgnoreCase);

            // Every section's field codes are sent (without guidance or values): facts the analyst gives about another
            // section, such as the approver while discussing roles, were otherwise tagged with the focus section's field.
            var allFields = new Dictionary<string, List<FieldWithValueDto>>(StringComparer.OrdinalIgnoreCase);
            var sources = new Dictionary<int, string?>();
            foreach (var section in sections)
            {
                allFields[SectionKey(section)] = (await _chat.GetSectionFieldsAsync(sessionId, section.SectionId)).Fields;
                foreach (var saved in await _documents.GetFieldsBySectionAsync(sessionId, section.SectionId))
                    sources[saved.FieldId] = saved.ValueSource;
            }
            var fieldsBySection = allFields
                .Where(kv => detailedCodes.Contains(kv.Key))
                .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
            var fieldOwner = FieldOwners(allFields);

            var valueLimit = mode == ConversationModes.SectionChat ? FullValueLimit : ValueExcerptLimit;
            var request = new N8nConversationRequest
            {
                Mode = mode,
                SessionId = sessionId,
                ProjectName = session.ProjectName,
                BaName = baName,
                CurrentSectionCode = focusCode,
                Sections = sections
                    .Select((s, i) => ToSectionContext(s, i, state, allFields.GetValueOrDefault(SectionKey(s)), sources, valueLimit,
                        detail: detailedCodes.Contains(SectionKey(s))))
                    .ToList(),
                History = history,
                Message = agentMessage
            };

            var outcome = await _n8n.CallConversationAgentAsync(request, _settings.ConversationEndpoint,
                TimeSpan.FromSeconds(Math.Max(10, _settings.ConversationTimeoutSeconds)), ct);
            await LogAgentCallAsync($"brs_{mode}", focusCode, sessionId, agentMessage, outcome);

            var result = outcome.Data;
            if (!outcome.Success || result is null || string.IsNullOrWhiteSpace(result.Reply))
            {
                if (userMessage is not null) await _conversations.DeleteMessageAsync(sessionId, userMessage.Id);
                return outcome.ErrorKind == AgentErrorKind.Timeout
                    ? ConversationResult<ConversationTurnResponse>.Fail(TimeoutMessage, StatusCodes.Status504GatewayTimeout)
                    : ConversationResult<ConversationTurnResponse>.Fail(UnavailableMessage, StatusCodes.Status502BadGateway);
            }

            GatheringStateDto merged;
            AgentReadyToBuild? coverageReady;
            HashSet<string> staleBuilt;
            using (await _gate.LockStateAsync(sessionId, CancellationToken.None))
            {
                merged = await LoadStateAsync(sessionId, wizardState);
                staleBuilt = MergeAgentResult(merged, sections, result, mode, focusCode, fieldOwner);
                if (mode == ConversationModes.Gathering && userText is not null)
                    AddVerbatimAdminFact(merged, userText, fieldOwner, staleBuilt);
                coverageReady = ApplyCoverageReadiness(merged, fieldsBySection, sources, mode, focusCode);
                await SaveStateAsync(sessionId, merged);
            }

            // New information for a section that is already built (the approver given while discussing roles) must reach
            // the document: the section is redrafted in the background. Fields the analyst edited are never overwritten.
            foreach (var code in staleBuilt)
                await StartBuildAsync(sessionId, session.UserId, code, wizardState, advanceCurrent: false);
            if (staleBuilt.Count > 0)
                merged = await LoadStateAsync(sessionId, wizardState);

            var question = SanitizeQuestion(result.Question);
            var payload = new AssistantMessagePayload
            {
                Mode = mode,
                Question = question,
                ReadyToBuild = AlignOfferWithQuestion(question, ReadyToBuildFor(result.ReadyToBuild, merged, mode) ?? coverageReady, sections, merged, mode),
                FieldProposals = mode == ConversationModes.SectionChat
                    ? ResolveProposals(result.FieldProposals, fieldsBySection.GetValueOrDefault(focusCode) ?? new())
                    : new List<AgentFieldProposal>()
            };

            var assistant = await _conversations.AddMessageAsync(new ConversationMessageDto
            {
                SessionId = sessionId,
                Scope = scope,
                SectionCode = scope == ConversationScopes.Section ? focusCode : merged.CurrentSectionCode,
                Role = ConversationRoles.Assistant,
                Content = result.Reply.Trim(),
                PayloadJson = ConversationJson.Serialize(payload),
                LatencyMs = outcome.LatencyMs
            });

            return ConversationResult<ConversationTurnResponse>.Ok(new ConversationTurnResponse
            {
                UserMessage = userMessage,
                AssistantMessage = assistant,
                CurrentSectionCode = merged.CurrentSectionCode,
                Sections = BuildSectionViews(wizardState, merged)
            });
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            if (userMessage is not null) await TryDeleteMessageAsync(sessionId, userMessage.Id);
            return ConversationResult<ConversationTurnResponse>.Fail(UnavailableMessage, StatusCodes.Status499ClientClosedRequest);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Conversation turn ({Mode}) failed for session {SessionId}", mode, sessionId);
            if (userMessage is not null) await TryDeleteMessageAsync(sessionId, userMessage.Id);
            return ConversationResult<ConversationTurnResponse>.Fail(UnexpectedMessage, StatusCodes.Status500InternalServerError);
        }
        finally
        {
            _gate.ExitTurn(sessionId);
        }
    }

    // ── Section builds ───────────────────────────────────────────────────────

    /// <summary>Marks the section as building, moves the conversation to the next section and starts the background build.</summary>
    public async Task<ConversationResult<List<GatheringSectionView>>> RequestBuildAsync(
        ConversationSessionRow session, string userId, string sectionCode)
    {
        var code = NormalizeCode(sectionCode);
        var wizardState = await _wizard.GetWizardStateAsync(session.SessionId);
        var section = wizardState?.Sections.FirstOrDefault(s => SectionKey(s) == code);
        if (code is null || wizardState is null || section is null)
            return ConversationResult<List<GatheringSectionView>>.Fail(SectionMissingMessage, StatusCodes.Status404NotFound);

        var state = await StartBuildAsync(session.SessionId, userId, code, wizardState, advanceCurrent: true);
        return state is null
            ? ConversationResult<List<GatheringSectionView>>.Fail("يجري بناء هذا القسم الآن.", StatusCodes.Status409Conflict)
            : ConversationResult<List<GatheringSectionView>>.Ok(BuildSectionViews(wizardState, state));
    }

    /// <summary>Marks the section as building and starts the background build; null when a build of it is already running.</summary>
    private async Task<GatheringStateDto?> StartBuildAsync(
        string sessionId, string userId, string code, WizardStateDto wizardState, bool advanceCurrent)
    {
        if (!_gate.TryBeginBuild(sessionId, code)) return null;

        try
        {
            GatheringStateDto state;
            using (await _gate.LockStateAsync(sessionId))
            {
                state = await LoadStateAsync(sessionId, wizardState);
                var entry = state.Sections[code];
                entry.Status = GatheringStatuses.Building;
                entry.BuildStartedAt = DateTime.UtcNow;
                if (advanceCurrent && state.CurrentSectionCode == code && NextSection(wizardState.Sections, state, code) is { } next)
                    state.CurrentSectionCode = SectionKey(next);
                await SaveStateAsync(sessionId, state);
            }

            _builds.Start(sessionId, userId, code);
            return state;
        }
        catch
        {
            _gate.EndBuild(sessionId, code);
            throw;
        }
    }

    /// <summary>Runs inside <see cref="SectionBuildProcessor"/> in its own DI scope.</summary>
    public async Task RunBuildAsync(string sessionId, string userId, string sectionCode)
    {
        WizardSectionDto? section = null;
        WizardStateDto? wizardState = null;
        var rebuildAgain = false;
        try
        {
            var session = await _chat.GetSessionBySessionIdAsync(sessionId);
            wizardState = await _wizard.GetWizardStateAsync(sessionId);
            section = wizardState?.Sections.FirstOrDefault(s => SectionKey(s) == sectionCode);
            if (session is null || wizardState is null || section is null)
                throw new InvalidOperationException($"Section {sectionCode} not found for session {sessionId}.");

            var index = wizardState.Sections.IndexOf(section);
            _sse.Push(userId, "SectionBuildStarted", new SectionBuildStartedDto
            {
                SessionId = sessionId,
                SectionId = section.SectionId,
                SectionCode = sectionCode,
                SectionName = section.DisplayName
            });

            var state = await LoadStateAsync(sessionId, wizardState);
            // Facts that arrive while the build runs are not in this draft; the section is built again afterwards.
            var factsAtStart = state.Sections[sectionCode].Facts.Count;

            var drafted = sectionCode == UseCasesSectionCode
                ? await DraftUseCasesAsync(session, wizardState, section, index, state)
                : await DraftSectionFieldsAsync(session, wizardState, section, index, state);
            if (drafted is null)
            {
                await FailBuildAsync(sessionId, userId, sectionCode, section.DisplayName);
                return;
            }

            await _wizard.UpdateSectionStatusAsync(sessionId, section.SectionId, "in_progress");
            // Refresh the field counts, otherwise the wizard rail keeps reporting 0/15 for a document the agent filled.
            await _wizard.UpdateSectionAiCountsAsync(sessionId, section.SectionId);

            using (await _gate.LockStateAsync(sessionId))
            {
                var fresh = await LoadStateAsync(sessionId, wizardState);
                var entry = fresh.Sections[sectionCode];
                entry.Status = GatheringStatuses.Built;
                entry.Readiness = 100;
                entry.BuiltAt = DateTime.UtcNow;
                rebuildAgain = entry.Facts.Count > factsAtStart;
                if (fresh.CurrentSectionCode == sectionCode && NextSection(wizardState.Sections, fresh, sectionCode) is { } next)
                    fresh.CurrentSectionCode = SectionKey(next);
                await SaveStateAsync(sessionId, fresh);
            }

            var summary = drafted.Summary.Trim();
            var openPoints = drafted.OpenPoints
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => ClipText(p.Trim(), 300))
                .Take(8)
                .ToList();

            await _conversations.AddMessageAsync(new ConversationMessageDto
            {
                SessionId = sessionId,
                Scope = ConversationScopes.Gathering,
                SectionCode = sectionCode,
                Role = ConversationRoles.Assistant,
                Content = summary.Length == 0
                    ? $"اكتمل بناء قسم «{section.DisplayName}». يمكنك مراجعته وتعديله الآن."
                    : $"اكتمل بناء قسم «{section.DisplayName}». {summary}",
                PayloadJson = ConversationJson.Serialize(new AssistantMessagePayload { Kind = "build_result", OpenPoints = openPoints }),
                LatencyMs = drafted.LatencyMs
            });

            if (drafted.Proposals.Count > 0)
            {
                // Proposals for BA-edited fields are shown in the section chat, next to the editor where they apply.
                await _conversations.AddMessageAsync(new ConversationMessageDto
                {
                    SessionId = sessionId,
                    Scope = ConversationScopes.Section,
                    SectionCode = sectionCode,
                    Role = ConversationRoles.Assistant,
                    Content = "هذه صياغات مقترحة لحقول سبق أن عدّلتها بنفسك، ولم أغيّرها. طبّق منها ما يناسبك.",
                    PayloadJson = ConversationJson.Serialize(new AssistantMessagePayload
                    {
                        Kind = "build_result",
                        Mode = ConversationModes.SectionChat,
                        FieldProposals = drafted.Proposals
                    })
                });
            }

            _sse.Push(userId, "SectionBuilt", new SectionBuiltDto
            {
                SessionId = sessionId,
                SectionId = section.SectionId,
                SectionIndex = index,
                SectionCode = sectionCode,
                SectionName = section.DisplayName,
                Summary = summary,
                OpenPoints = openPoints,
                SkippedUserFields = drafted.Proposals.Select(p => p.FieldName ?? p.FieldCode).ToList()
            });
        }
        catch (Exception ex)
        {
            rebuildAgain = false;
            _logger.LogError(ex, "Section build failed for {SectionCode} in session {SessionId}", sectionCode, sessionId);
            await FailBuildAsync(sessionId, userId, sectionCode, section?.DisplayName);
        }
        finally
        {
            _gate.EndBuild(sessionId, sectionCode);
        }

        if (rebuildAgain && wizardState is not null)
        {
            try
            {
                await StartBuildAsync(sessionId, userId, sectionCode, wizardState, advanceCurrent: false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not start the follow-up build of {SectionCode} in session {SessionId}", sectionCode, sessionId);
            }
        }
    }

    private sealed record DraftOutcome(string Summary, List<string> OpenPoints, List<AgentFieldProposal> Proposals, int? LatencyMs);

    /// <summary>Drafts and saves the section's fields; null when the builder gave nothing usable.</summary>
    private async Task<DraftOutcome?> DraftSectionFieldsAsync(
        Session session, WizardStateDto wizardState, WizardSectionDto section, int index, GatheringStateDto state)
    {
        var sessionId = session.SessionId;
        var sectionCode = SectionKey(section);
        var fields = (await _chat.GetSectionFieldsAsync(sessionId, section.SectionId)).Fields;
        var sources = (await _documents.GetFieldsBySectionAsync(sessionId, section.SectionId))
            .GroupBy(f => f.FieldId)
            .ToDictionary(g => g.Key, g => g.First().ValueSource);
        var history = await _conversations.GetMessagesAsync(sessionId, ConversationScopes.Gathering, sectionCode,
            Math.Max(1, _settings.BuilderHistoryMessages));
        var facts = state.Sections[sectionCode].Facts;

        var request = new N8nSectionBuildRequest
        {
            SessionId = sessionId,
            ProjectName = session.ProjectName,
            Section = ToSectionContext(section, index, state, fields, sources, FullValueLimit),
            Facts = facts.Select(f => f.Text).ToList(),
            RelatedHistory = ToHistory(history),
            OtherSections = OtherSectionSummaries(wizardState, state, section.SectionId)
        };

        var outcome = await _n8n.CallSectionBuilderAsync(request, _settings.SectionBuilderEndpoint,
            TimeSpan.FromSeconds(Math.Max(30, _settings.SectionBuilderTimeoutSeconds)));
        await LogAgentCallAsync("brs_section_build", sectionCode, sessionId, $"build section {sectionCode}", outcome);
        if (!outcome.Success || outcome.Data is null) return null;

        var byCode = fields.GroupBy(FieldKey).ToDictionary(g => g.Key, g => g.First());
        var values = new Dictionary<int, string>();
        var dropped = new List<string>();
        foreach (var built in outcome.Data.Fields)
        {
            var value = built.Value?.Trim();
            if (string.IsNullOrEmpty(value) || !byCode.TryGetValue(NormalizeCode(built.FieldCode) ?? string.Empty, out var field))
                continue;
            // The builder kept inventing references, assumptions, out-of-scope items and approvers the analyst never gave.
            if (!field.IsRequired && EvidenceMarkers.TryGetValue(FieldKey(field), out var marker)
                && !facts.Any(f => f.FieldCodes.Contains(FieldKey(field), StringComparer.OrdinalIgnoreCase) || marker.IsMatch(f.Text)))
            {
                dropped.Add(field.DisplayName ?? FieldKey(field));
                continue;
            }
            // People tables never carry placeholders such as «(افتراض: اسم المحلل)»: an unknown cell stays empty.
            if (PeopleTables.Contains(FieldKey(field)))
                value = CleanPeopleTable(value, string.Join(" ", facts.Select(f => f.Text)));
            if (ItemFields.Contains(FieldKey(field)))
                value = LimitItems(value, facts
                    .Where(f => f.FieldCodes.Contains(FieldKey(field), StringComparer.OrdinalIgnoreCase))
                    .Sum(f => StatedItems(f.Text)));
            if (string.IsNullOrWhiteSpace(value)) continue;
            values[field.FieldId] = value;
        }
        if (dropped.Count > 0)
            _logger.LogInformation("Dropped unbacked fields {Fields} from the {SectionCode} build in session {SessionId}",
                string.Join(", ", dropped), sectionCode, sessionId);
        if (values.Count == 0)
        {
            _logger.LogWarning("Section builder returned no usable fields for {SectionCode} in session {SessionId}", sectionCode, sessionId);
            return null;
        }

        var document = await _documents.GetDocumentBySessionIdAsync(sessionId)
                       ?? throw new InvalidOperationException($"Document record not found for session {sessionId}.");
        // A BA-owned value that carries no content (blank, "[]", or a list wiped to "[") is filled like an empty field.
        var emptyFieldIds = fields
            .Where(f => values.ContainsKey(f.FieldId) && FieldContentComparer.IsEmpty(CurrentValueText(f)))
            .Select(f => f.FieldId)
            .ToHashSet();
        var skippedIds = await _documents.SaveAgentSectionFieldsAsync(sessionId, section.SectionId, document.Id, values, emptyFieldIds);

        var proposals = fields
            .Where(f => skippedIds.Contains(f.FieldId))
            .Select(f => new AgentFieldProposal
            {
                FieldCode = FieldKey(f),
                FieldId = f.FieldId,
                FieldName = f.DisplayName,
                Value = values[f.FieldId],
                Reason = "صياغة مقترحة من بناء القسم لحقل سبق أن عدّلته بنفسك."
            })
            .ToList();

        var openPoints = outcome.Data.OpenPoints.ToList();
        openPoints.AddRange(dropped.Select(name => $"لم تُذكر بيانات «{name}» في المحادثة، فبقي الحقل فارغاً."));
        return new DraftOutcome(outcome.Data.Summary ?? string.Empty, openPoints, proposals, outcome.LatencyMs);
    }

    /// <summary>
    /// Extracts the use cases the analyst described, creates or extends them in the use-case editor and runs the four
    /// use-case agents on each, so the section is complete without opening the editor. Null when nothing could be extracted.
    /// </summary>
    private async Task<DraftOutcome?> DraftUseCasesAsync(
        Session session, WizardStateDto wizardState, WizardSectionDto section, int index, GatheringStateDto state)
    {
        var sessionId = session.SessionId;
        var existing = new List<UseCaseDetailDto>();
        foreach (var summary in await _useCases.GetUseCasesBySessionIdAsync(sessionId))
            if (await _useCases.GetUseCaseByIdAsync(summary.Id) is { } detail)
                existing.Add(detail);

        var history = await _conversations.GetMessagesAsync(sessionId, ConversationScopes.Gathering, UseCasesSectionCode, UseCaseHistoryMessages);
        var request = new N8nSectionBuildRequest
        {
            Mode = "use_cases",
            SessionId = sessionId,
            ProjectName = session.ProjectName,
            Section = ToSectionContext(section, index, state, null, new Dictionary<int, string?>(), FullValueLimit),
            Facts = state.Sections[UseCasesSectionCode].Facts.Select(f => f.Text).ToList(),
            RelatedHistory = ToHistory(history),
            OtherSections = OtherSectionSummaries(wizardState, state, section.SectionId),
            ExistingUseCases = existing.Select(uc => new AgentUseCase
            {
                ExistingCode = uc.UcCode,
                Title = uc.Title,
                Role = uc.Role,
                UcType = uc.UcType,
                Description = ClipText(uc.Description, 800),
                Notes = ClipText(uc.Notes, 800)
            }).ToList()
        };

        var outcome = await _n8n.CallSectionBuilderAsync(request, _settings.SectionBuilderEndpoint,
            TimeSpan.FromSeconds(Math.Max(30, _settings.SectionBuilderTimeoutSeconds)));
        await LogAgentCallAsync("brs_use_case_build", UseCasesSectionCode, sessionId, "extract use cases", outcome);
        if (!outcome.Success || outcome.Data is null) return null;

        var toEnrich = new List<int>();
        var created = 0;
        foreach (var uc in outcome.Data.UseCases.Where(u => !string.IsNullOrWhiteSpace(u.Title)))
        {
            var title = ClipText(uc.Title.Trim(), 300);
            var match = existing.FirstOrDefault(e => string.Equals(e.UcCode, uc.ExistingCode?.Trim(), StringComparison.OrdinalIgnoreCase))
                        ?? existing.FirstOrDefault(e => NormalizeArabic(e.Title) == NormalizeArabic(title));
            var ucType = uc.UcType is "screen" or "action-only" or "integration" ? uc.UcType : "screen";

            int id;
            if (match is null)
            {
                id = await _useCases.CreateUseCaseAsync(sessionId, new CreateUseCaseRequest { Title = title, UcType = ucType, Role = uc.Role?.Trim() });
                created++;
            }
            else
            {
                id = match.Id;
            }

            await _useCases.UpdateUseCaseMainDataAsync(id, new UpdateUseCaseMainDataRequest
            {
                Role = match is null ? null : NullIfBlank(uc.Role),
                Description = NullIfBlank(uc.Description),
                Inputs = NullIfBlank(uc.Inputs),
                Outputs = NullIfBlank(uc.Outputs),
                IntegrationPoints = NullIfBlank(uc.IntegrationPoints),
                Notes = NullIfBlank(uc.Notes)
            });
            if (!toEnrich.Contains(id)) toEnrich.Add(id);
        }

        if (toEnrich.Count == 0 && existing.Count == 0)
        {
            _logger.LogWarning("Use-case extraction returned no use cases in session {SessionId}", sessionId);
            return null;
        }

        // Main data, business rules, screen fields and system messages for every new or extended use case.
        foreach (var id in toEnrich)
        {
            try
            {
                await _useCaseAgents.RunAllAsync(sessionId, id, session.ProjectName);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Use-case agents failed for use case {UseCaseId} in session {SessionId}", id, sessionId);
            }
        }

        var updated = toEnrich.Count - created;
        var summaryText = string.IsNullOrWhiteSpace(outcome.Data.Summary)
            ? $"أُنشئت {created} حالة استخدام وحُدّثت {updated}، مع قواعد العمل والحقول ورسائل النظام لكل منها."
            : outcome.Data.Summary;
        return new DraftOutcome(summaryText, outcome.Data.OpenPoints, new List<AgentFieldProposal>(), outcome.LatencyMs);
    }

    private static List<N8nHistoryMessage> ToHistory(IEnumerable<ConversationMessageDto> messages) =>
        messages.Select(m => new N8nHistoryMessage { Role = m.Role, Content = ClipText(m.Content, HistoryContentLimit) }).ToList();

    private static List<N8nSectionSummary> OtherSectionSummaries(WizardStateDto wizardState, GatheringStateDto state, int sectionId) =>
        wizardState.Sections
            .Where(s => s.SectionId != sectionId)
            .Select(s => (Section: s, Entry: state.Sections[SectionKey(s)]))
            .Where(x => x.Entry.Facts.Count > 0)
            .Select(x => new N8nSectionSummary
            {
                Name = x.Section.DisplayName,
                Facts = x.Entry.Facts.TakeLast(FactsPerSectionInPrompt).Select(f => f.Text).ToList()
            })
            .ToList();

    private async Task FailBuildAsync(string sessionId, string userId, string sectionCode, string? sectionName)
    {
        try
        {
            var wizardState = await _wizard.GetWizardStateAsync(sessionId);
            if (wizardState is not null)
            {
                using (await _gate.LockStateAsync(sessionId))
                {
                    var state = await LoadStateAsync(sessionId, wizardState);
                    if (state.Sections.TryGetValue(sectionCode, out var entry))
                    {
                        entry.Status = GatheringStatuses.Ready;
                        entry.BuildStartedAt = null;
                        await SaveStateAsync(sessionId, state);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not reset build state for {SectionCode} in session {SessionId}", sectionCode, sessionId);
        }

        var name = string.IsNullOrWhiteSpace(sectionName) ? "القسم" : $"قسم «{sectionName}»";
        _sse.Push(userId, "SectionBuildFailed", new SectionBuildFailedDto
        {
            SessionId = sessionId,
            SectionCode = sectionCode,
            SectionName = sectionName ?? string.Empty,
            Message = $"تعذر بناء {name} الآن. يمكنك إعادة المحاولة بعد قليل."
        });
    }

    // ── Gathering state ──────────────────────────────────────────────────────

    private async Task<GatheringStateDto> LoadStateAsync(string sessionId, WizardStateDto wizardState)
    {
        var state = ConversationJson.Deserialize<GatheringStateDto>(await _conversations.GetGatheringStateAsync(sessionId))
                    ?? new GatheringStateDto();
        state.Sections = new Dictionary<string, SectionGatheringDto>(state.Sections, StringComparer.OrdinalIgnoreCase);

        foreach (var section in wizardState.Sections)
        {
            var key = SectionKey(section);
            if (!state.Sections.TryGetValue(key, out var entry))
                state.Sections[key] = entry = new SectionGatheringDto();

            // A build that is no longer running (app restart) must not block the section forever.
            if (entry.Status == GatheringStatuses.Building && !_gate.IsBuilding(sessionId, key))
                entry.Status = GatheringStatuses.Ready;
        }

        var current = NormalizeCode(state.CurrentSectionCode);
        state.CurrentSectionCode = current is not null && wizardState.Sections.Any(s => SectionKey(s) == current)
            ? current
            : SectionKey(NextSection(wizardState.Sections, state, null) ?? wizardState.Sections[0]);
        return state;
    }

    private Task SaveStateAsync(string sessionId, GatheringStateDto state) =>
        _conversations.UpdateGatheringStateAsync(sessionId, ConversationJson.Serialize(state));

    /// <summary>Merges the agent's turn into the state; returns the built sections that received new facts.</summary>
    private static HashSet<string> MergeAgentResult(
        GatheringStateDto state, List<WizardSectionDto> sections, N8nConversationResult result, string mode, string focusCode,
        IReadOnlyDictionary<string, string> fieldOwner)
    {
        var known = sections.Select(SectionKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var staleBuilt = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var fact in result.Facts)
        {
            var text = fact.Text?.Trim();
            if (string.IsNullOrEmpty(text)) continue;
            var tags = fact.FieldCodes.Select(NormalizeCode).Where(c => c is not null).Select(c => c!).Distinct().ToList();
            var code = RouteFact(NormalizeCode(fact.SectionCode), text, tags, known, fieldOwner);
            if (code is null) continue;

            var entry = state.Sections[code];
            if (entry.Facts.Any(f => IsSameFact(f.Text, text))) continue;

            entry.Facts.Add(new GatheredFactDto
            {
                Text = ClipText(text, 1000),
                FieldCodes = tags.Where(t => fieldOwner.TryGetValue(t, out var owner) && owner == code).ToList()
            });
            if (entry.Status == GatheringStatuses.NotStarted) entry.Status = GatheringStatuses.Gathering;
            if (entry.Status == GatheringStatuses.Built && mode != ConversationModes.SectionChat) staleBuilt.Add(code);
        }

        foreach (var readiness in result.SectionReadiness)
        {
            var code = NormalizeCode(readiness.SectionCode);
            if (code is null || !known.Contains(code)) continue;

            var entry = state.Sections[code];
            if (entry.Status == GatheringStatuses.Built) continue;
            // Small models recompute readiness from scratch each turn; facts only accumulate, so readiness does too.
            entry.Readiness = Math.Max(entry.Readiness, Math.Clamp(readiness.Readiness, 0, 100));
            entry.Missing = readiness.Missing
                .Where(m => !string.IsNullOrWhiteSpace(m))
                .Select(m => ClipText(m.Trim(), 200))
                .Take(6)
                .ToList();
        }

        if (mode == ConversationModes.SectionChat) return staleBuilt;

        if (state.Sections[focusCode].Status == GatheringStatuses.NotStarted)
            state.Sections[focusCode].Status = GatheringStatuses.Gathering;

        if (result.ReadyToBuild is { Ready: true } ready
            && NormalizeCode(ready.SectionCode) is { } readyCode
            && known.Contains(readyCode)
            && state.Sections[readyCode].Status is GatheringStatuses.Gathering or GatheringStatuses.NotStarted
            && state.Sections[readyCode].Facts.Count >= MinFacts(readyCode))
        {
            state.Sections[readyCode].Status = GatheringStatuses.Ready;
        }

        var nextCode = NormalizeCode(result.CurrentSectionCode);
        if (nextCode is not null && known.Contains(nextCode))
        {
            state.CurrentSectionCode = nextCode;
            if (state.Sections[nextCode].Status == GatheringStatuses.NotStarted)
                state.Sections[nextCode].Status = GatheringStatuses.Gathering;
        }
        return staleBuilt;
    }

    /// <summary>field code → code of the section that owns it.</summary>
    private static Dictionary<string, string> FieldOwners(IReadOnlyDictionary<string, List<FieldWithValueDto>> fieldsBySection)
    {
        var owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (code, fields) in fieldsBySection)
            foreach (var field in fields)
                owners.TryAdd(FieldKey(field), code);
        return owners;
    }

    // Document administration (author, approver, approval date). Two signals are required: «المراجع» and «المعتمد» alone
    // also appear in business content (a reviewer role, «النموذج المعتمد»).
    private static readonly (Regex Pattern, string FieldCode)[] AdminSignals =
    {
        (new Regex(@"(المحلل|معد الوثيقة|إعداد الوثيقة)\s*[:：]", RegexOptions.Compiled), "CHANGE_LOG"),
        (new Regex(@"\b[Vv]\d+(\.\d+)+\b|رقم الإصدار|رقم النسخة", RegexOptions.Compiled), "CHANGE_LOG"),
        (new Regex(@"المعتمد(?!ة)\s*[:：]?\s*(هو\s+)?[ء-ي]{3,}\s+[ء-ي]{3,}", RegexOptions.Compiled), "APPROVAL_LIST"),
        (new Regex(@"تاريخ الاعتماد|اعتماد الوثيقة|معتمد الوثيقة", RegexOptions.Compiled), "APPROVAL_LIST"),
        (new Regex(@"مراجع الوثيقة|مراجعة الوثيقة", RegexOptions.Compiled), "REVIEW_LIST")
    };

    /// <summary>
    /// The section a fact belongs to. Small models file facts under the section being discussed even when they tag
    /// another section's field (or name another section as the tag), so the tags win over the declared section.
    /// </summary>
    private static string? RouteFact(
        string? declared, string text, List<string> tags, HashSet<string> known, IReadOnlyDictionary<string, string> fieldOwner)
    {
        var target = declared is not null && known.Contains(declared) ? declared : null;

        // A tag that names a section («BUSINESS_RULES») routes the fact to that section.
        var sectionTag = tags.FirstOrDefault(t => known.Contains(t) && t != target);
        if (sectionTag is not null)
        {
            target = sectionTag;
            if (fieldOwner.Where(kv => kv.Value == sectionTag).Select(kv => kv.Key).ToList() is { Count: 1 } only)
                tags.Add(only[0]);
        }

        var owners = tags.Select(t => fieldOwner.GetValueOrDefault(t)).Where(o => o is not null).Select(o => o!).Distinct().ToList();
        if (owners.Count > 0 && (target is null || !owners.Contains(target)))
            target = owners[0];

        // Administration details given while another section is discussed («المحلل: … المعتمد: … تاريخ الاعتماد …»).
        var adminCodes = AdminSignals.Where(s => s.Pattern.IsMatch(text)).Select(s => s.FieldCode).ToList();
        if (adminCodes.Count >= 2 && !tags.Any(t => AdminSignals.Any(s => s.FieldCode == t))
            && adminCodes.Select(c => fieldOwner.GetValueOrDefault(c)).FirstOrDefault(o => o is not null) is { } adminSection)
        {
            target = adminSection;
            tags.AddRange(adminCodes.Distinct().Where(fieldOwner.ContainsKey));
        }

        return target;
    }

    /// <summary>
    /// The model paraphrases administration details and has swapped who wrote and who approved the document
    /// («المحلل: وائل … المعتمد كريم …» became «المعتمد هو وائل»). The analyst's own words are kept as a fact as well,
    /// and the builder is told that quoted words win.
    /// </summary>
    private static void AddVerbatimAdminFact(
        GatheringStateDto state, string userText, IReadOnlyDictionary<string, string> fieldOwner, HashSet<string> staleBuilt)
    {
        var codes = AdminSignals.Where(s => s.Pattern.IsMatch(userText)).Select(s => s.FieldCode).Distinct().Where(fieldOwner.ContainsKey).ToList();
        if (AdminSignals.Count(s => s.Pattern.IsMatch(userText)) < 2 || codes.Count == 0) return;
        var code = fieldOwner[codes[0]];
        if (!state.Sections.TryGetValue(code, out var entry)) return;

        var text = $"{VerbatimPrefix}«{ClipText(userText.Trim(), 900)}»";
        if (entry.Facts.Any(f => f.Text == text)) return;
        entry.Facts.Add(new GatheredFactDto { Text = text, FieldCodes = codes });
        if (entry.Status == GatheringStatuses.NotStarted) entry.Status = GatheringStatuses.Gathering;
        if (entry.Status == GatheringStatuses.Built) staleBuilt.Add(code);
    }

    private const string VerbatimPrefix = "نص المحلل حرفياً: ";

    /// <summary>The same fact reworded by the model counts as known (normalised text contained, or near-identical words).</summary>
    private static bool IsSameFact(string existing, string candidate)
    {
        var a = NormalizeArabic(existing);
        var b = NormalizeArabic(candidate);
        if (a == b || (b.Length > 20 && a.Contains(b))) return true;
        var wa = a.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var wb = b.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        if (wa.Count == 0 || wb.Count == 0) return false;
        var common = wa.Intersect(wb).Count();
        return (double)common / wa.Union(wb).Count() >= 0.85;
    }

    private static string NormalizeArabic(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var text = Regex.Replace(value, @"[ً-ْـ]", "");
        text = Regex.Replace(text, "[أإآ]", "ا").Replace('ة', 'ه').Replace('ى', 'ي');
        text = Regex.Replace(text, @"[^\w\s]", " ");
        return Regex.Replace(text, @"\s+", " ").Trim().ToLowerInvariant();
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // Lists and tables the builder kept padding with generic rows nobody stated (14 messages for 4 notifications).
    private static readonly HashSet<string> ItemFields = new(StringComparer.OrdinalIgnoreCase)
        { "MESSAGES_TABLE", "BUSINESS_RULES_LIST", "OUT_OF_SCOPE", "ASSUMPTIONS", "REFERENCES" };

    /// <summary>
    /// Drops assumption-only lines and caps the item count: one analyst fact rarely carries more than a couple of
    /// items, and padded rows come after the stated ones. Table header and separator rows are kept.
    /// </summary>
    private static string LimitItems(string value, int taggedFacts)
    {
        var lines = value.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        var header = lines.TakeWhile((l, i) => l.TrimStart().StartsWith('|') && (i == 0 || Regex.IsMatch(l, @"^\s*\|[\s:\-|]+\|\s*$"))).ToList();
        var items = lines.Skip(header.Count)
            .Where(l => !Regex.IsMatch(l.Trim(), @"^\(?\s*افتراض"))
            .ToList();
        var cap = Math.Max(2, taggedFacts);
        return string.Join("\n", header.Concat(items.Take(cap)));
    }

    /// <summary>Items one fact states: its sentences (or «MSGnn» codes when the analyst listed codes).</summary>
    private static int StatedItems(string fact)
    {
        var codes = Regex.Matches(fact, @"\bMSG\d+", RegexOptions.IgnoreCase).Count;
        var sentences = fact.Split(new[] { '.', '؛', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries).Count(p => p.Trim().Length > 8);
        return Math.Max(1, Math.Max(codes, sentences));
    }

    private static readonly (string English, string Arabic)[] StatusLabels =
        { ("Draft", "مسودة"), ("Under Review", "قيد المراجعة"), ("Final", "نهائية"), ("Approved", "معتمدة") };

    /// <summary>Removes placeholders, titles the analyst never used and English status labels from people tables.</summary>
    private static string CleanPeopleTable(string value, string factText)
    {
        value = Regex.Replace(value, @"\(\s*افتراض[^)]*\)", string.Empty);
        foreach (Match title in Regex.Matches(value, @"(?<=\|\s*)(م|أ|د|المهندس|الأستاذ|الدكتور)\s*[/\.]\s*"))
            if (!factText.Contains(title.Value.Trim()))
                value = value.Replace(title.Value, string.Empty);
        foreach (var (english, arabic) in StatusLabels)
            value = Regex.Replace(value, $@"(?<=\|\s*){english}(?=\s*\|)", arabic, RegexOptions.IgnoreCase);
        return value;
    }

    private static readonly HashSet<string> PeopleTables = new(StringComparer.OrdinalIgnoreCase) { "CHANGE_LOG", "REVIEW_LIST", "APPROVAL_LIST" };

    /// <summary>
    /// Optional fields the builder may only fill when the analyst gave something for them: a fact tagged with the field,
    /// or a fact that plainly speaks about it.
    /// </summary>
    private static readonly Dictionary<string, Regex> EvidenceMarkers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["REFERENCES"] = new Regex(@"مرجع|المراجع النظامية|الأنظمة واللوائح|لائحة|دليل", RegexOptions.Compiled),
        ["ASSUMPTIONS"] = new Regex(@"افتراض|نفترض|يفترض", RegexOptions.Compiled),
        ["OUT_OF_SCOPE"] = new Regex(@"خارج النطاق|خارج نطاق|لا يشمل|ليس ضمن|لن يشمل|لاحقا|لاحقاً", RegexOptions.Compiled),
        ["CHANGE_LOG"] = new Regex(@"\b[Vv]\d+(\.\d+)+\b|الإصدار|الاصدار|النسخة|المحلل\s*[:：]|إعداد الوثيقة", RegexOptions.Compiled),
        ["REVIEW_LIST"] = new Regex(@"مراجع الوثيقة|مراجعة الوثيقة|قائمة المراجعة", RegexOptions.Compiled),
        ["APPROVAL_LIST"] = new Regex(@"المعتمد(?!ة)|الاعتماد|قائمة الاعتماد", RegexOptions.Compiled)
    };

    /// <summary>The first section after <paramref name="afterCode"/> (wrapping around) that is not built or building.</summary>
    private static WizardSectionDto? NextSection(List<WizardSectionDto> sections, GatheringStateDto state, string? afterCode)
    {
        var start = afterCode is null ? 0 : sections.FindIndex(s => SectionKey(s) == afterCode) + 1;
        for (var offset = 0; offset < sections.Count; offset++)
        {
            var candidate = sections[(start + offset) % sections.Count];
            var key = SectionKey(candidate);
            if (key == afterCode) continue;
            var status = state.Sections.TryGetValue(key, out var entry) ? entry.Status : GatheringStatuses.NotStarted;
            if (status is not (GatheringStatuses.Built or GatheringStatuses.Building)) return candidate;
        }
        return null;
    }

    private static List<GatheringSectionView> BuildSectionViews(WizardStateDto wizardState, GatheringStateDto state) =>
        wizardState.Sections
            .Select((section, index) =>
            {
                var entry = state.Sections.TryGetValue(SectionKey(section), out var found) ? found : new SectionGatheringDto();
                return new GatheringSectionView
                {
                    SectionId = section.SectionId,
                    Index = index,
                    Code = SectionKey(section),
                    Name = section.DisplayName,
                    Status = entry.Status,
                    WizardStatus = section.Status,
                    Readiness = entry.Readiness,
                    FactCount = entry.Facts.Count,
                    Missing = entry.Missing
                };
            })
            .ToList();

    // ── Agent payload helpers ────────────────────────────────────────────────

    /// <param name="detail">False sends only each field's code, name and kind (sections the turn is not about).</param>
    private static N8nSectionContext ToSectionContext(
        WizardSectionDto section, int index, GatheringStateDto state, List<FieldWithValueDto>? fields,
        IReadOnlyDictionary<int, string?> sources, int valueLimit, bool detail = true)
    {
        var entry = state.Sections[SectionKey(section)];
        return new N8nSectionContext
        {
            Code = SectionKey(section),
            Name = section.DisplayName,
            Order = index + 1,
            Status = entry.Status,
            Readiness = entry.Readiness,
            Facts = entry.Facts.TakeLast(FactsPerSectionInPrompt).Select(f => f.Text).ToList(),
            Fields = fields?.Select(field => new N8nFieldContext
            {
                Code = FieldKey(field),
                Name = field.DisplayName ?? string.Empty,
                Kind = FieldKind(field.FieldType),
                Columns = detail ? ReadColumns(field.FieldOptions) : new List<string>(),
                Required = field.IsRequired,
                Guidance = detail ? ClipText(FirstNonEmpty(field.EnhancedPrompt, field.Prompt, field.HelpText), GuidanceLimit) : string.Empty,
                ExampleOutput = detail && !string.IsNullOrWhiteSpace(field.ExampleOutput) ? ClipText(field.ExampleOutput, GuidanceLimit) : null,
                Value = detail ? ClipText(CurrentValueText(field), valueLimit) : string.Empty,
                Source = detail ? sources.GetValueOrDefault(field.FieldId) : null
            }).ToList()
        };
    }

    private static AgentQuestion? SanitizeQuestion(AgentQuestion? question)
    {
        if (question is null || string.IsNullOrWhiteSpace(question.Text)) return null;
        var type = question.Type is "open" or "single" or "multi" or "yesno" ? question.Type : "open";
        return new AgentQuestion
        {
            Text = ClipText(question.Text.Trim(), 500),
            Type = type,
            Options = type is "single" or "multi"
                ? question.Options.Where(o => !string.IsNullOrWhiteSpace(o)).Select(o => ClipText(o.Trim(), 120)).Distinct().Take(6).ToList()
                : new List<string>()
        };
    }

    private static bool IsBuildQuestion(AgentQuestion? question) =>
        question is { Type: "yesno" } && question.Text.Contains("بناء");

    /// <summary>
    /// The model sometimes flags one section ready while its question offers to build another («هل نبدأ ببناء قسم
    /// حالات الاستخدام؟» with readyToBuild = BUSINESS_RULES), so «نعم» built the wrong section. A build question that names
    /// a section decides the offer.
    /// </summary>
    private static AgentReadyToBuild? AlignOfferWithQuestion(
        AgentQuestion? question, AgentReadyToBuild? offer, List<WizardSectionDto> sections, GatheringStateDto state, string mode)
    {
        if (mode == ConversationModes.SectionChat || !IsBuildQuestion(question)) return offer;
        var named = sections
            .Where(s => !string.IsNullOrWhiteSpace(s.DisplayName) && question!.Text.Contains(s.DisplayName))
            .OrderByDescending(s => s.DisplayName.Length)
            .FirstOrDefault();
        if (named is null) return offer;
        var code = SectionKey(named);
        var entry = state.Sections[code];
        return entry.Status == GatheringStatuses.Ready
               || (entry.Status == GatheringStatuses.Gathering && entry.Facts.Count >= MinFacts(code))
            ? new AgentReadyToBuild { SectionCode = code, Ready = true }
            : null;
    }

    private static AgentReadyToBuild? ReadyToBuildFor(AgentReadyToBuild? ready, GatheringStateDto state, string mode)
    {
        if (mode == ConversationModes.SectionChat || ready is not { Ready: true }) return null;
        var code = NormalizeCode(ready.SectionCode);
        return code is not null && state.Sections.TryGetValue(code, out var entry) && entry.Status == GatheringStatuses.Ready
            ? new AgentReadyToBuild { SectionCode = code, Ready = true }
            : null;
    }

    /// <summary>
    /// Deterministic readiness: small models often gather every required fact without flagging the section ready.
    /// A section with enough facts whose required fields all have a tagged fact (or a value the analyst wrote) becomes
    /// ready and is offered for building. A pre-filled value such as the project title does not count.
    /// </summary>
    private static AgentReadyToBuild? ApplyCoverageReadiness(
        GatheringStateDto state, IReadOnlyDictionary<string, List<FieldWithValueDto>> fieldsBySection,
        IReadOnlyDictionary<int, string?> sources, string mode, string focusCode)
    {
        if (mode == ConversationModes.SectionChat) return null;

        string? offered = null;
        foreach (var (code, fields) in fieldsBySection)
        {
            if (!state.Sections.TryGetValue(code, out var entry)
                || entry.Status is not (GatheringStatuses.Gathering or GatheringStatuses.Ready))
                continue;

            if (entry.Facts.Count < MinFacts(code)) continue;

            var covered = fields.Where(f => f.IsRequired).All(field =>
                (sources.GetValueOrDefault(field.FieldId) == FieldValueSources.User && !string.IsNullOrWhiteSpace(CurrentValueText(field)))
                || entry.Facts.Any(fact => fact.FieldCodes.Contains(FieldKey(field), StringComparer.OrdinalIgnoreCase)));
            if (!covered) continue;

            entry.Status = GatheringStatuses.Ready;
            if (offered is null || code == focusCode) offered = code;
        }

        return offered is null ? null : new AgentReadyToBuild { SectionCode = offered, Ready = true };
    }

    private static List<AgentFieldProposal> ResolveProposals(IEnumerable<AgentFieldProposal> proposals, List<FieldWithValueDto> fields)
    {
        var byCode = fields.GroupBy(FieldKey).ToDictionary(g => g.Key, g => g.First());
        var resolved = new List<AgentFieldProposal>();
        foreach (var proposal in proposals)
        {
            if (string.IsNullOrWhiteSpace(proposal.Value)
                || !byCode.TryGetValue(NormalizeCode(proposal.FieldCode) ?? string.Empty, out var field))
                continue;

            resolved.Add(new AgentFieldProposal
            {
                FieldCode = FieldKey(field),
                FieldId = field.FieldId,
                FieldName = field.DisplayName,
                Value = proposal.Value.Trim(),
                Reason = ClipText(proposal.Reason?.Trim(), 300)
            });
        }
        return resolved;
    }

    private static int MinFacts(string sectionCode) =>
        sectionCode == UseCasesSectionCode ? MinFactsForUseCases : MinFactsForSection;

    /// <summary>Openers that accept the previous question, and verbs that ask for the build outright.</summary>
    private static readonly string[] AffirmativeOpeners =
        { "نعم", "أجل", "اجل", "أكيد", "اكيد", "تمام", "طيب", "موافق", "ماشي", "اوكي", "أوكي", "ok", "okay", "yes" };

    private static readonly string[] BuildVerbs = { "ابدأ", "ابدا", "نبدأ", "لنبدأ", "ابنِ", "ابن ", "هيا" };

    private static bool IsBuildAcceptance(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0 || trimmed.Length > MaxAcceptanceLength) return false;
        foreach (var verb in BuildVerbs)
            if (trimmed.Contains(verb, StringComparison.OrdinalIgnoreCase)) return true;
        foreach (var opener in AffirmativeOpeners)
            if (trimmed.StartsWith(opener, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>The section the previous expert turn offered to build, while that offer is still open.</summary>
    private async Task<string?> PendingBuildOfferAsync(string sessionId, GatheringStateDto state)
    {
        var recent = await _conversations.GetMessagesAsync(sessionId, ConversationScopes.Gathering, null, 1);
        var last = recent.LastOrDefault();
        if (last is null || last.Role != ConversationRoles.Assistant) return null;

        var payload = ConversationJson.Deserialize<AssistantMessagePayload>(last.PayloadJson);
        // Only a yes/no build question is accepted by «نعم»; any other question is answered, not accepted.
        // A yes/no question about something else («هل نمنع تكرار اسم القالب؟») carried a stale offer and started a build.
        if (payload?.ReadyToBuild is not { Ready: true } ready || !IsBuildQuestion(payload.Question)) return null;

        var code = NormalizeCode(ready.SectionCode);
        if (code is null || !state.Sections.TryGetValue(code, out var entry)) return null;
        return entry.Status == GatheringStatuses.Ready
               || (entry.Status == GatheringStatuses.Gathering && entry.Facts.Count >= MinFacts(code))
            ? code
            : null;
    }

    private async Task LogAgentCallAsync<T>(string operation, string sectionCode, string sessionId, string prompt, AgentCallOutcome<T> outcome)
        where T : class
    {
        await _aiLog.InsertLogAsync(new AiInteractionLog
        {
            // AiInteractionLog.SessionId is an int in the model; the session id travels in PromptSent instead.
            SessionId = 0,
            FieldCode = ClipText(sectionCode, 100),
            OperationType = operation,
            ModelUsed = "n8n/brs-agent",
            PromptSent = ClipText($"[{sessionId}] {prompt}", 4000),
            ResponseReceived = string.IsNullOrEmpty(outcome.RawResponse) ? null : ClipText(outcome.RawResponse, 8000),
            ProcessingTimeMs = outcome.LatencyMs,
            Success = outcome.Success,
            ErrorMessage = outcome.Success ? null : $"{outcome.ErrorKind}: {outcome.TechnicalError}",
            CreatedAt = DateTime.UtcNow
        });
    }

    private async Task TryDeleteMessageAsync(string sessionId, long messageId)
    {
        try
        {
            await _conversations.DeleteMessageAsync(sessionId, messageId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not remove unanswered message {MessageId} in session {SessionId}", messageId, sessionId);
        }
    }

    // ── Small helpers ────────────────────────────────────────────────────────

    private static string SectionKey(WizardSectionDto section) =>
        string.IsNullOrWhiteSpace(section.Code) ? $"SECTION_{section.SectionId}" : section.Code.Trim().ToUpperInvariant();

    private static string FieldKey(FieldWithValueDto field) =>
        string.IsNullOrWhiteSpace(field.FieldCode) ? $"FIELD_{field.FieldId}" : field.FieldCode.Trim().ToUpperInvariant();

    private static string? NormalizeCode(string? code) =>
        string.IsNullOrWhiteSpace(code) ? null : code.Trim().ToUpperInvariant();

    private static string FieldKind(int fieldType) => fieldType switch
    {
        8 or 9 or 10 => "table",
        7 => "list",
        _ => "text"
    };

    private static string CurrentValueText(FieldWithValueDto field)
    {
        var current = field.CurrentValue?.ToString();
        return !string.IsNullOrWhiteSpace(current) ? current : field.AiEnhancedValue ?? string.Empty;
    }

    private static List<string> ReadColumns(string? fieldOptions)
    {
        if (string.IsNullOrWhiteSpace(fieldOptions)) return new List<string>();
        try
        {
            using var document = JsonDocument.Parse(fieldOptions);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("columns", out var columns)
                || columns.ValueKind != JsonValueKind.Array)
                return new List<string>();

            return columns.EnumerateArray()
                .Select(column => column.ValueKind switch
                {
                    JsonValueKind.String => column.GetString(),
                    JsonValueKind.Object when column.TryGetProperty("name", out var name) => name.GetString(),
                    JsonValueKind.Object when column.TryGetProperty("label", out var label) => label.GetString(),
                    _ => null
                })
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(name => name!)
                .ToList();
        }
        catch (JsonException)
        {
            return new List<string>();
        }
    }

    private static string FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? string.Empty;

    private static string ClipText(string? value, int limit) =>
        string.IsNullOrEmpty(value) ? string.Empty : value.Length <= limit ? value : value[..limit];
}
