// wwwroot/js/document-app.js - Enhanced with Dynamic Fields Support
// BUILD_VERSION: 2026-04-12-FIX-V4
console.log('%c[BRS App] BUILD_VERSION: 2026-04-12-FIX-V4', 'color: red; font-size: 16px; font-weight: bold;');
class DocumentGeneratorApp {
    constructor() {
        this.currentSessionId = null;
        this.selectedTemplate = null;
        this.selectedSections = [];
        this.templates = [];
        this.sections = [];
        this.sessions = {};
        this.bookmarks = [];
        this.currentProgress = null;
        this.generatedDocument = null;
        this.contextMenuTarget = null;
        this.connection = null;
        this.connectionState = 'Disconnected';
        this.reconnectAttempts = 0;
        this.maxReconnectAttempts = 5;

        // Dynamic fields properties
        this.currentDynamicFields = [];
        this.dynamicFieldsProgress = null;
        this.isInDynamicFieldsMode = false;

        // Wizard Document Builder (005-simplify-brs-builder)
        this.wizardState = null;
        this.activeTab = 'input';
        this.sectionFieldValues = {};   // { sectionId: { fieldId: value } }
        this.sectionFieldsCache = {};   // { sectionId: FieldWithValueDto[] } — T034/T036
        this.currentSectionFields = null; // SectionFieldsDto from server
        this.previewNewCount = 0;

        this.invokCount = 0;
        this.eventCount = 0;

        // Get user info from global variable
        this.currentUser = window.currentUser || null;

        this.init();
    }

    init() {
        this.bindEvents();
        this.initRest();
        this.initSse();
    }

    // ── REST initializer ─────────────────────────────────────────────────────
    async initRest() {
        try {
            this.connectionState = 'Connected';
            this.showConnectionStatus('جاهز', 'success');
            await Promise.all([
                this.loadTemplates(),
                this.loadSessions(),
                this.loadBookmarks()
            ]);
            // Auto-open session from URL route or query string
            const urlParam = new URLSearchParams(window.location.search).get('sessionId');
            const autoId = window.initialSessionId || urlParam;
            if (autoId) {
                await this.continueSessionById(autoId);
            } else {
                // No auto-session: show welcome screen and new-document button
                $('#welcomeContent').show();
                $('#newDocumentBtn').show();
            }
        } catch (err) {
            console.error('Init error:', err);
            this.showConnectionError();
        }
    }

    // ── Server-Sent Events ───────────────────────────────────────────────────
    initSse() {
        if (!window.EventSource) return; // browser doesn't support SSE
        const es = new EventSource('/api/sse/connect', { withCredentials: true });
        this._sse = es;

        es.addEventListener('connected', () => {
            console.log('[SSE] connected');
        });

        es.addEventListener('ping', () => { /* keepalive — no-op */ });

        es.addEventListener('FieldProcessingComplete', (e) => {
            const data = JSON.parse(e.data);
            if (this.activeTab === 'input') {
                this.previewNewCount++;
                this.updatePreviewBadge();
            } else {
                this.renderPreviewTab();
            }
            const cachedFields = this.sectionFieldsCache[data.sectionId];
            if (cachedFields && data.enhancedValue) {
                const field = cachedFields.find(f => f.fieldId === data.fieldId);
                if (field) {
                    field.aiEnhancedValue = data.enhancedValue;
                    field.aiProcessingStatus = 2;
                    if (data.contradictions) field.aiContradictions = JSON.stringify(data.contradictions);
                    if (data.suggestions) field.aiSuggestions = JSON.stringify(data.suggestions);
                }
                this.refreshSectionSummaryCard(data.sectionId);
            }
            if (this.currentSectionFields && this.currentSectionFields.sectionId === data.sectionId) {
                const f2 = this.currentSectionFields.fields.find(f => f.fieldId === data.fieldId);
                if (f2) {
                    f2.aiEnhancedValue = data.enhancedValue;
                    f2.aiProcessingStatus = 2;
                    if (data.contradictions) f2.aiContradictions = JSON.stringify(data.contradictions);
                }
                if (data.regenerated) this.renderSectionReadonly(this.currentSectionFields);
            }
        });

        es.addEventListener('FieldProcessingFailed', (e) => {
            const data = JSON.parse(e.data);
            console.warn('[SSE] AI processing failed for field', data.fieldId, data.errorMessage);
            const placeholder = $(`#previewDocumentContent .preview-processing-placeholder[data-field-id="${data.fieldId}"]`);
            if (placeholder.length) {
                placeholder.replaceWith('<span class="preview-failed-placeholder" title="فشل تحسين الذكاء الاصطناعي — سيُستخدم الإدخال الأصلي">⚠️</span>');
            }
            if (this.sectionFieldsCache[data.sectionId]) this.refreshSectionSummaryCard(data.sectionId);
        });

        es.addEventListener('SectionAiComplete', (e) => {
            const data = JSON.parse(e.data);
            if ($('#reviewScreen').is(':visible') && this.currentSessionId === data.sessionId) {
                this.api('GET', `/api/chat/document-sessions/${this.currentSessionId}/review-summary`)
                    .then(summary => { if (summary) this.renderReviewSummary(summary); })
                    .catch(console.error);
            }
        });

        es.addEventListener('ReviewStarted', (e) => {
            const data = JSON.parse(e.data);
            console.log('[SSE] Review started for', data.sessionId);
        });

        es.addEventListener('ReviewCompleted', (e) => {
            const data = JSON.parse(e.data);
            if (this.currentSessionId === data.sessionId) {
                this.api('GET', `/api/chat/document-sessions/${this.currentSessionId}/review-summary`)
                    .then(summary => { if (summary) this.renderReviewSummary(summary); })
                    .catch(console.error);
            }
        });

        // Smart-review progress — tracks UC progress + field progress separately so the user
        // sees a single combined progress bar that reaches 100% only when both finish.
        this._smartReview = { active: false, ucDone: 0, ucTotal: 0, fieldDone: 0, fieldTotal: 0 };

        const updateSmartReviewBar = () => {
            const s = this._smartReview;
            if (!s.active) return;
            const total = s.ucTotal + s.fieldTotal;
            const done = s.ucDone + s.fieldDone;
            const pct = total > 0 ? Math.round((done / total) * 100) : 0;
            $('#smartReviewBar').css('width', pct + '%').text(pct + '%');
        };

        es.addEventListener('reviewProgress', (e) => {
            const d = JSON.parse(e.data);
            if (d.sessionId !== this.currentSessionId) return;
            this._smartReview.ucDone = d.current;
            this._smartReview.ucTotal = d.total;
            updateSmartReviewBar();
            $('#smartReviewStatus').text(`حالات الاستخدام: ${d.current}/${d.total} — ${d.currentItem || ''}`);
        });

        es.addEventListener('reviewDone', (e) => {
            const d = JSON.parse(e.data);
            if (d.sessionId !== this.currentSessionId) return;
            this._smartReview.ucDone = d.processed;
            this._smartReview.ucTotal = d.total;
            updateSmartReviewBar();
            // Mark fully done only when fields are also complete
            if (this._smartReview.fieldDone >= this._smartReview.fieldTotal) {
                this._finishSmartReview();
            } else {
                $('#smartReviewStatus').text(`حالات الاستخدام مكتملة. جارٍ إكمال الحقول (${this._smartReview.fieldDone}/${this._smartReview.fieldTotal})...`);
            }
            this.api('GET', `/api/chat/document-sessions/${this.currentSessionId}/review-summary`)
                .then(summary => { if (summary) this.renderReviewSummary(summary); })
                .catch(console.error);
        });

        // While smart-review is active, count field-completion events as part of progress.
        const onFieldDoneForReview = () => {
            if (!this._smartReview.active) return;
            this._smartReview.fieldDone++;
            updateSmartReviewBar();
            if (this._smartReview.fieldDone >= this._smartReview.fieldTotal &&
                this._smartReview.ucDone >= this._smartReview.ucTotal) {
                this._finishSmartReview();
            }
        };
        es.addEventListener('FieldProcessingComplete', onFieldDoneForReview);
        es.addEventListener('FieldProcessingFailed', onFieldDoneForReview);

        this._updateSmartReviewBar = updateSmartReviewBar;

        es.onerror = () => {
            console.warn('[SSE] connection error — will auto-retry');
        };
    }

    async startSmartReview() {
        const $btn = $('#smartReviewBtn');
        $btn.prop('disabled', true).html('<i class="fas fa-spinner fa-spin me-1"></i>جارٍ التشغيل...');
        $('#smartReviewProgressWrap').removeClass('d-none');
        $('#smartReviewBar').removeClass('bg-success').addClass('progress-bar-animated progress-bar-striped')
            .css('width', '0%').text('0%');
        $('#smartReviewStatus').text('جارٍ بدء المراجعة...');
        try {
            const r = await this.api('POST', `/api/sessions/${this.currentSessionId}/finalize-review`);
            this._smartReview = {
                active: true,
                ucDone: 0,
                ucTotal: r?.ucCount || 0,
                fieldDone: 0,
                fieldTotal: r?.fieldCount || 0
            };
            if (!r || r.total === 0) {
                this._finishSmartReview('لا توجد عناصر بحاجة للمراجعة.');
            } else {
                $('#smartReviewStatus').text(
                    `سيتم معالجة ${r.ucCount} حالة استخدام و ${r.fieldCount} حقل...`);
            }
        } catch (err) {
            console.error('Smart review failed:', err);
            this._smartReview.active = false;
            $('#smartReviewStatus').html('<i class="fas fa-exclamation-triangle text-warning me-1"></i>تعذّر بدء المراجعة.');
            $btn.prop('disabled', false).html('<i class="fas fa-bolt me-1"></i>بدء المراجعة الذكية');
        }
    }

    _finishSmartReview(message) {
        this._smartReview.active = false;
        $('#smartReviewBar').css('width', '100%').text('100%')
            .removeClass('progress-bar-animated progress-bar-striped').addClass('bg-success');
        $('#smartReviewStatus').html(
            `<i class="fas fa-check-circle text-success me-1"></i>${message || 'اكتملت المراجعة الذكية. يمكنك الآن تنزيل الوثيقة.'}`);
        $('#smartReviewBtn').prop('disabled', false).html('<i class="fas fa-redo me-1"></i>إعادة التشغيل');
    }

    // ── REST helpers ─────────────────────────────────────────────────────────
    _csrfToken() {
        return document.querySelector('meta[name="RequestVerificationToken"]')?.getAttribute('content') ?? '';
    }

    async api(method, url, data) {
        const opts = {
            method,
            credentials: 'include',
            headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': this._csrfToken() }
        };
        if (data !== undefined) opts.body = JSON.stringify(data);
        const resp = await fetch(url, opts);
        if (resp.status === 401) { window.location.href = '/Auth/Login'; return null; }
        if (resp.status === 204) return null;
        const text = await resp.text();
        if (!text) return null;
        let json;
        try { json = JSON.parse(text); } catch { throw new Error(`HTTP ${resp.status}`); }
        if (!resp.ok) throw new Error(json?.error || `HTTP ${resp.status}`);
        return json;
    }

    // Stubs — SignalR removed, REST mode only
    async initSignalR() {}

    setupSignalREvents() {
        // Connection events
        this.connection.onreconnecting(() => {
            this.connectionState = 'Reconnecting';
            this.showConnectionStatus('إعادة الاتصال...', 'warning');
        });

        this.connection.onreconnected(() => {
            this.connectionState = 'Connected';
            this.showConnectionStatus('تم الاتصال', 'success');
            this.reconnectAttempts = 0;
            this.loadTemplates();
        });

        this.connection.onclose((error) => {
            this.connectionState = 'Disconnected';
            this.showConnectionStatus('انقطع الاتصال', 'error');

            if (error && error.message && error.message.includes('401')) {
                window.location.href = '/Auth/Login';
            }
        });

        // Document events
        this.connection.on('TemplatesReceived', (templates) => {
            this.templates = templates;
            this.renderTemplates();
        });

        this.connection.on('SectionsReceived', (data) => {
            this.sections = data.sections;
            this.renderSections();
        });

        this.connection.on('SessionsReceived', (sessions) => {
            this.sessions = sessions;
            this.renderSessions();
            this.renderWelcomeSessions();
        });

        this.connection.on('SessionStarted', (session) => {
            this.currentSessionId = session.sessionId;
            this.showWizardContainer();

            // Initialize Business Process Sub-Wizard (US3 - T023)
            if (typeof ProcessEditor !== 'undefined') {
                this.processEditor = new ProcessEditor(this);
                this.processEditor.initialize(this.currentSessionId);
            }
        });

        this.connection.on('SessionProgress', (progress) => {
            this.eventCount += 1;
            this.currentProgress = progress;
            this.updateProgress(progress);

            if (progress.status === 3) { // Completed
                this.showGenerateButton();
            }
        });

        // Dynamic fields events
        this.connection.on('DynamicFieldsProgress', (dynamicProgress) => {
            this.dynamicFieldsProgress = dynamicProgress;
            this.updateDynamicFieldsProgress(dynamicProgress);
        });

        this.connection.on('DynamicFieldsReceived', (data) => {
            this.currentDynamicFields = data.dynamicFields;
            this.renderDynamicFieldsList(data.parentFieldId);
        });

        this.connection.on('DynamicFieldsReordered', (data) => {
            this.handleDynamicFieldsReordered(data);
        });

        this.connection.on('SessionCompleted', (progress) => {
            this.currentProgress = progress;
            this.showGenerateButton();
        });

        this.connection.on('DocumentGenerated', (document) => {
            this.generatedDocument = document;
            this.showDocumentPreview(document);
        });

        this.connection.on('SessionContinued', (session) => {
            this.currentSessionId = session.sessionId;
            // T036/T040: reset caches; server sends WizardStateUpdated if this is a wizard session
            // For legacy sessions (no WizardState), WizardStateUpdated arrives with null → no-op
            this.sectionFieldValues = {};
            this.sectionFieldsCache = {};
            this.currentSectionFields = null;
            // Note: legacy sessions will receive SessionProgress → updateProgress() handles display
            // WizardStateUpdated (if sent by server) will call showWizardContainer() via renderWizard()
        });

        this.connection.on('SessionRenamed', (data) => {
            this.updateSessionTitle(data.sessionId, data.title);
        });

        this.connection.on('SessionDeleted', (sessionId) => {
            this.removeSessionFromUI(sessionId);
            if (this.currentSessionId === sessionId) {
                this.resetToWelcome();
            }
        });

        this.connection.on('BookmarksReceived', (bookmarks) => {
            this.bookmarks = bookmarks;
            this.renderBookmarks();
        });

        this.connection.on('BookmarkCreated', (bookmark) => {
            this.bookmarks.push(bookmark);
            this.renderBookmarks();
        });

        this.connection.on('BookmarkDeleted', (bookmarkId) => {
            this.bookmarks = this.bookmarks.filter(b => b.id !== bookmarkId);
            this.renderBookmarks();
        });

        this.connection.on('DocumentFieldValidationError', (errorMessage) => {
            this.showFieldError(errorMessage);
        });

        this.connection.on('Error', (errorMessage) => {
            this.showError(errorMessage);
        });

        // US1: Context-aware AI — contradiction warnings and suggestion chips
        this.connection.on('SuggestionsReady', (data) => {
            this.showAiSuggestions(data);
        });

        // ── Wizard Document Builder events (002) ────────────────────────────
        this.connection.on('WizardStateUpdated', (state) => {
            if (!state) return;
            // T040: show wizard container on resume if not already visible
            if (!$('#wizardContainer').is(':visible')) {
                this.showWizardContainer();
            }
            this.wizardState = state;
            this.renderWizard(state);

            // T035/T036: fetch field data for completed sections that aren't cached yet
            // (needed on session resume and after new sections complete)
            this.repopulateCompletedSectionsCache();

            // Auto-trigger Review screen when all sections are complete
            const allComplete = state.sections && state.sections.length > 0
                && state.sections.every(s => s.status === 'complete');
            const pastLastSection = state.currentSectionIndex >= state.sections.length;
            if (allComplete && pastLastSection && !$('#reviewScreen').is(':visible')) {
                this.renderReviewScreen();
            }
        });

        this.connection.on('SectionFieldsReceived', (sectionFields) => {
            this.currentSectionFields = sectionFields;
            // T035: cache field metadata for summary card rendering
            this.sectionFieldsCache[sectionFields.sectionId] = sectionFields.fields;
            if (sectionFields.status === 'complete') {
                this.renderSectionReadonly(sectionFields);
            } else {
                this.renderSectionForm(sectionFields);
            }
            // T035: refresh this section's summary card in the rail
            this.refreshSectionSummaryCard(sectionFields.sectionId);
        });

        this.connection.on('FieldProcessingComplete', (data) => {
            // If on input tab, show badge; update preview if on preview tab
            if (this.activeTab === 'input') {
                this.previewNewCount++;
                this.updatePreviewBadge();
            } else {
                // Refresh preview content
                this.renderPreviewTab();
            }
            // Update AI status indicator in read-only view if showing that section
            if (this.currentSectionFields && this.currentSectionFields.sectionId === data.sectionId) {
                const badge = $(`.field-summary-card[data-field-id="${data.fieldId}"] .field-summary-ai-badge`);
                if (!badge.length) {
                    $(`.field-summary-card[data-field-id="${data.fieldId}"] .field-summary-value`)
                        .append('<span class="field-summary-ai-badge">AI ✓</span>');
                }
            }
            // T035: update cached field's AI-enhanced value and refresh rail summary card
            const cachedFields = this.sectionFieldsCache[data.sectionId];
            if (cachedFields && data.enhancedValue) {
                const field = cachedFields.find(f => f.fieldId === data.fieldId);
                if (field) {
                    field.aiEnhancedValue = data.enhancedValue;
                    field.aiProcessingStatus = 2;
                    if (data.contradictions)
                        field.aiContradictions = JSON.stringify(data.contradictions);
                    if (data.suggestions)
                        field.aiSuggestions = JSON.stringify(data.suggestions);
                }
                this.refreshSectionSummaryCard(data.sectionId);
            }
            // Also update currentSectionFields so the panel re-renders correctly
            if (this.currentSectionFields && this.currentSectionFields.sectionId === data.sectionId) {
                const f2 = this.currentSectionFields.fields.find(f => f.fieldId === data.fieldId);
                if (f2) {
                    f2.aiEnhancedValue = data.enhancedValue;
                    f2.aiProcessingStatus = 2;
                    if (data.contradictions) f2.aiContradictions = JSON.stringify(data.contradictions);
                }
                if (data.regenerated) this.renderSectionReadonly(this.currentSectionFields);
            }
        });

        this.connection.on('FieldRegenerationStarted', (data) => {
            const btn = $(`.field-summary-card [data-regen-id="${data.generatedFieldId}"]`);
            btn.prop('disabled', true).html('<i class="fas fa-spinner fa-spin"></i>');
        });

        this.connection.on('FieldRegenerationFailed', (data) => {
            const btn = $(`.field-summary-card [data-regen-id="${data.generatedFieldId}"]`);
            btn.prop('disabled', false).html('<i class="fas fa-redo"></i>');
            this.showToast('فشل إعادة التوليد: ' + (data.error || ''), 'danger');
        });

        this.connection.on('FieldProcessingFailed', (data) => {
            console.warn('AI processing failed for field', data.fieldId, data.errorMessage);
            // T037: show a subtle warning indicator on the preview content placeholder
            const placeholder = $(`#previewDocumentContent .preview-processing-placeholder[data-field-id="${data.fieldId}"]`);
            if (placeholder.length) {
                placeholder.replaceWith(`<span class="preview-failed-placeholder" title="فشل تحسين الذكاء الاصطناعي — سيُستخدم الإدخال الأصلي">⚠️</span>`);
            }
            // T037: update summary card if section has failed field
            if (this.sectionFieldsCache[data.sectionId]) {
                this.refreshSectionSummaryCard(data.sectionId);
            }
        });

        this.connection?.on?.('SectionAiComplete', (data) => {
            // Legacy stub — handled by SSE initSse()
        });

        this.connection.on('PreviewDocumentReady', (previewDto) => {
            this.renderPreviewContent(previewDto.content);
            // Also update review screen content if visible
            if ($('#reviewScreen').is(':visible')) {
                $('#reviewDocumentContent').html(this.markdownToHtml(previewDto.content));
            }
        });

        this.connection.on('ReviewSummaryReady', (summary) => {
            this.renderReviewSummary(summary);
        });
    }

    showAiSuggestions(data) {
        // Remove any previous AI suggestions panel
        $('#aiSuggestionsPanel').remove();

        if ((!data.contradictions || data.contradictions.length === 0) &&
            (!data.suggestions || data.suggestions.length === 0)) {
            return;
        }

        let html = '<div id="aiSuggestionsPanel" class="ai-suggestions-panel mt-2">';

        if (data.contradictions && data.contradictions.length > 0) {
            html += '<div class="contradiction-alerts">';
            data.contradictions.forEach(c => {
                const severityClass = c.severity === 'high' ? 'danger' : c.severity === 'medium' ? 'warning' : 'info';
                html += `<div class="alert alert-${severityClass} d-flex align-items-start py-2 mb-1">
                    <i class="fas fa-exclamation-triangle me-2 mt-1"></i>
                    <div><strong>تعارض:</strong> ${c.description}<br>
                    <small class="text-muted">الحقل المتعارض: ${c.conflictingField}</small></div>
                </div>`;
            });
            html += '</div>';
        }

        if (data.suggestions && data.suggestions.length > 0) {
            html += '<div class="suggestion-chips d-flex flex-wrap gap-1 mt-1">';
            data.suggestions.forEach((s, i) => {
                html += `<button type="button" class="btn btn-outline-secondary btn-sm suggestion-chip"
                    data-suggestion="${s.replace(/"/g, '&quot;')}"
                    onclick="documentApp.applySuggestion(this)">
                    <i class="fas fa-lightbulb me-1"></i>${s}
                </button>`;
            });
            html += '</div>';
        }

        html += '</div>';

        // Insert after the current field input
        const fieldInput = $('#fieldInput, .field-input, textarea[name="fieldValue"]').last();
        if (fieldInput.length) {
            fieldInput.after(html);
        } else {
            $('#chatContent, .chat-content').append(html);
        }
    }

    applySuggestion(btn) {
        const suggestion = $(btn).data('suggestion');
        const fieldInput = $('#fieldInput, .field-input, textarea[name="fieldValue"]').last();
        if (fieldInput.length) {
            fieldInput.val(suggestion);
        }
        $(btn).addClass('btn-secondary').removeClass('btn-outline-secondary');
    }

    async startConnection() { /* no-op: REST mode */ }

    bindEvents() {
        // New document button
        $('#newDocumentBtn').on('click', () => this.showNewDocumentScreen());

        // Section selection
        $(document).on('click', '.template-item', (e) => {
            const typeId = parseInt($(e.currentTarget).data('type-id'));
            this.selectTemplate(typeId);
        });

        // New Document Screen buttons
        $('#ndStartBtn').on('click', () => this.startDocumentCreation());
        $('#ndBackBtn, #ndCancelBtn').on('click', () => this.hideNewDocumentScreen());
        $('#ndTemplateSelect').on('change', (e) => {
            const id = parseInt($(e.target).val());
            if (id) this.selectTemplate(id);
        });

        // Modal events (kept as fallback)
        $('#startDocumentCreation').on('click', () => this.startDocumentCreation());
        $('#confirmRename').on('click', () => this.renameSession());
        $('#confirmDelete').on('click', () => this.deleteSession());
        $('#confirmBookmark').on('click', () => this.createBookmark());

        // Dynamic fields events
        $(document).on('click', '.skip-dynamic-field-btn', () => this.skipCurrentDynamicField());
        $(document).on('click', '.reorder-dynamic-fields-btn', () => this.showDynamicFieldsReorderModal());

        // Context menu
        $(document).on('contextmenu', '.session-item', (e) => {
            e.preventDefault();
            this.showContextMenu(e);
        });

        $(document).on('click', () => this.hideContextMenu());

        $('#continueSession').on('click', () => this.continueSession());
        $('#renameSession').on('click', () => this.showRenameModal());
        $('#deleteSession').on('click', () => this.showDeleteModal());

        // Bookmark events
        $('#addBookmark').on('click', () => this.showBookmarkModal());
        $(document).on('click', '.bookmark-item', (e) => {
            if (!$(e.target).closest('.bookmark-delete').length) {
                const sessionId = $(e.currentTarget).data('session-id');
                this.continueSessionById(sessionId);
            }
        });

        $(document).on('click', '.bookmark-delete', (e) => {
            e.stopPropagation();
            const bookmarkId = parseInt($(e.currentTarget).data('bookmark-id'));
            this.deleteBookmark(bookmarkId);
        });

        // Search
        $('#searchInput').on('input', (e) => this.searchSessions(e.target.value));

        // Modal close events
        $('.modal').on('click', (e) => {
            if (e.target === e.currentTarget) {
                this.closeModal($(e.currentTarget).attr('id'));
            }
        });

        // Enter key for field submission
        $(document).on('keydown', '#currentFieldInput', (e) => {
            if (e.key === 'Enter' && !e.shiftKey && !$(e.target).is('textarea')) {
                e.preventDefault();
                this.submitCurrentField();
            }
        });
    }

    // ── Data loading ─────────────────────────────────────────────────────────
    async loadTemplates() {
        try {
            const templates = await this.api('GET', '/api/chat/document-types');
            if (!templates) return;
            this.templates = Array.isArray(templates) ? templates : (templates.$values || []);
            this.renderTemplates();
        } catch (err) { console.error('loadTemplates:', err); }
    }

    async loadSessions() {
        try {
            const data = await this.api('GET', '/api/chat/document-sessions');
            if (!data) return;
            // Server returns { today:[], previous7Days:[], withinAYear:[] }
            const all = [...(data.today || []), ...(data.previous7Days || []), ...(data.withinAYear || [])];
            this.sessions = data;
            this._allSessions = all;
            this.renderSessions();
            this.renderWelcomeSessions();
        } catch (err) { console.error('loadSessions:', err); }
    }

    async loadBookmarks() {
        try {
            const bookmarks = await this.api('GET', '/api/chat/bookmarks');
            if (!bookmarks) return;
            this.bookmarks = Array.isArray(bookmarks) ? bookmarks : (bookmarks.$values || []);
            this.renderBookmarks();
        } catch (err) { console.error('loadBookmarks:', err); }
    }

    renderTemplates() {
        const container = $('#sectionsList');
        container.empty();

        this.templates.forEach(type => {
            const item = $(`
                <div class="template-item" data-type-id="${type.id}">
                    <div class="template-name">${type.displayName}</div>
                    <div class="template-description">${type.description}</div>
                    <div class="template-meta">${type.sectionsCount || 0} قوالب متاحة</div>
                </div>
            `);

            container.append(item);
        });
    }

    async selectTemplate(typeId) {
        this.selectedTemplate = this.templates.find(t => t.id === typeId);

        // Update UI
        $('.template-item').removeClass('active');
        $(`.template-item[data-type-id="${typeId}"]`).addClass('active');

        // Load sections for this type
        try {
            const data = await this.api('GET', `/api/chat/document-types/${typeId}/sections`);
            if (data) {
                this.sections = Array.isArray(data) ? data : (data.$values || data.sections || []);
                this.renderSections();
            }
        } catch (err) { console.error('loadSections:', err); }
    }

    renderSections() {
        // This will be shown in the modal
        const container = $('#selectedSectionsDisplay');
        container.empty();

        // Reset selected sections and auto-select required ones
        this.selectedSections = [];

        this.sections.forEach(section => {
            if (section.isRequired) {
                this.selectedSections.push(section.id);
            }

            const sectionEl = $(`
                <div class="section-tag ${section.isRequired ? 'required' : ''}">
                    <span>${section.displayName}</span>
                    ${section.isRequired ? '<i class="fas fa-star"></i>' : ''}
                </div>
            `);

            container.append(sectionEl);
        });
    }

    // Document Sessions
    renderSessions() {
        const container = $('#sessionHistory');
        container.empty();

        const sections = [
            { key: 'today', title: 'اليوم', data: this.sessions.today || [] },
            { key: 'previous7Days', title: 'الأسبوع الماضي', data: this.sessions.previous7Days || [] },
            { key: 'withinAYear', title: 'السنة الماضية', data: this.sessions.withinAYear || [] }
        ];

        sections.forEach(section => {
            if (section.data.length > 0) {
                const sectionEl = $(`
                    <div class="history-section">
                        <h3>${section.title}</h3>
                        <div class="section-items"></div>
                    </div>
                `);

                section.data.forEach(session => {
                    const sessionItem = $(`
                        <div class="session-item" data-session-id="${session.sessionId}">
                            <div class="session-content">
                                <div class="session-title">${session.projectName}</div>
                                <div class="session-preview">الحالة: ${this.getStatusText(session.status)}</div>
                                <div class="session-date">${this.formatDate(session.lastUpdated)}</div>
                            </div>
                            <div class="session-menu">
                                <i class="fas fa-ellipsis-h"></i>
                            </div>
                        </div>
                    `);

                    sessionItem.on('click', () => this.continueSessionById(session.sessionId));
                    sectionEl.find('.section-items').append(sessionItem);
                });

                container.append(sectionEl);
            }
        });
    }

    renderWelcomeSessions() {
        const grid = $('#welcomeSessionsGrid');
        const empty = $('#welcomeEmptyState');
        const label = $('#wcSectionLabel');
        const pager = $('#welcomePager');

        // New-doc CTA in welcome header — wire once
        const $newBtn = $('#wcNewDocumentBtn');
        if ($newBtn.length && !$newBtn.data('wired')) {
            $newBtn.on('click', () => this.showNewDocumentScreen()).data('wired', true);
        }

        const allSessions = [
            ...(this.sessions.today || []),
            ...(this.sessions.previous7Days || []),
            ...(this.sessions.withinAYear || [])
        ];

        if (allSessions.length === 0) {
            grid.hide().empty();
            label.hide();
            pager.removeClass('active').empty();
            empty.show();
            return;
        }

        empty.hide();
        label.show();

        const pageSize = 20;
        const state = { filter: '', page: 1 };

        const searchId = 'wc-search-input';
        label.html(`
            <div class="d-flex align-items-center justify-content-between gap-2 mb-2">
                <span>الوثائق الأخيرة</span>
                <div class="input-group input-group-sm" style="max-width:260px;">
                    <span class="input-group-text"><i class="fas fa-search"></i></span>
                    <input type="search" id="${searchId}" class="form-control" placeholder="بحث بالاسم..." autocomplete="off">
                </div>
            </div>
        `);

        const esc = (v) => this.escapeHtml(String(v || ''));

        const renderCards = (items) => {
            grid.empty().show();
            if (!items.length) {
                grid.html('<p class="text-muted small p-2">لا توجد نتائج</p>');
                return;
            }
            items.forEach((session, i) => {
                const statusClass = `wc-status-${session.status ?? 0}`;
                const card = $(`
                    <div class="wc-session-card" data-session-id="${esc(session.sessionId)}" style="animation-delay:${i * 25}ms">
                        <div class="wc-card-top">
                            <div class="wc-card-icon"><i class="fas fa-file-alt"></i></div>
                            <span class="wc-card-badge ${statusClass}">${this.getStatusText(session.status)}</span>
                        </div>
                        <div class="wc-card-title">${esc(session.projectName || 'وثيقة بدون عنوان')}</div>
                        <div class="wc-card-date">${this.formatDate(session.lastUpdated)}</div>
                        <div class="wc-card-actions mt-auto pt-1 d-flex gap-1">
                            <button class="btn btn-xs btn-outline-primary wc-open-btn flex-grow-1" title="فتح">
                                <i class="fas fa-edit me-1"></i>فتح
                            </button>
                            <button class="btn btn-xs btn-outline-success wc-dl-btn" title="تنزيل Word">
                                <i class="fas fa-file-word"></i>
                            </button>
                        </div>
                    </div>
                `);
                card.find('.wc-open-btn').on('click', (e) => { e.stopPropagation(); this.continueSessionById(session.sessionId); });
                card.find('.wc-dl-btn').on('click', (e) => { e.stopPropagation(); this.downloadSessionDoc(session.sessionId, session.projectName); });
                card.on('click', () => this.continueSessionById(session.sessionId));
                grid.append(card);
            });
        };

        const renderPager = (totalPages, current) => {
            if (totalPages <= 1) { pager.removeClass('active').empty(); return; }
            pager.addClass('active').empty();
            const btn = (label, page, opts = {}) => {
                const b = $(`<button type="button">${label}</button>`);
                if (opts.active) b.addClass('active');
                if (opts.disabled) b.prop('disabled', true);
                if (opts.aria) b.attr('aria-label', opts.aria);
                if (!opts.disabled && !opts.active) {
                    b.on('click', () => { state.page = page; update(); });
                }
                return b;
            };
            const ell = () => $('<span class="wc-pager-ellipsis">…</span>');

            pager.append(btn('«', 1, { disabled: current === 1, aria: 'الأولى' }));
            pager.append(btn('‹', current - 1, { disabled: current === 1, aria: 'السابق' }));

            // First 3, ..., last 3 pattern
            const shown = new Set();
            const addPage = (p) => {
                if (p < 1 || p > totalPages || shown.has(p)) return;
                shown.add(p);
                pager.append(btn(String(p), p, { active: p === current }));
            };
            const head = [1, 2, 3].filter(p => p <= totalPages);
            const tail = [totalPages - 2, totalPages - 1, totalPages].filter(p => p >= 1);
            const mid = [current - 1, current, current + 1].filter(p => p >= 1 && p <= totalPages);

            const all = Array.from(new Set([...head, ...mid, ...tail])).sort((a, b) => a - b);
            let prev = 0;
            all.forEach(p => {
                if (prev && p - prev > 1) pager.append(ell());
                addPage(p);
                prev = p;
            });

            pager.append(btn('›', current + 1, { disabled: current === totalPages, aria: 'التالي' }));
            pager.append(btn('»', totalPages, { disabled: current === totalPages, aria: 'الأخيرة' }));
        };

        const update = () => {
            const q = state.filter.trim().toLowerCase();
            const matched = q
                ? allSessions.filter(s => (s.projectName || '').toLowerCase().includes(q))
                : allSessions;
            const totalPages = Math.max(1, Math.ceil(matched.length / pageSize));
            if (state.page > totalPages) state.page = totalPages;
            const start = (state.page - 1) * pageSize;
            renderCards(matched.slice(start, start + pageSize));
            renderPager(totalPages, state.page);
        };

        update();

        // Debounced search
        let sTimer;
        $(`#${searchId}`).off('input').on('input', function() {
            const v = $(this).val();
            clearTimeout(sTimer);
            sTimer = setTimeout(() => {
                state.filter = v || '';
                state.page = 1;
                update();
            }, 200);
        });
    }

    async downloadSessionDoc(sessionId, projectName) {
        try {
            this.showToast('جاري إعداد الوثيقة...', 'info');
            const url = `/api/chat/document-sessions/${sessionId}/download-docx`;
            const resp = await fetch(url, { credentials: 'include',
                headers: { 'RequestVerificationToken': this._csrfToken() } });
            if (resp.status === 401) { window.location.href = '/Auth/Login'; return; }
            if (!resp.ok) throw new Error(`HTTP ${resp.status}`);
            const blob = await resp.blob();
            const a = document.createElement('a');
            a.href = URL.createObjectURL(blob);
            a.download = `BRD_${projectName || sessionId}.docx`;
            document.body.appendChild(a);
            a.click();
            URL.revokeObjectURL(a.href);
            a.remove();
            this.showToast('تم تنزيل الوثيقة بنجاح', 'success');
        } catch (err) {
            console.error('Error downloading document:', err);
            this.showError('حدث خطأ في تنزيل الوثيقة');
        }
    }

    getStatusText(status) {
        switch (status) {
            case 0: return 'بدأت';
            case 1: return 'قيد التقدم';
            case 2: return 'مكتملة';
            case 3: return 'جاهزة للتوليد';
            default: return 'غير معروف';
        }
    }

    formatDate(dateString) {
        const date = new Date(dateString);
        return date.toLocaleDateString('ar-SA', {
            month: 'short',
            day: 'numeric',
            hour: '2-digit',
            minute: '2-digit'
        });
    }

    // Document Creation Flow
    showProjectNameModal() {
        // Kept for backward compat — delegates to new screen
        this.showNewDocumentScreen();
    }

    showNewDocumentScreen() {
        // Populate template dropdown with available templates
        const sel = $('#ndTemplateSelect');
        sel.empty().append('<option value="">— اختر نوع الوثيقة —</option>');
        this.templates.forEach(t => {
            const opt = $('<option>').val(t.id).text(t.displayName || t.name);
            if (this.selectedTemplate && this.selectedTemplate.id === t.id) {
                opt.prop('selected', true);
            }
            sel.append(opt);
        });

        // Clear previous values
        $('#ndProjectNameInput').val('');

        // Show the screen, hide others
        $('body').removeClass('wizard-mode');
        $('#welcomeContent').hide();
        $('#wizardContainer').hide();
        $('#documentPreview').hide();
        $('#qualityDashboard').hide();
        $('#newDocumentScreen').show();
        $('#newDocumentBtn').hide();

        // Focus first empty field
        setTimeout(() => {
            if (!this.selectedTemplate) {
                $('#ndTemplateSelect').focus();
            } else {
                $('#ndProjectNameInput').focus();
            }
        }, 50);
    }

    hideNewDocumentScreen() {
        $('#newDocumentScreen').hide();
        // Only return to welcome screen if no session is currently open
        if (!this.currentSessionId) {
            $('#welcomeContent').show();
            $('#newDocumentBtn').show();
        }
    }

    async startDocumentCreation() {
        const btn = $('#ndStartBtn');
        const originalBtnHtml = btn.html();
        btn.prop('disabled', true).html('<i class="fas fa-spinner fa-spin me-2"></i>جارٍ البدء...');

        try {
            // If user selected a template from the dropdown on the screen, apply it first
            const ndTemplateId = parseInt($('#ndTemplateSelect').val());
            if (ndTemplateId && (!this.selectedTemplate || this.selectedTemplate.id !== ndTemplateId)) {
                await this.selectTemplate(ndTemplateId);
            }

            // Read from new document screen inputs
            const projectName = ($('#ndProjectNameInput').val() || $('#projectNameInput').val() || '').trim();

            if (!this.selectedTemplate) {
                this.showError('يرجى اختيار نوع الوثيقة');
                $('#ndTemplateSelect').focus();
                btn.prop('disabled', false).html(originalBtnHtml);
                return;
            }

            if (!projectName) {
                this.showError('يرجى إدخال اسم المشروع');
                $('#ndProjectNameInput').focus();
                btn.prop('disabled', false).html(originalBtnHtml);
                return;
            }

            // Ensure sections are loaded (REST fetch if missing)
            if (this.sections.length === 0 && this.selectedTemplate) {
                await this.selectTemplate(this.selectedTemplate.id);
            }

            // Always include all available sections — user can't deselect sections in the current UI
            if (this.sections.length > 0) {
                this.selectedSections = this.sections.map(s => s.id);
            }

            // Hide new document screen and any modals
            $('#newDocumentScreen').hide();
            this.closeModal('projectNameModal');

            // Create session via REST
            const session = await this.api('POST', '/api/chat/document-sessions', {
                templateId: this.selectedTemplate.id,
                selectedSectionIds: this.selectedSections,
                projectName
            });
            if (!session) throw new Error('Session creation failed');

            this.currentSessionId = session.sessionId;
            this.showWizardContainer();

            // Load wizard state and first section
            const state = await this.api('GET', `/api/chat/document-sessions/${session.sessionId}/wizard-state`);
            if (state) {
                this.wizardState = state;
                this.renderWizard(state);
                await this.loadCurrentSectionFields(state);
            }

            // Reload sessions sidebar
            this.loadSessions();
        } catch (error) {
            console.error('Error starting document session:', error);
            this.showError('حدث خطأ في بدء إنشاء الوثيقة');
            btn.prop('disabled', false).html(originalBtnHtml);
            this.showNewDocumentScreen();
        }
    }

    showDocumentCreation() {
        // Legacy single-field flow — kept for backward compat
        $('#welcomeContent').hide();
        $('#documentPreview').hide();
        $('#wizardContainer').hide();

        $('#documentTitle').text('إنشاء وثيقة جديدة');
        $('#documentSubtitle').text('اتبع الخطوات لإكمال إنشاء وثيقتك');
    }

    showWizardContainer() {
        $('body').addClass('wizard-mode');
        $('#documentPreview').hide();
        $('#qualityDashboard').hide();

        $('#wizardContainer').show();
        $('#documentTitle').text('بناء الوثيقة (v2)');
        $('#documentSubtitle').text('أكمل كل قسم بالترتيب');

        // Reset preview badge
        this.previewNewCount = 0;
        this.updatePreviewBadge();

        this.switchTab('input');
    }

    isSessionEmpty() {
        // Check if any section has field values cached
        return Object.keys(this.sectionFieldValues).length === 0;
    }

    // ── Thinking Overlay — smooth AI generation animation ────────────────

    showThinkingOverlay() {
        this._thinkingStepIndex = 0;
        const steps = ['analyze', 'structure', 'generate', 'review'];
        const messages = [
            'جارٍ تحليل متطلبات المشروع...',
            'جارٍ بناء هيكل الوثيقة...',
            'جارٍ إنشاء المحتوى المقترح لكل قسم...',
            'جارٍ مراجعة جودة المحتوى...'
        ];

        // Reset all steps
        $('#thinkingSteps .thinking-step').removeClass('active done');
        $('#thinkingSteps .thinking-step[data-step="analyze"]').addClass('active');
        $('#thinkingStatusText').text(messages[0]);

        // Show overlay
        $('#thinkingOverlay').addClass('active');

        // Hide wizard rail and content behind overlay
        $('#wizardRail').css('visibility', 'hidden');
        $('#wizardContent .wizard-tab-bar').css('visibility', 'hidden');

        // Rotate through steps every 12 seconds (AI generation typically takes 30-90s)
        this._thinkingInterval = setInterval(() => {
            this._thinkingStepIndex++;
            if (this._thinkingStepIndex >= steps.length) {
                this._thinkingStepIndex = steps.length - 1;
                return;
            }

            // Mark previous steps as done
            for (let i = 0; i < this._thinkingStepIndex; i++) {
                const stepEl = $(`#thinkingSteps .thinking-step[data-step="${steps[i]}"]`);
                stepEl.removeClass('active').addClass('done');
                stepEl.find('.thinking-step-icon i').attr('class', 'fas fa-check');
            }

            // Mark current step as active
            $(`#thinkingSteps .thinking-step[data-step="${steps[this._thinkingStepIndex]}"]`).addClass('active');
            $('#thinkingStatusText').text(messages[this._thinkingStepIndex]);
        }, 4000);
    }

    advanceThinkingStep(targetStep) {
        const steps = ['analyze', 'structure', 'generate', 'review'];
        const targetIdx = steps.indexOf(targetStep);
        if (targetIdx < 0) return;

        // Mark all steps before target as done
        for (let i = 0; i < targetIdx; i++) {
            const stepEl = $(`#thinkingSteps .thinking-step[data-step="${steps[i]}"]`);
            if (!stepEl.hasClass('done')) {
                stepEl.removeClass('active').addClass('done');
                stepEl.find('.thinking-step-icon i').attr('class', 'fas fa-check');
            }
        }

        // Mark target as active
        const targetEl = $(`#thinkingSteps .thinking-step[data-step="${targetStep}"]`);
        if (!targetEl.hasClass('done')) {
            targetEl.addClass('active');
        }
    }

    hideThinkingOverlay(callback) {
        if (this._thinkingInterval) {
            clearInterval(this._thinkingInterval);
            this._thinkingInterval = null;
        }

        // Mark all steps as done
        $('#thinkingSteps .thinking-step').removeClass('active').addClass('done');
        $('#thinkingSteps .thinking-step .thinking-step-icon i').attr('class', 'fas fa-check');
        $('#thinkingStatusText').text('تم إعداد الوثيقة بنجاح!');

        // Brief pause to show completion, then fade out
        setTimeout(() => {
            $('#thinkingOverlay').removeClass('active');
            $('#wizardRail').css('visibility', '');
            $('#wizardContent .wizard-tab-bar').css('visibility', '');

            // Reset step icons for next use
            const icons = ['fa-search', 'fa-sitemap', 'fa-pen-fancy', 'fa-check-double'];
            ['analyze', 'structure', 'generate', 'review'].forEach((step, i) => {
                $(`#thinkingSteps .thinking-step[data-step="${step}"]`)
                    .removeClass('active done')
                    .find('.thinking-step-icon i').attr('class', `fas ${icons[i]}`);
            });

            if (callback) callback();
        }, 800);
    }

    // Brief generation methods removed in 005-simplify-brs-builder

    updateProgress(progress) {
        $('#currentProjectName').text(progress.projectName);
        $('#progressText').text(`${progress.completedSteps} من ${progress.totalSteps}`);
        $('#progressPercentage').text(`${Math.round(progress.progressPercentage)}%`);
        $('#progressFill').css('width', `${progress.progressPercentage}%`);

        if (progress.currentField) {
            this.updateCurrentField(progress.currentField);
            $('#generateBtn').hide();
            $('#submitFieldBtn').show();

            // Check if this is a dynamic field
            if (progress.currentField.isDynamic) {
                this.isInDynamicFieldsMode = true;
                this.showDynamicFieldIndicator(progress.currentField);
            } else {
                this.isInDynamicFieldsMode = false;
                this.hideDynamicFieldIndicator();
            }
        }
    }

    updateCurrentField(field) {
        const section = $('#currentFieldSection');

        let inputHtml = '';

        switch (field.fieldType) {
            case 2: // Textarea
                inputHtml = `<textarea id="currentFieldInput" class="form-input" 
                        placeholder="${field.placeholderText || ''}" rows="5">${field.defaultValue || ''}</textarea>`;
                break;
            case 7: // List
                inputHtml = `<textarea id="currentFieldInput" class="form-input" 
                        placeholder="${field.placeholderText || 'أدخل كل عنصر في سطر منفصل...'}" rows="6">${field.defaultValue || ''}</textarea>`;
                break;
            case 3: // Number
                inputHtml = `<input type="number" id="currentFieldInput" class="form-input" 
                        placeholder="${field.placeholderText || ''}" value="${field.defaultValue || ''}">`;
                break;
            default:
                inputHtml = `<input type="text" id="currentFieldInput" class="form-input" 
                        placeholder="${field.placeholderText || ''}" value="${field.defaultValue || ''}">`;
        }

        // Add dynamic field indicator if this is a dynamic field
        const dynamicIndicator = field.isDynamic ?
            `<div class="dynamic-field-indicator">
                <i class="fas fa-layer-group"></i>
                <span>حقل ديناميكي</span>
            </div>` : '';

        section.html(`
            <div class="field-header">
                <h4 class="field-title">${field.displayName} ${field.isRequired ? '*' : ''}</h4>
                ${dynamicIndicator}
                <p class="field-prompt">${field.prompt}</p>
                ${field.helpText ? `<p class="field-help"><i class="fas fa-info-circle"></i> ${field.helpText}</p>` : ''}
            </div>
            <div class="field-input-container">
                ${inputHtml}
            </div>
        `);

        // Show/hide skip button
        const showSkip = !field.isRequired || (field.isDynamic && this.dynamicFieldsProgress);
        $('#skipBtn').toggle(showSkip);

        // Update skip button text for dynamic fields
        if (field.isDynamic && this.dynamicFieldsProgress) {
            $('#skipBtn').html('<i class="fas fa-forward"></i> تخطي هذا العنصر');
        } else {
            $('#skipBtn').html('<i class="fas fa-forward"></i> تخطي');
        }

        // Focus on input
        setTimeout(() => {
            $('#currentFieldInput').focus();
        }, 100);
    }

    // Dynamic Fields Methods
    showDynamicFieldIndicator(field) {
        if (this.dynamicFieldsProgress) {
            const indicator = $(`
                <div id="dynamicFieldsIndicator" class="dynamic-fields-indicator">
                    <div class="dynamic-fields-header">
                        <i class="fas fa-layer-group"></i>
                        <span>معالجة الحقول الديناميكية لـ: ${this.dynamicFieldsProgress.parentFieldName}</span>
                    </div>
                    <div class="dynamic-fields-progress">
                        <div class="progress-text">
                            ${this.dynamicFieldsProgress.completedDynamicFields} من ${this.dynamicFieldsProgress.totalDynamicFields}
                        </div>
                        <div class="progress-bar">
                            <div class="progress-fill" style="width: ${this.dynamicFieldsProgress.progressPercentage}%"></div>
                        </div>
                    </div>
                    <div class="dynamic-fields-current">
                        <span>العنصر الحالي: ${field.displayName}</span>
                    </div>
                </div>
            `);

            $('#currentFieldSection').prepend(indicator);
        }
    }

    hideDynamicFieldIndicator() {
        $('#dynamicFieldsIndicator').remove();
    }

    updateDynamicFieldsProgress(dynamicProgress) {
        this.dynamicFieldsProgress = dynamicProgress;

        // Update progress display if indicator is visible
        const indicator = $('#dynamicFieldsIndicator');
        if (indicator.length > 0) {
            indicator.find('.progress-text').text(
                `${dynamicProgress.completedDynamicFields} من ${dynamicProgress.totalDynamicFields}`
            );
            indicator.find('.progress-fill').css('width', `${dynamicProgress.progressPercentage}%`);
            indicator.find('.dynamic-fields-current span').text(
                `العنصر الحالي: ${dynamicProgress.currentDynamicFieldName}`
            );
        }
    }

    async loadDynamicFields(parentFieldId) {
        // Legacy method — no-op in REST mode
    }

    renderDynamicFieldsList(parentFieldId) {
        // This could be used for a management interface
        const container = $('#dynamicFieldsList');
        if (container.length === 0) return;

        container.empty();

        this.currentDynamicFields.forEach((field, index) => {
            const fieldItem = $(`
                <div class="dynamic-field-item" data-field-id="${field.id}">
                    <div class="field-order">${index + 1}</div>
                    <div class="field-content">
                        <div class="field-name">${field.displayName}</div>
                        <div class="field-code">${field.fieldCode}</div>
                    </div>
                    <div class="field-actions">
                        <button class="btn-icon delete-dynamic-field" data-field-id="${field.id}">
                            <i class="fas fa-trash"></i>
                        </button>
                    </div>
                </div>
            `);

            container.append(fieldItem);
        });
    }

    async submitCurrentField() {
        const fieldValue = $('#currentFieldInput').val().trim();

        // Validate required fields
        if (this.currentProgress && this.currentProgress.currentField &&
            this.currentProgress.currentField.isRequired && !fieldValue) {
            this.showFieldError('هذا الحقل مطلوب');
            return;
        }

        this.clearFieldError();

        try {
            this.invokCount += 1;
            const result = await this.api('POST',
                `/api/chat/document-sessions/${this.currentSessionId}/process-field`,
                { sessionId: this.currentSessionId,
                  fieldId: this.currentProgress.currentField.id,
                  fieldValue, isInDynamicFieldsMode: this.isInDynamicFieldsMode });
            if (result) { this.currentProgress = result; this.updateProgress(result); }
        } catch (error) {
            console.error('Error processing field:', error);
            this.showFieldError('حدث خطأ في معالجة البيانات');
        }
    }

    async skipCurrentField() {
        if (this.currentProgress?.currentField &&
            (!this.currentProgress.currentField.isRequired || this.isInDynamicFieldsMode)) {
            try {
                const result = await this.api('POST',
                    `/api/chat/document-sessions/${this.currentSessionId}/process-field`,
                    { sessionId: this.currentSessionId,
                      fieldId: this.currentProgress.currentField.id,
                      fieldValue: '', isInDynamicFieldsMode: this.isInDynamicFieldsMode });
                if (result) { this.currentProgress = result; this.updateProgress(result); }
            } catch (error) { console.error('Error skipping field:', error); }
        }
    }

    async skipCurrentDynamicField() {
        await this.skipCurrentField();
    }

    showGenerateButton() {
        $('#submitFieldBtn').hide();
        $('#skipBtn').hide();
        $('#generateBtn').show();

        this.hideDynamicFieldIndicator();

        $('#currentFieldSection').html(`
            <div class="completion-message">
                <div class="success-icon">
                    <i class="fas fa-check-circle"></i>
                </div>
                <h4>تم جمع جميع البيانات بنجاح!</h4>
                <p>يمكنك الآن توليد الوثيقة النهائية</p>
            </div>
        `);
    }

    async generateDocument() {
        if (!this.currentSessionId) { this.showError('لا توجد جلسة نشطة'); return; }
        try {
            $('#generateBtn, #finalizeBtn').prop('disabled', true)
                .html('<i class="fas fa-spinner fa-spin me-2"></i>جاري التوليد...');
            // Download DOCX directly
            const url = `/api/chat/document-sessions/${this.currentSessionId}/download-docx`;
            const resp = await fetch(url, { credentials: 'include',
                headers: { 'RequestVerificationToken': this._csrfToken() } });
            if (resp.status === 401) { window.location.href = '/Auth/Login'; return; }
            if (!resp.ok) throw new Error(`HTTP ${resp.status}`);
            const blob = await resp.blob();
            const a = document.createElement('a');
            a.href = URL.createObjectURL(blob);
            a.download = `BRD_${this.currentSessionId}.docx`;
            document.body.appendChild(a);
            a.click();
            URL.revokeObjectURL(a.href);
            a.remove();
            this.showToast('تم تنزيل الوثيقة بنجاح', 'success');
        } catch (err) {
            console.error('Error generating document:', err);
            this.showError('حدث خطأ في توليد الوثيقة');
        } finally {
            $('#generateBtn').prop('disabled', false).html('<i class="fas fa-file-word me-2"></i>تنزيل Word');
            $('#finalizeBtn').prop('disabled', false).html('<i class="fas fa-download me-2"></i>تنزيل الوثيقة');
        }
    }

    // Document Preview
    showDocumentPreview(document) {
        $('#documentCreation').hide();
        $('#welcomeContent').hide();
        $('#documentPreview').show();

        $('#documentTitle').text('معاينة الوثيقة');
        $('#documentSubtitle').text('تم إنشاء الوثيقة بنجاح');

        // Process and display content
        const processedContent = this.processMarkdownContent(document.content);
        $('#previewContent').html(processedContent);

        // Highlight code blocks
        $('#previewContent pre code').each(function () {
            if (typeof hljs !== 'undefined') {
                hljs.highlightElement(this);
            }
        });
    }

    processMarkdownContent(content) {
        if (typeof marked !== 'undefined') {
            return marked.parse(content);
        } else {
            return `<pre>${this.escapeHtml(content)}</pre>`;
        }
    }

    editDocument() {
        if (this.currentSessionId) {
            this.showDocumentCreation();
        }
    }

    downloadDocument() {
        if (this.generatedDocument && this.generatedDocument.downloadUrl) {
            window.open(this.generatedDocument.downloadUrl, '_blank');
        }
    }

    async saveToBookmarks() {
        if (!this.currentSessionId) {
            this.showError('لا توجد جلسة نشطة');
            return;
        }

        this.showBookmarkModal();
    }

    // Session Management
    async continueSessionById(sessionId) {
        try {
            this.currentSessionId = sessionId;
            this.sectionFieldValues = {};
            this.sectionFieldsCache = {};
            this.currentSectionFields = null;
            this.previewNewCount = 0;

            // Ensure the process editor is available for any session load
            if (!this.processEditor && typeof ProcessEditor !== 'undefined') {
                this.processEditor = new ProcessEditor(this);
                window.processEditorApp = this.processEditor;
            }

            let state;
            for (let attempt = 1; attempt <= 2; attempt++) {
                try {
                    state = await this.api('GET', `/api/chat/document-sessions/${sessionId}/wizard-state`);
                    if (state) break;
                } catch (fetchErr) {
                    console.error(`Wizard-state fetch attempt ${attempt} failed:`, fetchErr);
                    if (attempt === 2) throw fetchErr;
                }
            }
            if (!state) {
                this.showError('تعذّر تحميل حالة الجلسة — تحقق من الاتصال أو أنشئ جلسة جديدة');
                return;
            }

            if (!$('#wizardContainer').is(':visible')) this.showWizardContainer();
            // Always hide new-document button when entering a session
            $('#newDocumentBtn').hide();
            // Clear any stuck thinking overlay from a previous session
            $('#thinkingOverlay').removeClass('active');
            // Set sentinel so renderWizard's else-branch skips auto-navigation —
            // we call loadCurrentSectionFields explicitly below to avoid a race
            this.currentSectionFields = { _placeholder: true };
            this.renderWizard(state);
            this.currentSectionFields = null;
            this.repopulateCompletedSectionsCache();

            // Auto-show Review if all sections done
            const allComplete = state.sections?.length > 0 && state.sections.every(s => s.status === 'complete');
            const past = state.currentSectionIndex >= (state.sections?.length ?? 0);
            if (allComplete && past && !$('#reviewScreen').is(':visible')) {
                this.renderReviewScreen();
            } else {
                await this.loadCurrentSectionFields(state);
            }

            // Update URL to clean form
            if (history.replaceState) history.replaceState({}, '', `/Chat/${sessionId}`);
        } catch (err) {
            console.error('Error continuing session:', err);
            this.showError('حدث خطأ في متابعة الجلسة');
        }
    }

    async loadCurrentSectionFields(state) {
        if (!state?.sections?.length) return;
        const idx = Math.min(state.currentSectionIndex, state.sections.length - 1);
        const section = state.sections[idx];
        if (!section) return;
        try {
            const sectionFields = await this.api('GET',
                `/api/chat/document-sessions/${this.currentSessionId}/sections/${section.sectionId}/fields`);
            if (!sectionFields) return;
            this.currentSectionFields = sectionFields;
            this.sectionFieldsCache[sectionFields.sectionId] = sectionFields.fields;
            if (sectionFields.status === 'complete') {
                this.renderSectionReadonly(sectionFields);
            } else {
                this.renderSectionForm(sectionFields);
            }
            this.refreshSectionSummaryCard(sectionFields.sectionId);
        } catch (err) { console.error('loadCurrentSectionFields:', err); }
    }

    async renameSession() {
        const newTitle = $('#newSessionTitle').val().trim();
        if (!newTitle || !this.contextMenuTarget) return;
        try {
            await this.api('PUT', `/api/chat/document-sessions/${this.contextMenuTarget}`, { title: newTitle });
            this.updateSessionTitle(this.contextMenuTarget, newTitle);
            this.closeModal('renameModal');
        } catch (err) {
            console.error('Error renaming session:', err);
            this.showError('حدث خطأ في إعادة تسمية الجلسة');
        }
    }

    async deleteSession() {
        if (!this.contextMenuTarget) return;
        try {
            await this.api('DELETE', `/api/chat/document-sessions/${this.contextMenuTarget}`);
            this.removeSessionFromUI(this.contextMenuTarget);
            if (this.currentSessionId === this.contextMenuTarget) this.resetToWelcome();
            this.closeModal('deleteModal');
        } catch (err) {
            console.error('Error deleting session:', err);
            this.showError('حدث خطأ في حذف الجلسة');
        }
    }

    updateSessionTitle(sessionId, newTitle) {
        $(`.session-item[data-session-id="${sessionId}"] .session-title`).text(newTitle);
    }

    removeSessionFromUI(sessionId) {
        $(`.session-item[data-session-id="${sessionId}"]`).remove();
    }

    resetToWelcome() {
        this.currentSessionId = null;
        this.currentProgress = null;
        this.generatedDocument = null;
        this.isInDynamicFieldsMode = false;
        this.dynamicFieldsProgress = null;
        this.currentDynamicFields = [];
        // Wizard reset
        this.wizardState = null;
        this.sectionFieldValues = {};
        this.sectionFieldsCache = {};
        this.currentSectionFields = null;
        this.previewNewCount = 0;

        $('body').removeClass('wizard-mode');
        $('#wizardContainer').hide();
        $('#documentPreview').hide();
        $('#newDocumentScreen').hide();
        $('#newDocumentBtn').show();
        $('#welcomeContent').show();
        this.renderWelcomeSessions();
    }

    // Bookmarks
    renderBookmarks() {
        const container = $('#bookmarksList');
        container.empty();

        $('#clearBookmarks').text(`مسح الكل (${this.bookmarks.length})`);

        this.bookmarks.forEach(bookmark => {
            const bookmarkEl = $(`
                <div class="bookmark-item" data-session-id="${bookmark.sessionId}">
                    <div class="bookmark-title">${bookmark.title}</div>
                    <div class="bookmark-description">${bookmark.description || ''}</div>
                    <div class="bookmark-delete" data-bookmark-id="${bookmark.id}">
                        <i class="fas fa-times"></i>
                    </div>
                </div>
            `);

            container.append(bookmarkEl);
        });
    }

    async createBookmark() {
        const title = $('#bookmarkTitle').val().trim();
        const description = $('#bookmarkDescription').val().trim();
        if (!title || !this.currentSessionId) return;
        try {
            const bm = await this.api('POST', '/api/chat/bookmarks', {
                sessionId: this.currentSessionId, title, description
            });
            if (bm) { this.bookmarks.push(bm); this.renderBookmarks(); }
            this.closeModal('bookmarkModal');
            $('#bookmarkTitle').val('');
            $('#bookmarkDescription').val('');
        } catch (err) {
            console.error('Error creating bookmark:', err);
            this.showError('حدث خطأ في إنشاء العلامة المرجعية');
        }
    }

    async deleteBookmark(bookmarkId) {
        try {
            await this.api('DELETE', `/api/chat/bookmarks/${bookmarkId}`);
            this.bookmarks = this.bookmarks.filter(b => b.id !== bookmarkId);
            this.renderBookmarks();
        } catch (err) {
            console.error('Error deleting bookmark:', err);
            this.showError('حدث خطأ في حذف العلامة المرجعية');
        }
    }

    // UI Helpers
    showContextMenu(e) {
        const sessionItem = $(e.currentTarget);
        this.contextMenuTarget = sessionItem.data('session-id');

        const menu = $('#contextMenu');
        menu.css({
            display: 'block',
            left: e.pageX,
            top: e.pageY
        });
    }

    hideContextMenu() {
        $('#contextMenu').hide();
    }

    continueSession() {
        if (this.contextMenuTarget) {
            this.continueSessionById(this.contextMenuTarget);
        }
        this.hideContextMenu();
    }

    showRenameModal() {
        const sessionTitle = $(`.session-item[data-session-id="${this.contextMenuTarget}"] .session-title`).text();
        $('#newSessionTitle').val(sessionTitle);
        this.showModal('renameModal');
        this.hideContextMenu();
    }

    showDeleteModal() {
        const sessionTitle = $(`.session-item[data-session-id="${this.contextMenuTarget}"] .session-title`).text();
        $('#deleteSessionTitle').text(sessionTitle);
        this.showModal('deleteModal');
        this.hideContextMenu();
    }

    showBookmarkModal() {
        if (!this.currentSessionId) {
            this.showError('يرجى اختيار جلسة أولاً');
            return;
        }

        $('#bookmarkTitle').val('');
        $('#bookmarkDescription').val('');
        this.showModal('bookmarkModal');
    }

    searchSessions(query) {
        const items = $('.session-item');

        if (!query) {
            items.show();
            return;
        }

        items.each(function () {
            const title = $(this).find('.session-title').text().toLowerCase();
            const searchTerm = query.toLowerCase();

            if (title.includes(searchTerm)) {
                $(this).show();
            } else {
                $(this).hide();
            }
        });
    }

    showFieldError(message) {
        this.clearFieldError();
        const errorDiv = $(`<div id="fieldError" class="field-error"><i class="fas fa-exclamation-circle"></i> ${message}</div>`);
        $('#currentFieldSection').append(errorDiv);
    }

    clearFieldError() {
        $('#fieldError').remove();
    }

    showConnectionStatus(message, type) {
        $('.connection-status').remove();

        const statusEl = $(`
            <div class="connection-status ${type}">
                <div class="connection-status-indicator"></div>
                <span>${message}</span>
            </div>
        `);

        $('body').append(statusEl);

        if (type !== 'error') {
            setTimeout(() => statusEl.fadeOut(() => statusEl.remove()), 3000);
        }
    }

    showConnectionError() {
        this.showConnectionStatus('فشل الاتصال بالخادم', 'error');
    }

    showError(message) {
        const errorEl = $(`
            <div class="error-message">
                <i class="fas fa-exclamation-circle"></i>
                <span>${message}</span>
            </div>
        `);

        $('body').append(errorEl);
        setTimeout(() => errorEl.fadeOut(() => errorEl.remove()), 5000);
    }

    showModal(modalId) {
        const modalEl = document.getElementById(modalId);
        if (modalEl) {
            const modal = bootstrap.Modal.getOrCreateInstance(modalEl);
            modal.show();
        }
    }

    closeModal(modalId) {
        const modalEl = document.getElementById(modalId);
        if (modalEl) {
            const modal = bootstrap.Modal.getInstance(modalEl);
            if (modal) {
                modal.hide();
            }
        }
    }

    escapeHtml(text) {
        const div = $('<div>').text(text);
        return div.html();
    }

    // Render AI-returned content as HTML. GFM pipe tables become real HTML tables.
    // Caller is responsible for wrapping in a scoped container so CSS doesn't leak.
    renderMarkdownSafe(text) {
        const s = String(text ?? '');
        if (!s.trim()) return '';
        if (typeof marked !== 'undefined') {
            try {
                return marked.parse(s, { breaks: true, gfm: true });
            } catch (e) { /* fall through to plain */ }
        }
        return this.escapeHtml(s).replace(/\n/g, '<br>');
    }

    // Short plain-text preview — drop markdown syntax so previews read cleanly.
    stripMarkdown(text) {
        return String(text ?? '')
            .replace(/```[\s\S]*?```/g, ' ')
            .replace(/`([^`]+)`/g, '$1')
            .replace(/^#{1,6}\s+/gm, '')
            .replace(/\*\*([^*]+)\*\*/g, '$1')
            .replace(/\*([^*]+)\*/g, '$1')
            .replace(/__([^_]+)__/g, '$1')
            .replace(/_([^_]+)_/g, '$1')
            .replace(/^\s*[-*+]\s+/gm, '')
            .replace(/^\s*\d+\.\s+/gm, '')
            .replace(/\[([^\]]+)\]\([^)]+\)/g, '$1')
            .replace(/\|/g, ' ')
            .replace(/\n{2,}/g, ' ')
            .replace(/\s+/g, ' ')
            .trim();
    }

    // Collect the current value of a single field from its DOM subtree.
    // Mirrors the per-type logic submitSection uses across the whole form.
    collectFieldValue(field, container) {
        const $c = $(container);
        const fid = field.fieldId;
        const ft = field.fieldType;

        // Checkbox group (multi-select)
        if (ft === 14) {
            const vals = [];
            $c.find(`.field-input[data-field-id="${fid}"]:checked`).each((_, el) => vals.push($(el).val()));
            return vals.join(',');
        }
        // Radio group
        if (ft === 15) {
            return $c.find(`.field-input[data-field-id="${fid}"]:checked`).val() || '';
        }
        // Boolean
        if (ft === 5) {
            const cb = $c.find(`.field-input[data-field-id="${fid}"]`).first();
            return cb.is(':checked') ? 'true' : 'false';
        }
        // List
        if (ft === 7) {
            const items = [];
            $c.find('.list-item-input').each((_, el) => items.push($(el).val()));
            return JSON.stringify(items);
        }
        // Structured table
        if ([8, 9, 10].includes(ft)) {
            const rows = [];
            $c.find('tbody tr').each((_, tr) => {
                const row = {};
                $(tr).find('.table-cell-input').each((_, inp) => { row[$(inp).data('col')] = $(inp).val(); });
                rows.push(row);
            });
            return JSON.stringify(rows);
        }
        // Dynamic cards — sync already maintains the hidden input; read it.
        if (field.includeDynamicFields && field.dynamicFields?.length > 0) {
            const hidden = $c.find(`input.field-input[data-field-id="${fid}"]`).first();
            return hidden.val() || '';
        }
        // Default — plain text/number/date/email/select/textarea
        const el = $c.find(`.field-input[data-field-id="${fid}"]`).first();
        return el.val() || '';
    }

    // ── Wizard Document Builder Methods (002) ──────────────────────────────

    /**
     * Render the section navigation rail from wizard state.
     * Re-renders the entire rail and highlights the active section.
     */
    renderWizard(state) {
        if (!state || !state.sections) return;

        const rail = $('#sectionList');
        rail.empty();

        const total = state.sections.length;
        const complete = state.sections.filter(s => s.status === 'complete').length;
        const pct = total > 0 ? Math.round((complete / total) * 100) : 0;
        $('#wizardProgressFill').css('width', pct + '%');

        state.sections.forEach((section, index) => {
            const isActive = index === state.currentSectionIndex;
            const iconClass = section.status === 'complete' ? 'fas fa-check' :
                              section.status === 'in_progress' ? 'fas fa-pen' : 'fas fa-circle';

            // T035: build summary card HTML if we have cached fields for this section
            const cachedFields = this.sectionFieldsCache[section.sectionId];
            const summaryCardHtml = (section.status === 'complete' && cachedFields)
                ? this.renderSummaryCard(section.sectionId, cachedFields)
                : '';

            const item = $(`
                <div class="section-item ${isActive ? 'active' : ''} ${section.status}"
                     data-section-id="${section.sectionId}" data-index="${index}">
                    <div class="section-item-header">
                        <div class="section-status-icon ${section.status}">
                            <i class="${iconClass}"></i>
                        </div>
                        <div class="section-item-label">${this.escapeHtml(section.displayName)}</div>
                        <span class="section-field-count">${section.fieldCount || ''}</span>
                    </div>
                    ${summaryCardHtml}
                </div>
            `);

            item.on('click', () => this.navigateToSection(index));
            rail.append(item);
        });

        // Completeness dashboard at bottom of rail
        this.renderCompletenessDashboard(state, rail);

        // If current section changed, load its fields
        if (this.wizardState && state.currentSectionIndex !== this.wizardState.currentSectionIndex) {
            this.wizardState = state;
            // Skip navigation if thinking overlay is active (AI enrichment in progress)
            // or if SubmitSection already sent SectionFieldsReceived to avoid duplicate round trip
            if (!$('#thinkingOverlay').hasClass('active') && !this._suppressNextSectionNav) {
                this.navigateToSection(state.currentSectionIndex);
            }
            this._suppressNextSectionNav = false;
        } else {
            this.wizardState = state;
            // Initial load: always navigate to the valid last section.
            // Clamp index so a past-the-end value (all sections complete) still loads the last section.
            if (!this.currentSectionFields) {
                const clampedIdx = Math.min(Math.max(0, state.currentSectionIndex), state.sections.length - 1);
                this.navigateToSection(clampedIdx);
            }
        }
    }

    renderCompletenessDashboard(state, rail) {
        const total = state.sections.length;
        const complete = state.sections.filter(s => s.status === 'complete').length;
        const inProgress = state.sections.filter(s => s.status === 'in_progress').length;
        const notStarted = total - complete - inProgress;

        // Count total fields and filled fields across all cached sections
        let totalFields = 0;
        let filledFields = 0;
        state.sections.forEach(section => {
            const cached = this.sectionFieldsCache[section.sectionId];
            if (cached && Array.isArray(cached)) {
                totalFields += cached.length;
                filledFields += cached.filter(f =>
                    f.fieldValue && f.fieldValue.trim() !== '' && f.fieldValue !== '[]' && f.fieldValue !== '[{}]'
                ).length;
            } else if (section.fieldCount) {
                totalFields += section.fieldCount;
            }
        });

        const fieldPct = totalFields > 0 ? Math.round((filledFields / totalFields) * 100) : 0;

        const dashboard = $(`
            <div class="completeness-dashboard mt-3 p-2 border-top">
                <div class="d-flex justify-content-between align-items-center mb-1">
                    <small class="fw-bold text-muted"><i class="fas fa-chart-pie me-1"></i>اكتمال الوثيقة</small>
                    <span class="badge ${fieldPct >= 80 ? 'bg-success' : fieldPct >= 40 ? 'bg-warning' : 'bg-secondary'}">${fieldPct}%</span>
                </div>
                <div class="progress mb-2" style="height: 6px">
                    <div class="progress-bar bg-success" style="width: ${(complete/total*100)}%" title="مكتمل"></div>
                    <div class="progress-bar bg-warning" style="width: ${(inProgress/total*100)}%" title="قيد التقدم"></div>
                </div>
                <div class="d-flex justify-content-between" style="font-size: 0.7rem">
                    <span class="text-success"><i class="fas fa-check me-1"></i>${complete} مكتمل</span>
                    <span class="text-warning"><i class="fas fa-pen me-1"></i>${inProgress} جارٍ</span>
                    <span class="text-muted"><i class="fas fa-circle me-1"></i>${notStarted} متبقي</span>
                </div>
                ${totalFields > 0 ? `<small class="text-muted d-block mt-1" style="font-size: 0.65rem">${filledFields}/${totalFields} حقل معبأ</small>` : ''}
            </div>
        `);
        rail.append(dashboard);
    }

    /**
     * Navigate to a section: highlight it in the rail, load its fields.
     */
    async navigateToSection(sectionIndex) {
        if (!this.wizardState || !this.wizardState.sections) return;
        const section = this.wizardState.sections[sectionIndex];
        if (!section) return;

        // If review screen is showing, hide it and restore the tab UI
        if ($('#reviewScreen').is(':visible')) {
            $('#reviewScreen').hide();
            $('#wizardTabs').show();
            $('#wizardTabContent').show();
            this.switchTab('input');
        }

        // Highlight active section in rail
        $('.section-item').removeClass('active');
        $(`.section-item[data-index="${sectionIndex}"]`).addClass('active');

        // Show loading indicator — ensure input panel is visible and both editors are hidden
        $('#processEditor').hide();
        $('#ucEditor').hide();
        const panel = $('#inputTabPanel');
        panel.show();
        panel.html('<div class="text-center p-5"><i class="fas fa-spinner fa-spin fa-2x text-primary"></i><p class="mt-2 text-muted">جاري تحميل القسم...</p></div>');

        // Load section fields from server via REST
        try {
            const sectionFields = await this.api('GET',
                `/api/chat/document-sessions/${this.currentSessionId}/sections/${section.sectionId}/fields`);
            if (!sectionFields) {
                this.showToast('لم يتم العثور على بيانات القسم', 'warning');
                return;
            }
            this.currentSectionFields = sectionFields;
            this.sectionFieldsCache[sectionFields.sectionId] = sectionFields.fields;
            if (sectionFields.status === 'complete') {
                this.renderSectionReadonly(sectionFields);
            } else {
                this.renderSectionForm(sectionFields);
            }
            this.refreshSectionSummaryCard(sectionFields.sectionId);
        } catch (e) {
            console.error('Error getting section fields:', e);
            panel.html('<div class="text-center p-5 text-danger"><i class="fas fa-exclamation-triangle fa-2x"></i><p class="mt-2">فشل تحميل القسم — حاول مرة أخرى</p></div>');
            this.showToast('فشل تحميل بيانات القسم', 'danger');
        }
    }

    /**
     * Render all fields of a section as an editable form.
     */
    renderSectionForm(sectionFields) {
        // Hide both editors and restore input panel when switching to a normal section
        $('#processEditor').hide();
        $('#ucEditor').hide();
        $('#inputTabPanel').show();

        // Route USE_CASES section to the UC editor
        if ((sectionFields.sectionCode ?? '').toUpperCase() === 'USE_CASES') {
            this._renderUseCasesSection(sectionFields);
            return;
        }

        // Route BUSINESS_PROCESSES section to the structured editor (legacy support)
        const hasProcessField = sectionFields.fields?.some(
            f => (f.fieldCode ?? '').toUpperCase() === 'BUSINESS_PROCESSES_LIST');
        if (hasProcessField) {
            this._renderProcessesSection(sectionFields);
            return;
        }

        const panel = $('#inputTabPanel');

        let html = `<div class="section-form-header">
            <h4 class="section-form-title">${this.escapeHtml(sectionFields.sectionName)}</h4>
        </div>
        <div class="section-fields-form" data-section-id="${sectionFields.sectionId}">`;

        sectionFields.fields.forEach(field => {
            html += this.renderFieldWithGuidance(field);
        });

        // Determine current section index for navigation
        const currentIdx = this.wizardState?.sections?.findIndex(s => s.sectionId === sectionFields.sectionId) ?? -1;
        const hasPrev = currentIdx > 0;

        html += `</div>
        <div class="section-form-actions mt-3 d-flex gap-2">
            ${hasPrev ? `<button class="btn btn-outline-secondary" onclick="documentApp.navigateToSection(${currentIdx - 1})">
                <i class="fas fa-arrow-right me-1"></i>القسم السابق
            </button>` : ''}
            <button class="btn btn-primary section-submit-btn" onclick="documentApp.submitSection(${sectionFields.sectionId})">
                <i class="fas fa-arrow-left me-1"></i>القسم التالي
            </button>
        </div>`;

        panel.html(html);

        // Wire validation
        sectionFields.fields.forEach(field => {
            this.wireFieldValidation(field);
        });
    }

    /**
     * Show the structured process editor in place of the plain-text processes field.
     * Injects a hidden sentinel value so submitSection passes validation, then shows the editor.
     */
    _renderProcessesSection(sectionFields) {
        const processField = sectionFields.fields.find(
            f => (f.fieldCode ?? '').toUpperCase() === 'BUSINESS_PROCESSES_LIST');
        const fieldId = processField?.fieldId ?? 33;

        const currentIdx = this.wizardState?.sections?.findIndex(s => s.sectionId === sectionFields.sectionId) ?? -1;
        const hasPrev = currentIdx > 0;

        const panel = $('#inputTabPanel');

        // Put sentinel + nav buttons inside the input panel
        panel.html(`
            <div class="section-form-header">
                <h4 class="section-form-title">${this.escapeHtml(sectionFields.sectionName)}</h4>
            </div>
            <div class="section-fields-form" data-section-id="${sectionFields.sectionId}">
                <input type="hidden" class="field-input" data-field-id="${fieldId}" value="__PROCESSES_SAVED__">
            </div>`);

        // Hide the input tab panel and show the process editor (sibling element)
        panel.hide();

        // Show process editor immediately so the user sees the container
        $('#processEditor').show();

        // Add nav buttons inside the process editor
        let navHtml = `<div class="section-form-actions mt-3 d-flex gap-2 p-3">
            ${hasPrev ? `<button class="btn btn-outline-secondary" onclick="documentApp.navigateToSection(${currentIdx - 1})">
                <i class="fas fa-arrow-right me-1"></i>القسم السابق
            </button>` : ''}
            <button class="btn btn-primary" onclick="documentApp.submitSection(${sectionFields.sectionId})">
                <i class="fas fa-arrow-left me-1"></i>القسم التالي
            </button>
        </div>`;
        $('#processEditor .process-nav-actions').remove();
        $('#processEditor').append(`<div class="process-nav-actions">${navHtml}</div>`);

        // Initialise process editor (loads processes from API and renders them)
        if (!this.processEditor && typeof ProcessEditor !== 'undefined') {
            this.processEditor = new ProcessEditor(this);
        }
        if (this.processEditor) {
            window.processEditorApp = this.processEditor;
            this.processEditor.initialize(this.currentSessionId);
        }
    }

    /**
     * Show the Use Case editor in place of the plain-text input panel.
     * Follows the same pattern as _renderProcessesSection.
     */
    _renderUseCasesSection(sectionFields) {
        // Always hide the new-document sidebar button while inside the wizard builder
        $('#newDocumentBtn').hide();

        const currentIdx = this.wizardState?.sections?.findIndex(s => s.sectionId === sectionFields.sectionId) ?? -1;
        const hasPrev = currentIdx > 0;
        const panel = $('#inputTabPanel');

        // Put a minimal form shell in the (hidden) input panel so submitSection can find
        // the section form and POST an empty fieldValues object to mark the section complete.
        // data-field-id="0" is intentionally falsy — submitSection's !fieldId guard skips it,
        // so nothing invalid is sent to the server.
        panel.html(`
            <div class="section-form-header">
                <h4 class="section-form-title">${this.escapeHtml(sectionFields.sectionName)}</h4>
            </div>
            <div class="section-fields-form" data-section-id="${sectionFields.sectionId}">
                <input type="hidden" class="field-input" data-field-id="0" value="__UC_SAVED__">
            </div>`);
        panel.hide();

        // Show the UC editor shell
        const ucEditorEl = $('#ucEditor');
        ucEditorEl.show();

        // Inject nav buttons into the UC editor
        const navHtml = `<div class="section-form-actions mt-3 d-flex gap-2 p-3">
            ${hasPrev ? `<button class="btn btn-outline-secondary" onclick="documentApp.navigateToSection(${currentIdx - 1})">
                <i class="fas fa-arrow-right me-1"></i>القسم السابق
            </button>` : ''}
            <button class="btn btn-primary" onclick="documentApp.submitSection(${sectionFields.sectionId})">
                <i class="fas fa-arrow-left me-1"></i>القسم التالي
            </button>
        </div>`;
        ucEditorEl.find('.uc-nav-actions').remove();
        ucEditorEl.append(`<div class="uc-nav-actions">${navHtml}</div>`);

        // Initialise UC editor and load data
        if (!this.ucEditor) {
            this.ucEditor = new UseCaseEditor(this);
            window.ucEditorApp = this.ucEditor;
        }
        this.ucEditor.initialize(this.currentSessionId);
    }

    /**
     * Render a single field control with label, help text, and input.
     * T017: Added split-view UI for AI enrichment with accept/edit/regenerate/revert actions.
     */
    renderFieldWithGuidance(field) {
        const savedVal = (this.sectionFieldValues[field.sectionId] || {})[field.fieldId]
                         || field.currentValue || field.defaultValue || '';
        const requiredMark = field.isRequired ? '<span class="required-indicator">*</span>' : '';
        const helpHtml = field.helpText ? `<p class="field-help">${this.escapeHtml(field.helpText)}</p>` : '';

        // If this field has DynamicFields, render as activity card builder instead
        if (field.includeDynamicFields && field.dynamicFields && field.dynamicFields.length > 0) {
            return this.renderDynamicFieldCards(field, savedVal);
        }

        let inputHtml = this.renderInputControl(field, savedVal);
        const maxLen = field.maxLength ? ` / ${field.maxLength}` : '';
        const charCount = (field.fieldType === 2) ?
            `<div class="char-count" id="cc-${field.fieldId}">0${maxLen} حرف</div>` : '';

        // T017: Check if field has AI-enriched value
        const hasAiValue = field.aiEnhancedValue && field.aiEnhancedValue.trim() !== '';
        const isProcessing = field.aiProcessingStatus === 1;
        const isAccepted = field.aiProcessingStatus === 2;

        // Build split-view UI if AI value exists or is processing
        let splitViewHtml = '';
        if (hasAiValue || isProcessing) {
            splitViewHtml = this.renderFieldSplitView(field, savedVal, isProcessing);
        }

        // Add AI enrich button for fields that haven't been processed yet
        let enrichButtonHtml = '';
        if (!hasAiValue && !isProcessing && field.dataProcessingTypeId === 2 && savedVal.trim() !== '') {
            enrichButtonHtml = `
                <div class="field-ai-enrich-trigger mt-2">
                    <button type="button" class="btn btn-sm btn-outline-primary" onclick="documentApp.enrichFieldWithAI(${field.fieldId})">
                        <i class="fas fa-sparkles me-1"></i>تحسين بالذكاء الاصطناعي
                    </button>
                </div>`;
        }

        // Add "View AI Instructions" button (T033)
        const viewInstructionsButton = `
            <div class="field-ai-instructions mt-2">
                <button type="button" class="btn btn-sm btn-outline-info" onclick="documentApp.showAiInstructions(${field.fieldId}, '${this.escapeHtml(field.fieldCode)}', '${this.escapeHtml(field.displayName)}')" title="عرض تعليمات الذكاء الاصطناعي">
                    <i class="fas fa-info-circle me-1"></i>تعليمات الذكاء الاصطناعي
                </button>
            </div>`;

        return `<div class="field-wrapper ${hasAiValue ? 'has-ai-split' : ''}" data-field-id="${field.fieldId}">
            <label class="field-label" for="field-${field.fieldId}">
                ${this.escapeHtml(field.displayName)}${requiredMark}
            </label>
            ${helpHtml}
            ${inputHtml}
            ${charCount}
            ${enrichButtonHtml}
            ${viewInstructionsButton}
            ${splitViewHtml}
            <div class="validation-feedback" id="vf-${field.fieldId}"></div>
        </div>`;
    }

    renderInputControl(field, savedVal) {
        const esc = (v) => this.escapeHtml(String(v || ''));
        const ph = esc(field.placeholderText || '');
        const id = `field-${field.fieldId}`;
        const maxlen = field.maxLength ? `maxlength="${field.maxLength}"` : '';

        switch (field.fieldType) {
            case 2: // Textarea
                return `<textarea id="${id}" class="form-control field-input" data-field-id="${field.fieldId}"
                    placeholder="${ph}" rows="5" ${maxlen}>${esc(savedVal)}</textarea>`;
            case 3: // Number
                return `<input type="number" id="${id}" class="form-control field-input" data-field-id="${field.fieldId}"
                    placeholder="${ph}" value="${esc(savedVal)}">`;
            case 4: // Date
                return `<input type="date" id="${id}" class="form-control field-input" data-field-id="${field.fieldId}"
                    value="${esc(savedVal)}">`;
            case 5: // Boolean
                const checked = savedVal === 'true' || savedVal === true ? 'checked' : '';
                return `<div class="form-check">
                    <input type="checkbox" id="${id}" class="form-check-input field-input" data-field-id="${field.fieldId}" ${checked}>
                    <label class="form-check-label" for="${id}">${esc(field.displayName)}</label>
                </div>`;
            case 6: // Select
            case 14: // Checkbox
            case 15: { // Radio
                let options = [];
                try { options = JSON.parse(field.fieldOptions || '[]'); } catch(e) {}
                if (field.fieldType === 6) {
                    const opts = options.map(o => {
                        const v = typeof o === 'string' ? o : (o.value || o.label || o);
                        const sel = savedVal === v ? 'selected' : '';
                        return `<option value="${esc(v)}" ${sel}>${esc(v)}</option>`;
                    }).join('');
                    return `<select id="${id}" class="form-select field-input" data-field-id="${field.fieldId}">
                        <option value="">-- اختر --</option>${opts}</select>`;
                }
                const inputType = field.fieldType === 14 ? 'checkbox' : 'radio';
                const groupHtml = options.map((o, i) => {
                    const v = typeof o === 'string' ? o : (o.value || o.label || o);
                    const checked = savedVal === v ? 'checked' : '';
                    return `<div class="form-check">
                        <input type="${inputType}" id="${id}-${i}" name="${id}"
                            class="form-check-input field-input" data-field-id="${field.fieldId}"
                            value="${esc(v)}" ${checked}>
                        <label class="form-check-label" for="${id}-${i}">${esc(v)}</label>
                    </div>`;
                }).join('');
                return `<div class="field-options-group">${groupHtml}</div>`;
            }
            case 7: // List — dynamic items
                return this.renderListInput(field, savedVal);
            case 8:  // StructuredList
            case 9:  // MessageStructure
            case 10: // TermsStructure
                return this.renderTableInput(field, savedVal);
            case 13: // Email
                return `<input type="email" id="${id}" class="form-control field-input" data-field-id="${field.fieldId}"
                    placeholder="${ph}" value="${esc(savedVal)}">`;
            default:
                return `<input type="text" id="${id}" class="form-control field-input" data-field-id="${field.fieldId}"
                    placeholder="${ph}" value="${esc(savedVal)}" ${maxlen}>`;
        }
    }

    // ── List Input Component (FieldType 7) ────────────────────────────────
    renderListInput(field, savedVal) {
        const esc = (v) => this.escapeHtml(String(v || ''));
        const id = `field-${field.fieldId}`;
        let items = [];
        if (savedVal) {
            try { items = JSON.parse(savedVal); } catch(e) {
                items = String(savedVal).split('\n').filter(s => s.trim());
            }
        }
        if (items.length === 0) items = [''];

        let html = `<div id="${id}-list" class="list-input-container" data-field-id="${field.fieldId}">`;
        items.forEach((item, i) => {
            html += `<div class="list-input-row d-flex align-items-center mb-2">
                <span class="list-row-number badge bg-secondary me-2">${i + 1}</span>
                <input type="text" class="form-control list-item-input" value="${esc(item)}" placeholder="${esc(field.placeholderText || '')}">
                <button type="button" class="btn btn-sm btn-outline-danger ms-2 list-remove-btn" title="حذف"><i class="fas fa-times"></i></button>
            </div>`;
        });
        html += `<button type="button" class="btn btn-sm btn-outline-primary mt-1 list-add-btn" data-field-id="${field.fieldId}">
            <i class="fas fa-plus me-1"></i>إضافة عنصر
        </button>`;
        // Hidden field that submitSection reads
        html += `<input type="hidden" id="${id}" class="field-input" data-field-id="${field.fieldId}" value="${esc(JSON.stringify(items))}">`;
        html += `</div>`;

        // Wire events after render
        setTimeout(() => this.wireListEvents(field.fieldId), 50);
        return html;
    }

    wireListEvents(fieldId) {
        const container = $(`#field-${fieldId}-list`);
        if (!container.length) return;

        const syncHidden = () => {
            const items = [];
            container.find('.list-item-input').each((_, el) => { items.push($(el).val()); });
            $(`#field-${fieldId}`).val(JSON.stringify(items));
            // Re-number
            container.find('.list-row-number').each((i, el) => { $(el).text(i + 1); });
        };

        container.off('click', '.list-add-btn').on('click', '.list-add-btn', () => {
            const count = container.find('.list-input-row').length;
            const row = $(`<div class="list-input-row d-flex align-items-center mb-2">
                <span class="list-row-number badge bg-secondary me-2">${count + 1}</span>
                <input type="text" class="form-control list-item-input" placeholder="">
                <button type="button" class="btn btn-sm btn-outline-danger ms-2 list-remove-btn" title="حذف"><i class="fas fa-times"></i></button>
            </div>`);
            container.find('.list-add-btn').before(row);
            row.find('input').focus();
            syncHidden();
        });

        container.off('click', '.list-remove-btn').on('click', '.list-remove-btn', function() {
            if (container.find('.list-input-row').length > 1) {
                $(this).closest('.list-input-row').remove();
                syncHidden();
            }
        });

        container.off('input', '.list-item-input').on('input', '.list-item-input', syncHidden);
    }

    // ── Field-by-Field AI Enrichment (US2 - T017/T018) ────────────────────

    /**
     * Render split-view UI showing original input vs AI-enriched output.
     * T017: Split-view with accept/edit/regenerate/revert actions.
     * T018: Per-field spinner during AI processing.
     */
    renderFieldSplitView(field, originalValue, isProcessing) {
        const aiValue = field.aiEnhancedValue || '';
        const statusClass = isProcessing ? 'processing' : (field.aiProcessingStatus === 2 ? 'accepted' : '');

        return `
            <div class="field-split-view" data-field-id="${field.fieldId}">
                <!-- Original Input Panel -->
                <div class="field-split-panel field-original-panel">
                    <div class="field-split-header">
                        <span class="field-split-title">
                            <i class="fas fa-user-edit text-muted"></i>
                            إدخال المستخدم الأصلي
                        </span>
                    </div>
                    <div class="field-split-area"><div class="md-body">${this.renderMarkdownSafe(originalValue)}</div></div>
                </div>

                <!-- AI-Enriched Panel -->
                <div class="field-split-panel field-ai-panel ${statusClass}">
                    <div class="field-split-header">
                        <span class="field-split-title">
                            <i class="fas fa-brain" style="color: #6366f1;"></i>
                            النسخة المحسّنة بالذكاء الاصطناعي
                            ${isProcessing ? '' : '<span class="ai-badge">AI</span>'}
                        </span>
                        ${!isProcessing && aiValue ? `
                            <span class="field-status-badge field-status-processed">
                                <i class="fas fa-check-circle"></i> مكتمل
                            </span>
                        ` : ''}
                    </div>
                    <div class="field-split-area">
                        ${isProcessing ? `
                            <div class="field-ai-spinner">
                                <div class="spinner-border" role="status"></div>
                                <span class="field-ai-spinner-text">جاري التحسين بالذكاء الاصطناعي...</span>
                            </div>
                        ` : `<div class="md-body">${this.renderMarkdownSafe(aiValue)}</div>`}
                    </div>

                    ${!isProcessing && aiValue ? `
                        <div class="field-actions-group">
                            <button type="button" class="btn btn-accept-ai" onclick="documentApp.acceptAiEnhancement(${field.fieldId})" title="قبول النسخة المحسّنة">
                                <i class="fas fa-check"></i> قبول
                            </button>
                            <button type="button" class="btn btn-edit-ai" onclick="documentApp.editAiEnhancement(${field.fieldId})" title="تعديل النسخة المحسّنة">
                                <i class="fas fa-pen"></i> تعديل
                            </button>
                            <button type="button" class="btn btn-regenerate-ai" onclick="documentApp.regenerateAiEnhancement(${field.fieldId})" title="إعادة التوليد">
                                <i class="fas fa-redo"></i> إعادة
                            </button>
                            <button type="button" class="btn btn-revert-ai" onclick="documentApp.revertAiEnhancement(${field.fieldId})" title="تجاوز النسخة المحسّنة">
                                <i class="fas fa-undo"></i> تراجع
                            </button>
                        </div>
                    ` : ''}
                </div>
            </div>
        `;
    }

    /**
     * Trigger AI enrichment for a single field.
     * T017: User initiates AI enrichment on demand.
     */
    async enrichFieldWithAI(fieldId) {
        const field = this.currentSectionFields?.fields.find(f => f.fieldId === fieldId);
        if (!field) return;

        const value = $(`#field-${fieldId}`).val() || '';
        if (!value.trim()) {
            this.showError('يرجى إدخال نص في الحقل قبل تحسينه بالذكاء الاصطناعي');
            return;
        }

        // Mark as processing and re-render
        field.aiProcessingStatus = 1;
        field.fieldValue = value;
        this.renderSectionForm(this.currentSectionFields);

        // Call existing enhance-field API
        try {
            await this.api('POST', '/api/ai/enhance-field', {
                sessionId: this.currentSessionId,
                fieldId: fieldId,
                fieldCode: field.fieldCode,
                displayName: field.displayName,
                fieldValue: value,
                sectionName: field.sectionName || '',
                projectName: '',
                documentType: ''
            });
            // SignalR will handle FieldProcessingComplete event
        } catch (error) {
            console.error('AI enrichment error:', error);
            this.showError('حدث خطأ في الاتصال بالذكاء الاصطناعي');
            field.aiProcessingStatus = 3; // failed
            this.renderSectionForm(this.currentSectionFields);
        }
    }

    /**
     * Accept AI enhancement - copy AI value to main input.
     */
    acceptAiEnhancement(fieldId) {
        const field = this.currentSectionFields?.fields.find(f => f.fieldId === fieldId);
        if (!field || !field.aiEnhancedValue) return;

        $(`#field-${fieldId}`).val(field.aiEnhancedValue);

        // Update cache
        if (!this.sectionFieldValues[field.sectionId]) {
            this.sectionFieldValues[field.sectionId] = {};
        }
        this.sectionFieldValues[field.sectionId][fieldId] = field.aiEnhancedValue;

        // Mark as accepted
        field.aiProcessingStatus = 2;
        this.renderSectionForm(this.currentSectionFields);

        this.showSuccess('تم قبول النسخة المحسّنة');
    }

    /**
     * Edit AI enhancement - copy AI value to input for editing.
     */
    editAiEnhancement(fieldId) {
        const field = this.currentSectionFields?.fields.find(f => f.fieldId === fieldId);
        if (!field || !field.aiEnhancedValue) return;

        const editor = $(`#field-${fieldId}`);
        editor.val(field.aiEnhancedValue);
        editor.focus();

        // Update cache
        if (!this.sectionFieldValues[field.sectionId]) {
            this.sectionFieldValues[field.sectionId] = {};
        }
        this.sectionFieldValues[field.sectionId][fieldId] = field.aiEnhancedValue;

        this.showSuccess('يمكنك تعديل النص الآن');
    }

    /**
     * Regenerate AI enhancement - request new AI version.
     */
    async regenerateAiEnhancement(fieldId) {
        const field = this.currentSectionFields?.fields.find(f => f.fieldId === fieldId);
        if (!field) return;

        const value = $(`#field-${fieldId}`).val() || field.fieldValue || '';
        if (!value.trim()) {
            this.showError('لا يوجد نص لإعادة التوليد');
            return;
        }

        // Mark as processing
        field.aiProcessingStatus = 1;
        field.fieldValue = value;
        this.renderSectionForm(this.currentSectionFields);

        // Call same enhance-field API (regenerate = enhance again)
        try {
            await this.api('POST', '/api/ai/enhance-field', {
                sessionId: this.currentSessionId,
                fieldId: fieldId,
                fieldCode: field.fieldCode,
                displayName: field.displayName,
                fieldValue: value,
                sectionName: field.sectionName || '',
                projectName: '',
                documentType: ''
            });
        } catch (error) {
            console.error('AI regeneration error:', error);
            this.showError('حدث خطأ في إعادة التوليد');
            field.aiProcessingStatus = 3;
            this.renderSectionForm(this.currentSectionFields);
        }
    }

    /**
     * Revert AI enhancement - discard AI version and keep original.
     */
    revertAiEnhancement(fieldId) {
        const field = this.currentSectionFields?.fields.find(f => f.fieldId === fieldId);
        if (!field) return;

        // Clear AI value
        field.aiEnhancedValue = null;
        field.aiProcessingStatus = 0;

        // Clear cache for this field
        if (this.sectionFieldValues[field.sectionId]) {
            delete this.sectionFieldValues[field.sectionId][fieldId];
        }

        this.renderSectionForm(this.currentSectionFields);
        this.showToast('تم تجاهل النسخة المحسّنة', 'info');
    }

    /**
     * Show AI instructions modal for a field (US4 - T033)
     */
    async showAiInstructions(fieldId, fieldCode, fieldName) {
        try {
            // Fetch prompt from public (authenticated) endpoint
            const result = await this.api('GET', `/api/chat/fields/${fieldCode}/ai-instructions`);

            if (result?.data) {
                const data = result.data;

                // Populate modal
                $('#aiInstructionsFieldCode').val(fieldCode);
                $('#aiInstructionsFieldName').text(data.displayName || fieldName);
                $('#aiInstructionsEnhancedPrompt').text(data.enhancedPrompt || 'لا توجد تعليمات محسّنة');
                $('#aiInstructionsModelHint').text(data.modelHint === 'heavy' ? 'نموذج متقدم (Heavy)' : 'نموذج خفيف (Light)');
                $('#aiInstructionsOutputFormat').text(data.outputFormat || 'نص');

                // Show example output if available
                if (data.exampleOutput) {
                    $('#aiInstructionsExampleOutput').text(data.exampleOutput);
                    $('#aiInstructionsExampleContainer').show();
                } else {
                    $('#aiInstructionsExampleContainer').hide();
                }

                // Show modal — store instance on element so getInstance() always finds it
                const modalEl = document.getElementById('aiInstructionsModal');
                const modal = bootstrap.Modal.getOrCreateInstance(modalEl, { backdrop: true, keyboard: true });
                this._aiInstructionsModal = modal;
                modal.show();
            } else {
                this.showToast('لا توجد تعليمات ذكاء اصطناعي متاحة لهذا الحقل', 'info');
            }
        } catch (error) {
            console.error('Error loading AI instructions:', error);
            this.showToast('فشل تحميل تعليمات الذكاء الاصطناعي', 'danger');
        }
    }

    // ── Table Input Component (FieldType 8, 9, 10) ──────────────────────
    renderTableInput(field, savedVal) {
        const esc = (v) => this.escapeHtml(String(v || ''));
        const id = `field-${field.fieldId}`;

        // Parse column definitions from fieldOptions (preferred) or contentTemplate
        let columns = [];
        try {
            const opts = JSON.parse(field.fieldOptions || '{}');
            columns = opts.columns || [];
        } catch(e) {}
        if (columns.length === 0) {
            try {
                const ct = JSON.parse(field.contentTemplate || '{}');
                columns = ct.columns || [];
            } catch(e) {}
        }
        if (columns.length === 0) {
            // Fallback to textarea
            return `<textarea id="${id}" class="form-control field-input" data-field-id="${field.fieldId}"
                rows="5">${esc(savedVal)}</textarea>`;
        }

        // Parse saved rows (JSON array or markdown pipe-table from AI)
        let rows = [];
        if (savedVal) {
            try { rows = JSON.parse(savedVal); } catch(e) {
                if (String(savedVal).includes('|')) rows = this.parseMarkdownTable(savedVal, columns);
            }
        }
        if (!Array.isArray(rows) || rows.length === 0) rows = [{}];

        let html = `<div id="${id}-table" class="table-input-container" data-field-id="${field.fieldId}">
            <div class="table-responsive">
            <table class="table table-bordered table-sm structured-table">
                <thead class="table-light"><tr>
                    <th style="width:40px">#</th>`;
        columns.forEach(col => { html += `<th>${esc(col)}</th>`; });
        html += `<th style="width:50px"></th></tr></thead><tbody>`;

        rows.forEach((row, ri) => {
            html += `<tr>`;
            html += `<td class="text-center table-row-number">${ri + 1}</td>`;
            columns.forEach((col, ci) => {
                const val = row[col] || row[ci] || '';
                html += `<td><input type="text" class="form-control form-control-sm table-cell-input"
                    data-col="${esc(col)}" value="${esc(val)}"></td>`;
            });
            html += `<td class="text-center">
                <button type="button" class="btn btn-sm btn-outline-danger table-remove-row" title="حذف"><i class="fas fa-times"></i></button>
            </td></tr>`;
        });

        html += `</tbody></table></div>
            <button type="button" class="btn btn-sm btn-outline-primary mt-1 table-add-row" data-field-id="${field.fieldId}">
                <i class="fas fa-plus me-1"></i>إضافة صف
            </button>
            <input type="hidden" id="${id}" class="field-input" data-field-id="${field.fieldId}" value="${esc(JSON.stringify(rows))}">
        </div>`;

        setTimeout(() => this.wireTableEvents(field.fieldId, columns), 50);
        return html;
    }

    wireTableEvents(fieldId, columns) {
        const container = $(`#field-${fieldId}-table`);
        if (!container.length) return;

        const syncHidden = () => {
            const rows = [];
            container.find('tbody tr').each((_, tr) => {
                const row = {};
                $(tr).find('.table-cell-input').each((_, inp) => {
                    row[$(inp).data('col')] = $(inp).val();
                });
                rows.push(row);
            });
            $(`#field-${fieldId}`).val(JSON.stringify(rows));
            container.find('.table-row-number').each((i, el) => { $(el).text(i + 1); });
        };

        container.off('click', '.table-add-row').on('click', '.table-add-row', () => {
            const count = container.find('tbody tr').length;
            let tr = `<tr><td class="text-center table-row-number">${count + 1}</td>`;
            columns.forEach(col => {
                tr += `<td><input type="text" class="form-control form-control-sm table-cell-input"
                    data-col="${this.escapeHtml(col)}" value=""></td>`;
            });
            tr += `<td class="text-center">
                <button type="button" class="btn btn-sm btn-outline-danger table-remove-row" title="حذف"><i class="fas fa-times"></i></button>
            </td></tr>`;
            container.find('tbody').append(tr);
            container.find('tbody tr:last input:first').focus();
            syncHidden();
        });

        container.off('click', '.table-remove-row').on('click', '.table-remove-row', function() {
            if (container.find('tbody tr').length > 1) {
                $(this).closest('tr').remove();
                syncHidden();
            }
        });

        container.off('input', '.table-cell-input').on('input', '.table-cell-input', syncHidden);

        // Bulk paste handler: paste TSV data from Excel/Word into table
        container.off('paste', '.table-cell-input').on('paste', '.table-cell-input', (e) => {
            const clipboardData = e.originalEvent.clipboardData;
            if (!clipboardData) return;
            const text = clipboardData.getData('text/plain');
            if (!text || !text.includes('\t')) return; // Only handle TSV (tabbed) data

            e.preventDefault();
            const rows = text.trim().split('\n').map(r => r.split('\t'));
            if (rows.length === 0) return;

            // Detect if first row is a header (matches column names)
            let dataRows = rows;
            const firstRowLower = rows[0].map(c => c.trim());
            const colsLower = columns.map(c => c.trim());
            if (firstRowLower.length === colsLower.length &&
                firstRowLower.every((c, i) => c === colsLower[i])) {
                dataRows = rows.slice(1); // Skip header row
            }

            // Clear existing rows and add pasted data
            container.find('tbody').empty();
            const esc = (v) => this.escapeHtml(String(v || ''));
            dataRows.forEach((row, ri) => {
                let tr = `<tr><td class="text-center table-row-number">${ri + 1}</td>`;
                columns.forEach((col, ci) => {
                    const val = ci < row.length ? row[ci].trim() : '';
                    tr += `<td><input type="text" class="form-control form-control-sm table-cell-input"
                        data-col="${esc(col)}" value="${esc(val)}"></td>`;
                });
                tr += `<td class="text-center">
                    <button type="button" class="btn btn-sm btn-outline-danger table-remove-row"><i class="fas fa-times"></i></button>
                </td></tr>`;
                container.find('tbody').append(tr);
            });
            syncHidden();
            this.showSuccess(`تم لصق ${dataRows.length} صف من البيانات`);
        });

        // Ensure hidden input matches rendered cells on initialization
        syncHidden();
    }

    // ── Table Display Helpers ─────────────────────────────────────────────

    /**
     * Parse a markdown pipe-table string into an array of row objects keyed by columns.
     */
    parseMarkdownTable(markdown, columns) {
        const lines = String(markdown).split('\n').map(l => l.trim()).filter(l => l.includes('|'));
        const nonSep = lines.filter(l => !l.match(/^[\|\s\-:]+$/));
        if (!nonSep.length) return [];
        const headerCells = nonSep[0].split('|').map(c => c.trim()).filter(c => c);
        const cols = (columns && columns.length) ? columns : headerCells;
        return nonSep.slice(1).map(line => {
            const cells = line.split('|').map(c => c.trim()).filter(c => c);
            const row = {};
            cols.forEach((col, i) => { row[col] = cells[i] || ''; });
            return row;
        });
    }

    /**
     * Render a table-type field value (JSON array or markdown pipe-table) as a read-only HTML table.
     */
    renderTableDisplay(field, val) {
        const strVal = String(val || '').trim();
        if (!strVal || strVal === '<span class="text-muted">—</span>') return val || '<span class="text-muted">—</span>';

        let columns = [];
        try { columns = (JSON.parse(field.fieldOptions || '{}').columns) || []; } catch(e) {}
        if (!columns.length) { try { columns = (JSON.parse(field.contentTemplate || '{}').columns) || []; } catch(e) {} }

        let rows = [];
        if (strVal.startsWith('[')) { try { rows = JSON.parse(strVal); } catch(e) {} }
        if (!rows.length && strVal.includes('|')) rows = this.parseMarkdownTable(strVal, columns);

        const esc = v => this.escapeHtml(String(v || ''));

        if (!columns.length) {
            return `<span class="text-muted fst-italic">${esc(strVal.substring(0, 120))}${strVal.length > 120 ? '…' : ''}</span>`;
        }

        let html = `<div class="table-responsive mt-1"><table class="table table-bordered table-sm mb-0">
            <thead class="table-light"><tr>${columns.map(c => `<th class="small fw-semibold">${esc(c)}</th>`).join('')}</tr></thead><tbody>`;
        if (rows.length) {
            rows.forEach(row => {
                html += `<tr>${columns.map(col => `<td class="small">${esc(row[col] || '')}</td>`).join('')}</tr>`;
            });
        } else {
            html += `<tr><td colspan="${columns.length}" class="text-center text-muted small">لا توجد بيانات</td></tr>`;
        }
        html += `</tbody></table></div>`;
        return html;
    }

    // ── Dynamic Fields Activity Card Builder ────────────────────────────
    renderDynamicFieldCards(parentField, savedVal) {
        const esc = (v) => this.escapeHtml(String(v || ''));
        const id = `field-${parentField.fieldId}`;
        const dynFields = parentField.dynamicFields;

        // Parse saved instances: array of { dfId: value, ... } objects
        let instances = [];
        if (savedVal) {
            try { instances = JSON.parse(savedVal); } catch(e) {}
        }
        if (!Array.isArray(instances) || instances.length === 0) instances = [{}];

        let html = `<div class="field-wrapper dynamic-cards-wrapper" data-field-id="${parentField.fieldId}">
            <label class="field-label">
                ${esc(parentField.displayName)}
                ${parentField.isRequired ? '<span class="required-indicator">*</span>' : ''}
            </label>
            ${parentField.helpText ? `<p class="field-help">${esc(parentField.helpText)}</p>` : ''}
            <div id="${id}-cards" class="dynamic-cards-container" data-field-id="${parentField.fieldId}">`;

        instances.forEach((inst, idx) => {
            html += this.renderSingleDynamicCard(parentField, dynFields, inst, idx);
        });

        html += `</div>
            <button type="button" class="btn btn-outline-success mt-2 dynamic-card-add" data-field-id="${parentField.fieldId}">
                <i class="fas fa-plus me-1"></i>إضافة إجراء جديد
            </button>
            <input type="hidden" id="${id}" class="field-input" data-field-id="${parentField.fieldId}"
                value="${esc(JSON.stringify(instances))}">
            <div class="validation-feedback" id="vf-${parentField.fieldId}"></div>
        </div>`;

        setTimeout(() => this.wireDynamicCardEvents(parentField.fieldId, dynFields), 50);
        return html;
    }

    renderSingleDynamicCard(parentField, dynFields, instanceData, index) {
        const esc = (v) => this.escapeHtml(String(v || ''));
        // Use first text field value as card title, or default
        // Support both dfId and displayName as keys (backward compat)
        const firstTextField = dynFields.find(df => df.fieldType === 1 || df.fieldType === 2);
        const cardTitle = (firstTextField && (instanceData[firstTextField.displayName] || instanceData[firstTextField.fieldId]))
            ? (instanceData[firstTextField.displayName] || instanceData[firstTextField.fieldId])
            : `إجراء ${index + 1}`;

        let html = `<div class="card mb-3 dynamic-card" data-card-index="${index}">
            <div class="card-header d-flex justify-content-between align-items-center py-2"
                 style="cursor:pointer" data-bs-toggle="collapse"
                 data-bs-target="#dyncard-${parentField.fieldId}-${index}">
                <span class="dynamic-card-title fw-bold">
                    <i class="fas fa-chevron-down me-2 collapse-icon"></i>
                    <span class="badge bg-primary me-2">${index + 1}</span>
                    <span class="card-title-text">${esc(cardTitle)}</span>
                </span>
                <button type="button" class="btn btn-sm btn-outline-danger dynamic-card-remove" title="حذف الإجراء">
                    <i class="fas fa-trash-alt"></i>
                </button>
            </div>
            <div id="dyncard-${parentField.fieldId}-${index}" class="collapse show">
                <div class="card-body">`;

        dynFields.forEach(df => {
            // Support both displayName keys (new) and dfId/fieldCode keys (legacy)
            const val = instanceData[df.displayName] || instanceData[df.fieldId] || instanceData[df.fieldCode] || '';
            const subId = `dyn-${parentField.fieldId}-${index}-${df.fieldId}`;
            const reqMark = df.isRequired ? '<span class="required-indicator">*</span>' : '';

            html += `<div class="mb-3 dynamic-subfield" data-df-id="${df.fieldId}">
                <label class="form-label fw-semibold" for="${subId}">
                    ${esc(df.displayName)}${reqMark}
                </label>`;

            if (df.helpText) {
                html += `<small class="text-muted d-block mb-1">${esc(df.helpText)}</small>`;
            }

            // Render sub-field input based on type
            const isMermaidField = df.fieldCode === 'WORKFLOW_DIAGRAM';
            switch (df.fieldType) {
                case 2: // Textarea
                    html += `<textarea id="${subId}" class="form-control dynamic-sub-input${isMermaidField ? ' mermaid-source' : ''}"
                        data-df-id="${df.fieldId}" rows="${isMermaidField ? 6 : 3}"
                        placeholder="${esc(df.placeholderText || '')}">${esc(val)}</textarea>`;
                    if (isMermaidField) {
                        html += `<div id="${subId}-preview" class="mermaid-live-preview border rounded p-2 mt-2 text-center" style="min-height:40px;background:#fafafa"></div>`;
                    }
                    break;
                case 7: { // List
                    let items = [];
                    try { items = JSON.parse(val); } catch(e) {
                        if (val) items = String(val).split('\n').filter(s => s.trim());
                    }
                    if (items.length === 0) items = [''];
                    html += `<div class="sub-list-container" data-df-id="${df.fieldId}">`;
                    items.forEach((item, i) => {
                        html += `<div class="d-flex align-items-center mb-1 sub-list-row">
                            <span class="badge bg-secondary me-1">${i+1}</span>
                            <input type="text" class="form-control form-control-sm sub-list-item" value="${esc(item)}">
                            <button type="button" class="btn btn-sm btn-outline-danger ms-1 sub-list-remove"><i class="fas fa-times"></i></button>
                        </div>`;
                    });
                    html += `<button type="button" class="btn btn-sm btn-outline-primary mt-1 sub-list-add">
                        <i class="fas fa-plus me-1"></i>إضافة</button>`;
                    html += `<input type="hidden" id="${subId}" class="dynamic-sub-input" data-df-id="${df.fieldId}" value="${esc(JSON.stringify(items))}">`;
                    html += `</div>`;
                    break;
                }
                case 8: case 9: case 10: { // StructuredList / MessageStructure / TermsStructure
                    let cols = [];
                    try { cols = JSON.parse(df.fieldOptions || '{}').columns || []; } catch(e) {}
                    if (cols.length === 0) {
                        html += `<textarea id="${subId}" class="form-control dynamic-sub-input"
                            data-df-id="${df.fieldId}" rows="3">${esc(val)}</textarea>`;
                    } else {
                        let rows = [];
                        try { rows = JSON.parse(val); } catch(e) {}
                        if (!Array.isArray(rows) || rows.length === 0) rows = [{}];
                        html += `<div class="sub-table-container" data-df-id="${df.fieldId}">
                            <div class="table-responsive"><table class="table table-bordered table-sm">
                            <thead class="table-light"><tr><th style="width:30px">#</th>`;
                        cols.forEach(c => { html += `<th>${esc(c)}</th>`; });
                        html += `<th style="width:40px"></th></tr></thead><tbody>`;
                        rows.forEach((row, ri) => {
                            html += `<tr><td class="text-center sub-tbl-num">${ri+1}</td>`;
                            cols.forEach(c => {
                                html += `<td><input type="text" class="form-control form-control-sm sub-tbl-cell"
                                    data-col="${esc(c)}" value="${esc(row[c]||'')}"></td>`;
                            });
                            html += `<td class="text-center"><button type="button" class="btn btn-sm btn-outline-danger sub-tbl-remove"><i class="fas fa-times"></i></button></td></tr>`;
                        });
                        html += `</tbody></table></div>
                            <button type="button" class="btn btn-sm btn-outline-primary mt-1 sub-tbl-add" data-cols='${esc(JSON.stringify(cols))}'>
                                <i class="fas fa-plus me-1"></i>إضافة صف</button>`;
                        html += `<input type="hidden" id="${subId}" class="dynamic-sub-input" data-df-id="${df.fieldId}" value="${esc(JSON.stringify(rows))}">`;
                        html += `</div>`;
                    }
                    break;
                }
                default: // Text (1) and others
                    html += `<input type="text" id="${subId}" class="form-control dynamic-sub-input"
                        data-df-id="${df.fieldId}" value="${esc(val)}"
                        placeholder="${esc(df.placeholderText || '')}">`;
            }
            html += `</div>`;
        });

        html += `</div></div></div>`;
        return html;
    }

    wireDynamicCardEvents(parentFieldId, dynFields) {
        const container = $(`#field-${parentFieldId}-cards`);
        if (!container.length) return;

        const self = this;

        // Build dfId → displayName lookup
        const dfNameMap = {};
        dynFields.forEach(df => { dfNameMap[df.fieldId] = df.displayName; });

        const syncAllCards = () => {
            const instances = [];
            container.find('.dynamic-card').each((_, card) => {
                const inst = {};
                $(card).find('.dynamic-sub-input').each((_, inp) => {
                    const dfId = $(inp).data('df-id');
                    // Use display name as key so JSON is self-describing for document generation
                    const key = dfNameMap[dfId] || dfId;
                    inst[key] = $(inp).val();
                });
                instances.push(inst);
            });
            $(`#field-${parentFieldId}`).val(JSON.stringify(instances));
            // Update card numbers & titles
            container.find('.dynamic-card').each((i, card) => {
                $(card).attr('data-card-index', i);
                $(card).find('.badge.bg-primary').text(i + 1);
                // Update title from first text field
                const firstTextField = dynFields.find(df => df.fieldType === 1 || df.fieldType === 2);
                if (firstTextField) {
                    const titleInput = $(card).find(`.dynamic-sub-input[data-df-id="${firstTextField.fieldId}"]`);
                    if (titleInput.length && titleInput.val()) {
                        $(card).find('.card-title-text').text(titleInput.val());
                    } else {
                        $(card).find('.card-title-text').text(`إجراء ${i + 1}`);
                    }
                }
            });
        };

        // Add new card
        container.parent().off('click', '.dynamic-card-add').on('click', '.dynamic-card-add', () => {
            const idx = container.find('.dynamic-card').length;
            const cardHtml = self.renderSingleDynamicCard({ fieldId: parentFieldId }, dynFields, {}, idx);
            container.append(cardHtml);
            self.wireSubFieldEvents(container, syncAllCards, dynFields);
            syncAllCards();
        });

        // Remove card
        container.off('click', '.dynamic-card-remove').on('click', '.dynamic-card-remove', function(e) {
            e.stopPropagation();
            if (container.find('.dynamic-card').length > 1) {
                $(this).closest('.dynamic-card').remove();
                syncAllCards();
            }
        });

        // Wire sub-field change events
        this.wireSubFieldEvents(container, syncAllCards, dynFields);
    }

    wireSubFieldEvents(container, syncAllCards, dynFields) {
        // Text/textarea inputs
        container.off('input', '.dynamic-sub-input').on('input', '.dynamic-sub-input', function() {
            syncAllCards();
            // Live Mermaid preview for workflow diagram fields
            if ($(this).hasClass('mermaid-source')) {
                const previewDiv = $(`#${$(this).attr('id')}-preview`);
                const code = $(this).val().trim();
                if (previewDiv.length && code && typeof mermaid !== 'undefined') {
                    const id = `mermaid-live-${Date.now()}`;
                    try {
                        mermaid.render(id, code).then(({ svg }) => {
                            previewDiv.html(svg);
                        }).catch(() => {
                            previewDiv.html('<small class="text-muted">جارٍ كتابة المخطط...</small>');
                        });
                    } catch(e) {
                        previewDiv.html('<small class="text-muted">جارٍ كتابة المخطط...</small>');
                    }
                } else if (previewDiv.length) {
                    previewDiv.html('');
                }
            }
        });

        // Sub-list add/remove
        container.off('click', '.sub-list-add').on('click', '.sub-list-add', function() {
            const listContainer = $(this).closest('.sub-list-container');
            const count = listContainer.find('.sub-list-row').length;
            const row = $(`<div class="d-flex align-items-center mb-1 sub-list-row">
                <span class="badge bg-secondary me-1">${count+1}</span>
                <input type="text" class="form-control form-control-sm sub-list-item" value="">
                <button type="button" class="btn btn-sm btn-outline-danger ms-1 sub-list-remove"><i class="fas fa-times"></i></button>
            </div>`);
            $(this).before(row);
            // Sync list hidden
            const items = [];
            listContainer.find('.sub-list-item').each((_, el) => items.push($(el).val()));
            listContainer.find('.dynamic-sub-input[type="hidden"]').val(JSON.stringify(items));
            syncAllCards();
        });

        container.off('click', '.sub-list-remove').on('click', '.sub-list-remove', function() {
            const listContainer = $(this).closest('.sub-list-container');
            if (listContainer.find('.sub-list-row').length > 1) {
                $(this).closest('.sub-list-row').remove();
                const items = [];
                listContainer.find('.sub-list-item').each((_, el) => items.push($(el).val()));
                listContainer.find('.dynamic-sub-input[type="hidden"]').val(JSON.stringify(items));
                listContainer.find('.badge.bg-secondary').each((i, el) => $(el).text(i+1));
                syncAllCards();
            }
        });

        container.off('input', '.sub-list-item').on('input', '.sub-list-item', function() {
            const listContainer = $(this).closest('.sub-list-container');
            const items = [];
            listContainer.find('.sub-list-item').each((_, el) => items.push($(el).val()));
            listContainer.find('.dynamic-sub-input[type="hidden"]').val(JSON.stringify(items));
            syncAllCards();
        });

        // Sub-table add/remove
        container.off('click', '.sub-tbl-add').on('click', '.sub-tbl-add', function() {
            const tblContainer = $(this).closest('.sub-table-container');
            let cols = [];
            try { cols = JSON.parse($(this).attr('data-cols') || '[]'); } catch(e) {}
            const count = tblContainer.find('tbody tr').length;
            let tr = `<tr><td class="text-center sub-tbl-num">${count+1}</td>`;
            cols.forEach(c => {
                tr += `<td><input type="text" class="form-control form-control-sm sub-tbl-cell"
                    data-col="${c}" value=""></td>`;
            });
            tr += `<td class="text-center"><button type="button" class="btn btn-sm btn-outline-danger sub-tbl-remove"><i class="fas fa-times"></i></button></td></tr>`;
            tblContainer.find('tbody').append(tr);
            // Sync
            const rows = [];
            tblContainer.find('tbody tr').each((_, row) => {
                const r = {};
                $(row).find('.sub-tbl-cell').each((_, inp) => { r[$(inp).data('col')] = $(inp).val(); });
                rows.push(r);
            });
            tblContainer.find('.dynamic-sub-input[type="hidden"]').val(JSON.stringify(rows));
            syncAllCards();
        });

        container.off('click', '.sub-tbl-remove').on('click', '.sub-tbl-remove', function() {
            const tblContainer = $(this).closest('.sub-table-container');
            if (tblContainer.find('tbody tr').length > 1) {
                $(this).closest('tr').remove();
                const rows = [];
                tblContainer.find('tbody tr').each((_, row) => {
                    const r = {};
                    $(row).find('.sub-tbl-cell').each((_, inp) => { r[$(inp).data('col')] = $(inp).val(); });
                    rows.push(r);
                });
                tblContainer.find('.dynamic-sub-input[type="hidden"]').val(JSON.stringify(rows));
                tblContainer.find('.sub-tbl-num').each((i, el) => $(el).text(i+1));
                syncAllCards();
            }
        });

        container.off('input', '.sub-tbl-cell').on('input', '.sub-tbl-cell', function() {
            const tblContainer = $(this).closest('.sub-table-container');
            const rows = [];
            tblContainer.find('tbody tr').each((_, row) => {
                const r = {};
                $(row).find('.sub-tbl-cell').each((_, inp) => { r[$(inp).data('col')] = $(inp).val(); });
                rows.push(r);
            });
            tblContainer.find('.dynamic-sub-input[type="hidden"]').val(JSON.stringify(rows));
            syncAllCards();
        });
    }

    /**
     * Wire real-time validation for a field based on its ValidationRules JSON.
     */
    wireFieldValidation(field) {
        let rules = {};
        try { rules = JSON.parse(field.validationRules || '{}'); } catch(e) {}

        const input = $(`#field-${field.fieldId}`);
        if (!input.length) return;

        const updateCount = () => {
            const len = input.val().length;
            const maxLen = field.maxLength || 0;
            $(`#cc-${field.fieldId}`).text(len + (maxLen ? ` / ${maxLen}` : '') + ' حرف');
        };

        const validate = () => {
            const val = input.val();
            const len = val.length;
            const fb = $(`#vf-${field.fieldId}`);
            fb.removeClass('valid warning error').text('');

            if (field.isRequired && !val.trim()) {
                fb.addClass('error').text('هذا الحقل مطلوب');
                return;
            }
            if (rules.minLength && len < rules.minLength) {
                fb.addClass('warning').text(`الحد الأدنى ${rules.minLength} حرف — لديك ${len}`);
                return;
            }
            if (rules.maxLength && len > rules.maxLength) {
                fb.addClass('error').text(`تجاوزت الحد الأقصى (${rules.maxLength} حرف)`);
                return;
            }
            if (len > 0) fb.addClass('valid').text('✓');
        };

        input.on('input', () => { validate(); updateCount(); });
        input.on('blur', () => { if (field.isRequired) validate(); });
        updateCount();
    }

    /**
     * Collect all field values from the current form and submit the section.
     */
    async submitSection(sectionId) {
        const form = $(`.section-fields-form[data-section-id="${sectionId}"]`);
        const fieldValues = {};
        let hasError = false;

        form.find('.field-input').each((_, el) => {
            const $el = $(el);
            const fieldId = $el.data('field-id');
            if (!fieldId) return;
            let value;
            if ($el.is('[type=checkbox]') && !$el.closest('.field-options-group').length) {
                value = $el.is(':checked') ? 'true' : 'false';
            } else if ($el.is('[type=checkbox], [type=radio]')) {
                if (!$el.is(':checked')) return; // skip unchecked options
                value = $el.val();
            } else {
                value = $el.val() || '';
            }
            fieldValues[fieldId] = value;
        });

        if (hasError) return;

        // Cache locally
        this.sectionFieldValues[sectionId] = fieldValues;

        // Show loading state on submit button only
        const btn = form.siblings('.section-form-actions').find('.section-submit-btn');
        btn.prop('disabled', true).html('<i class="fas fa-spinner fa-spin me-1"></i>جاري الحفظ...');

        try {
            const updatedState = await this.api('POST',
                `/api/chat/document-sessions/${this.currentSessionId}/sections/${sectionId}/submit`,
                fieldValues);
            if (!updatedState) throw new Error('No state returned');
            // Suppress renderWizard's auto-navigation — we handle it manually below
            this._suppressNextSectionNav = true;
            this.renderWizard(updatedState);
            this.refreshSectionSummaryCard(sectionId);

            // Advance to next section
            if (updatedState.currentSectionIndex < updatedState.sections.length) {
                const next = updatedState.sections[updatedState.currentSectionIndex];
                const nextFields = await this.api('GET',
                    `/api/chat/document-sessions/${this.currentSessionId}/sections/${next.sectionId}/fields`);
                if (nextFields) {
                    this.currentSectionFields = nextFields;
                    this.sectionFieldsCache[nextFields.sectionId] = nextFields.fields;
                    nextFields.status === 'complete'
                        ? this.renderSectionReadonly(nextFields)
                        : this.renderSectionForm(nextFields);
                    this.refreshSectionSummaryCard(nextFields.sectionId);
                }
            } else {
                // All sections done — show review
                this.renderReviewScreen();
            }
        } catch (e) {
            console.error('Error submitting section:', e);
            this.showError('حدث خطأ في حفظ القسم');
            btn.prop('disabled', false).html('<i class="fas fa-arrow-left me-1"></i>القسم التالي');

        }
    }

    /**
     * Render a completed section in read-only mode.
     */
    renderSectionReadonly(sectionFields) {
        $('#processEditor').hide();
        $('#ucEditor').hide();
        $('#inputTabPanel').show();

        // USE_CASES in readonly mode: show the UC editor (it handles its own state)
        if ((sectionFields.sectionCode ?? '').toUpperCase() === 'USE_CASES') {
            this._renderUseCasesSection(sectionFields);
            return;
        }
        const panel = $('#inputTabPanel');
        let html = `<div class="section-form-header">
            <h4 class="section-form-title">${this.escapeHtml(sectionFields.sectionName)}</h4>
            <div class="section-form-actions">
                <button class="btn btn-sm btn-outline-secondary" onclick="documentApp.editSectionAll(${sectionFields.sectionId})">
                    <i class="fas fa-edit me-1"></i>تعديل القسم كاملاً
                </button>
            </div>
        </div>`;

        sectionFields.fields.forEach(field => {
            const rawVal = field.currentValue || '';
            const aiVal = field.aiEnhancedValue;
            const displayVal = aiVal || rawVal || '<span class="text-muted">—</span>';
            const aiBadge = aiVal ? '<span class="field-summary-ai-badge">AI ✓</span>' : '';
            const processingBadge = (field.aiProcessingStatus === 1) ?
                '<span class="field-summary-ai-badge" style="background:#fff3cd;color:#664d03;">⏳ معالجة...</span>' : '';

            // Parse contradictions. Tolerate both PascalCase (legacy rows persisted before
            // the camelCase fix) and camelCase keys, then drop items with empty content so
            // the panel never shows blank bullets.
            let contradictions = [];
            if (field.aiContradictions) {
                try { contradictions = JSON.parse(field.aiContradictions); } catch(e) {}
            }
            contradictions = (contradictions || []).map(c => ({
                conflictingField: c?.conflictingField ?? c?.ConflictingField ?? '',
                description:      c?.description      ?? c?.Description      ?? '',
                severity:         c?.severity         ?? c?.Severity         ?? 'medium'
            })).filter(c =>
                (c.conflictingField || '').trim() !== '' || (c.description || '').trim() !== ''
            );
            const hasCont = contradictions.length > 0;
            const contBadge = hasCont
                ? `<span class="field-summary-ai-badge" style="background:#dc3545;cursor:pointer;"
                     title="انقر لعرض التناقضات" onclick="documentApp.toggleContradictions(${field.generatedFieldId})">
                     ⚠ ${contradictions.length}</span>`
                : '';

            let contPanel = '';
            if (hasCont) {
                const items = contradictions.map(c => {
                    const sev = c.severity === 'high' ? '#dc3545' : c.severity === 'medium' ? '#fd7e14' : '#6c757d';
                    return `<li style="color:${sev}"><b>${this.escapeHtml(c.conflictingField || '')}:</b> ${this.escapeHtml(c.description || '')}</li>`;
                }).join('');
                contPanel = `<div id="cont-panel-${field.generatedFieldId}"
                    class="field-contradictions-panel" style="display:none;background:#fff3f3;border:1px solid #dc3545;border-radius:4px;padding:6px 10px;margin-top:4px;font-size:0.82em;">
                    <b>تناقضات محتملة:</b><ul class="mb-0 ps-3">${items}</ul></div>`;
            }

            // Render value per type:
            //   - typed tables (8/9/10) go through renderTableDisplay (handles JSON rows + md pipe-tables)
            //   - anything else gets GFM markdown rendering so ## headings, **bold**, lists, and
            //     pipe tables the AI returned show as real HTML instead of raw text.
            let renderedVal;
            const emptyPlaceholder = '<span class="text-muted">—</span>';
            if (displayVal === emptyPlaceholder || displayVal === '') {
                renderedVal = emptyPlaceholder;
            } else if ([8, 9, 10].includes(field.fieldType)) {
                renderedVal = this.renderTableDisplay(field, displayVal);
            } else {
                renderedVal = `<div class="md-body">${this.renderMarkdownSafe(displayVal)}</div>`;
            }

            html += `<div class="field-summary-card" data-field-id="${field.fieldId}">
                <div class="field-summary-body">
                    <div class="field-summary-label">${this.escapeHtml(field.displayName)}</div>
                    <div class="field-summary-value">${renderedVal}${aiBadge}${processingBadge}${contBadge}</div>
                    ${contPanel}
                </div>
                <div class="d-flex gap-1">
                    <button class="btn btn-sm btn-outline-secondary field-regen-btn"
                            data-regen-id="${field.generatedFieldId}"
                            title="إعادة توليد بالذكاء الاصطناعي"
                            onclick="documentApp.promptRegenerateField(${field.generatedFieldId})">
                        <i class="fas fa-redo"></i>
                    </button>
                    <button class="btn btn-sm btn-outline-primary field-edit-btn"
                            onclick="documentApp.editField(${field.generatedFieldId}, ${field.fieldId})">
                        <i class="fas fa-pen"></i>
                    </button>
                </div>
            </div>`;
        });

        panel.html(html);
    }

    /**
     * Switch a single field from read-only to an inline edit input.
     * T039: warn user before clearing dynamic children of a parent field.
     */
    editField(generatedFieldId, fieldId) {
        if (!this.currentSectionFields) return;
        const field = this.currentSectionFields.fields.find(f => f.fieldId === fieldId);
        if (!field) return;

        if (field.includeDynamicFields && field.currentValue) {
            if (!confirm('تعديل هذا الحقل سيؤدي إلى مسح الحقول الديناميكية المرتبطة به. هل تريد المتابعة؟')) {
                return;
            }
        }

        const card = $(`.field-summary-card[data-field-id="${fieldId}"]`);

        // Prefer an AI-enhanced JSON/table value over a blank currentValue.
        let currentVal;
        if ([8, 9, 10].includes(field.fieldType)) {
            let hasRealData = false;
            if (field.currentValue) {
                try {
                    const arr = JSON.parse(field.currentValue);
                    hasRealData = Array.isArray(arr) && arr.length > 0 &&
                        arr.some(r => Object.values(r).some(v => String(v).trim()));
                } catch (e) { hasRealData = String(field.currentValue).includes('|'); }
            }
            currentVal = hasRealData ? field.currentValue : (field.aiEnhancedValue || field.currentValue || '');
        } else {
            currentVal = field.currentValue || field.aiEnhancedValue || '';
        }

        // Dynamic cards have a dedicated renderer that builds the card UI + hidden .field-input
        const inputHtml = (field.includeDynamicFields && field.dynamicFields?.length > 0)
            ? this.renderDynamicFieldCards(field, currentVal)
            : this.renderInputControl(field, currentVal);

        card.find('.field-summary-body').html(`
            ${inputHtml}
            <div class="mt-2 d-flex gap-2">
                <button class="btn btn-sm btn-primary" onclick="documentApp.saveFieldEdit(${generatedFieldId}, ${fieldId})">
                    <i class="fas fa-save me-1"></i>حفظ
                </button>
                <button class="btn btn-sm btn-secondary" onclick="documentApp.cancelFieldEdit()">إلغاء</button>
            </div>
        `);
        card.find('.field-edit-btn').hide();
    }

    async saveFieldEdit(generatedFieldId, fieldId) {
        if (!generatedFieldId || generatedFieldId === 0) {
            this.showError('لا يمكن الحفظ: هذا الحقل لم يُحفظ في قاعدة البيانات بعد. قم بتقديم القسم أولاً.');
            return;
        }
        const field = this.currentSectionFields?.fields.find(f => f.fieldId === fieldId);
        if (!field) { this.showError('لم يتم العثور على الحقل'); return; }

        const card = document.querySelector(`.field-summary-card[data-field-id="${fieldId}"]`);
        if (!card) { this.showError('حدث خطأ غير متوقع'); return; }

        const newValue = this.collectFieldValue(field, card);

        try {
            await this.api('PUT',
                `/api/chat/document-sessions/${this.currentSessionId}/fields/${generatedFieldId}`,
                { value: newValue });
            field.currentValue = newValue;
            field.aiEnhancedValue = null;
            field.aiProcessingStatus = 0;
            this.renderSectionReadonly(this.currentSectionFields);
            this.showSuccess('تم حفظ التعديل بنجاح');
        } catch (e) {
            console.error('Error saving field edit:', e);
            this.showError('حدث خطأ في حفظ التعديل');
        }
    }

    cancelFieldEdit() {
        if (this.currentSectionFields) {
            this.renderSectionReadonly(this.currentSectionFields);
        }
    }

    showSuccess(message) {
        this.showToast(message, 'success');
    }

    showToast(message, type = 'info') {
        const color = type === 'danger' ? '#dc3545' : type === 'success' ? '#198754' : '#0d6efd';
        const el = $(`<div class="error-message" style="background:${color}">`
            + `<i class="fas fa-info-circle"></i><span>${message}</span></div>`);
        $('body').append(el);
        setTimeout(() => el.fadeOut(() => el.remove()), 4000);
    }

    toggleContradictions(generatedFieldId) {
        $(`#cont-panel-${generatedFieldId}`).toggle();
    }

    promptRegenerateField(generatedFieldId) {
        const note = prompt('ملاحظة للمحلل (اختياري):\nأضف توجيهاً للذكاء الاصطناعي لتحسين هذا الحقل، أو اضغط موافق بدون نص:');
        if (note === null) return; // user cancelled
        // RegenerateField not yet available via REST — show info
        this.showToast('إعادة التوليد متاحة في الإصدار القادم', 'info');
        Promise.resolve().catch(e => {
                console.error('RegenerateField error:', e);
                this.showToast('حدث خطأ في إعادة التوليد', 'danger');
            });
    }

    editSectionAll(sectionId) {
        if (this.currentSectionFields) {
            this.renderSectionForm(this.currentSectionFields);
        }
    }

    // ── Tab switching ──────────────────────────────────────────────────────

    switchTab(tabName) {
        this.activeTab = tabName;

        // Use Bootstrap tab API
        const tabEl = document.querySelector(`#tabBtn${tabName.charAt(0).toUpperCase() + tabName.slice(1)}`);
        if (tabEl) {
            const tab = new bootstrap.Tab(tabEl);
            tab.show();
        }

        // Toggle panels - Bootstrap handles this automatically
        if (tabName === 'input') {
            $('#inputTabPanel').addClass('show active');
            $('#previewTabPanel').removeClass('show active');
            // Restore process editor if it was active before switching away
            if (this._processEditorWasVisible) {
                $('#processEditor').show();
                $('#inputTabPanel').hide();
            }
        } else if (tabName === 'preview') {
            // Track process editor state before hiding
            this._processEditorWasVisible = $('#processEditor').is(':visible');
            $('#processEditor').hide();
            $('#previewTabPanel').addClass('show active');
            $('#inputTabPanel').removeClass('show active');
            // Reset badge
            this.previewNewCount = 0;
            this.updatePreviewBadge();
            // Fetch latest preview
            this.renderPreviewTab();
        }
    }

    updatePreviewBadge() {
        const badge = $('#previewBadge');
        if (this.previewNewCount > 0) {
            badge.text(this.previewNewCount).show();
        } else {
            badge.hide();
        }
    }

    async renderPreviewTab() {
        try {
            const preview = await this.api('GET',
                `/api/chat/document-sessions/${this.currentSessionId}/preview`);
            if (preview) this.renderPreviewContent(preview.content);
        } catch (e) {
            console.error('Error fetching preview:', e);
        }
    }

    /**
     * Render preview markdown to HTML with processing placeholders.
     * T038: for large documents (many sections), wire collapsible h2 section headers.
     */
    renderPreviewContent(markdownContent) {
        const html = this.markdownToHtml(markdownContent);
        const container = $('#previewDocumentContent');
        container.html(html);

        // Render Mermaid diagrams: find code blocks with mermaid content
        this.renderMermaidDiagrams(container);

        // T038: make h2 headings collapsible when there are 5+ sections
        const headings = container.find('h2');
        if (headings.length >= 5) {
            headings.each(function () {
                const $h2 = $(this).addClass('preview-section-heading');
                // Wrap following siblings until next h2 in a collapsible div
                const $body = $('<div class="preview-section-body"></div>');
                $h2.nextUntil('h2').wrapAll($body);
                // Click to toggle
                $h2.on('click', function () {
                    const $b = $(this).next('.preview-section-body');
                    const isCollapsed = $b.hasClass('collapsed');
                    $b.css('max-height', isCollapsed ? $b[0].scrollHeight + 'px' : '0');
                    $(this).toggleClass('collapsed', !isCollapsed);
                    $b.toggleClass('collapsed', !isCollapsed);
                });
            });
        }

        // Render Mermaid diagrams: find code blocks with mermaid content
        this.renderMermaidDiagrams(container);
    }

    renderMermaidDiagrams(container) {
        if (typeof mermaid === 'undefined') return;

        // Find code blocks that look like Mermaid syntax (flowchart, graph, sequenceDiagram, etc.)
        container.find('pre code, code').each(function (i) {
            const code = $(this).text().trim();
            if (/^(flowchart|graph|sequenceDiagram|classDiagram|stateDiagram|gantt|pie|journey)\s/i.test(code)) {
                const id = `mermaid-diagram-${Date.now()}-${i}`;
                const $div = $(`<div class="mermaid-container text-center my-3"></div>`);
                $(this).closest('pre').length ? $(this).closest('pre').replaceWith($div) : $(this).replaceWith($div);
                try {
                    mermaid.render(id, code).then(({ svg }) => {
                        $div.html(svg);
                    }).catch(() => {
                        $div.html(`<pre class="text-muted border rounded p-2">${code}</pre>`);
                    });
                } catch (e) {
                    $div.html(`<pre class="text-muted border rounded p-2">${code}</pre>`);
                }
            }
        });

        // Also find plain text blocks that start with flowchart/graph (not in code blocks)
        container.find('p').each(function (i) {
            const text = $(this).text().trim();
            if (/^(flowchart|graph)\s+(TD|TB|BT|RL|LR)\b/i.test(text)) {
                const id = `mermaid-inline-${Date.now()}-${i}`;
                const $div = $(`<div class="mermaid-container text-center my-3"></div>`);
                $(this).replaceWith($div);
                try {
                    mermaid.render(id, text).then(({ svg }) => {
                        $div.html(svg);
                    }).catch(() => {
                        $div.html(`<pre class="text-muted border rounded p-2">${text}</pre>`);
                    });
                } catch (e) {
                    $div.html(`<pre class="text-muted border rounded p-2">${text}</pre>`);
                }
            }
        });
    }

    // ── Review & Finalize Screen (US6) ────────────────────────────────────

    async renderReviewScreen() {
        // Flip view state: tabs/content out, review in. Render HTML FIRST so content exists
        // even if the async fetches below fail — the user always sees the download button.
        const $review = $('#reviewScreen');
        $review.html(`
            <div class="d-flex justify-content-between align-items-center mb-4 flex-wrap gap-2">
                <h4 class="mb-0"><i class="fas fa-clipboard-check me-2 text-primary"></i>التحليل و المراجعة</h4>
                <div class="d-flex gap-2">
                    <button class="btn btn-outline-secondary" onclick="documentApp.backToEditing()">
                        <i class="fas fa-arrow-right me-1"></i>العودة للتحرير
                    </button>
                    <button class="btn btn-success btn-lg" id="finalizeBtn" onclick="documentApp.finalizeDocument()">
                        <i class="fas fa-file-word me-2"></i>تنزيل الوثيقة
                    </button>
                </div>
            </div>
            <div id="smartReviewPanel" class="mb-4 p-3 border rounded-3" style="background: linear-gradient(135deg, #eef4ff 0%, #f8fafd 100%);">
                <div class="d-flex justify-content-between align-items-center flex-wrap gap-2">
                    <div>
                        <div class="fw-bold mb-1"><i class="fas fa-magic me-2 text-primary"></i>المراجعة الذكية</div>
                        <div class="text-muted small">
                            تشغيل وكلاء الذكاء الاصطناعي على حالات الاستخدام التي لم تُعالَج بعد لإثراء بياناتها قبل التنزيل.
                        </div>
                    </div>
                    <button class="btn btn-primary" id="smartReviewBtn" onclick="documentApp.startSmartReview()">
                        <i class="fas fa-bolt me-1"></i>بدء المراجعة الذكية
                    </button>
                </div>
                <div id="smartReviewProgressWrap" class="mt-3 d-none">
                    <div class="progress" style="height: 22px;">
                        <div id="smartReviewBar" class="progress-bar progress-bar-striped progress-bar-animated bg-primary"
                             role="progressbar" style="width: 0%;">0%</div>
                    </div>
                    <div id="smartReviewStatus" class="small text-muted mt-2">جارٍ التحضير...</div>
                </div>
            </div>
            <div id="reviewSummaryPanel" class="mb-4 p-3 border rounded-3 bg-light">
                <div class="d-flex align-items-center gap-2 text-muted">
                    <i class="fas fa-spinner fa-spin"></i> جاري تحميل الملخص...
                </div>
            </div>
            <div id="reviewDocumentContent" class="preview-document-content border rounded-3 p-4 bg-white">
                <div class="d-flex align-items-center gap-2 text-muted">
                    <i class="fas fa-spinner fa-spin"></i> جاري تحميل الوثيقة...
                </div>
            </div>
        `);

        $('#wizardTabs').hide();
        $('#wizardTabContent').hide();
        $review.removeClass('d-none').css('display', 'block');

        // Fetch preview + review summary in parallel; fail soft so the download button stays usable.
        const previewP = this.api('GET', `/api/chat/document-sessions/${this.currentSessionId}/preview`)
            .then(p => {
                const md = p?.content || '';
                if (md) {
                    $('#reviewDocumentContent').html(this.markdownToHtml(md));
                } else {
                    $('#reviewDocumentContent').html('<p class="text-muted">لا يوجد محتوى للمعاينة.</p>');
                }
            })
            .catch(err => {
                console.error('Review preview fetch failed:', err);
                $('#reviewDocumentContent').html('<p class="text-warning">تعذّر تحميل المعاينة — يمكنك المتابعة للتنزيل.</p>');
            });

        const summaryP = this.api('GET', `/api/chat/document-sessions/${this.currentSessionId}/review-summary`)
            .then(s => { if (s) this.renderReviewSummary(s); })
            .catch(err => {
                console.error('Review summary fetch failed:', err);
                $('#reviewSummaryPanel').html('<p class="text-warning mb-0">تعذّر تحميل الملخص.</p>');
            });

        await Promise.all([previewP, summaryP]);
    }

    renderReviewSummary(summary) {
        const panel = $('#reviewSummaryPanel');

        // Calculate overall completion percentage
        const totalFields = summary.totalFields || 1;
        const aiProcessed = summary.aiProcessedFields || 0;
        const completionPct = Math.round((summary.aiProcessedFields / totalFields) * 100);

        // Section rows with click-to-navigate (T040)
        const sectionRows = (summary.sections || []).map((s, idx) => {
            const icon = s.status === 'complete' ? 'fa-check-circle text-success' : 'fa-clock text-warning';
            const sectionPct = s.fieldCount > 0 ? Math.round((s.aiProcessedCount || 0) / s.fieldCount * 100) : 0;
            return `
                <div class="review-section-item p-2 mb-2 border rounded bg-white" style="cursor: pointer;" onclick="documentApp.navigateToSectionFromReview(${idx})">
                    <div class="d-flex justify-content-between align-items-center">
                        <div class="d-flex align-items-center gap-2">
                            <i class="fas ${icon}"></i>
                            <span class="fw-semibold">${this.escapeHtml(s.displayName)}</span>
                        </div>
                        <div class="d-flex align-items-center gap-3">
                            <span class="text-muted small">${s.aiProcessedCount || 0} / ${s.fieldCount || 0} حقل</span>
                            <div class="progress" style="width: 100px; height: 8px;">
                                <div class="progress-bar bg-success" role="progressbar" style="width: ${sectionPct}%"></div>
                            </div>
                            <span class="badge ${sectionPct === 100 ? 'bg-success' : 'bg-warning'}">${sectionPct}%</span>
                        </div>
                    </div>
                    <div class="small text-muted mt-1">
                        <i class="fas fa-click me-1"></i>انقر للعودة والتحرير
                    </div>
                </div>
            `;
        }).join('');

        panel.html(`
            <div class="row g-3 mb-3">
                <div class="col-md-3">
                    <div class="p-3 bg-white border rounded text-center">
                        <div class="text-muted small">الأقسام المكتملة</div>
                        <div class="fs-4 fw-bold text-success">${summary.completeSections} / ${summary.totalSections}</div>
                    </div>
                </div>
                <div class="col-md-3">
                    <div class="p-3 bg-white border rounded text-center">
                        <div class="text-muted small">الحقول المعالجة</div>
                        <div class="fs-4 fw-bold text-info">${aiProcessed} / ${totalFields}</div>
                    </div>
                </div>
                <div class="col-md-3">
                    <div class="p-3 bg-white border rounded text-center">
                        <div class="text-muted small">نسبة الإنجاز</div>
                        <div class="fs-4 fw-bold text-primary">${completionPct}%</div>
                    </div>
                </div>
                <div class="col-md-3">
                    <div class="p-3 bg-white border rounded text-center">
                        <div class="text-muted small">عدد الكلمات</div>
                        <div class="fs-4 fw-bold text-secondary">${summary.wordCount || 0}</div>
                    </div>
                </div>
            </div>
            <h6 class="border-bottom pb-2 mb-2">تفاصيل الأقسام</h6>
            ${sectionRows}
        `);

        // Finalize button always enabled — download is available at any stage
        $('#finalizeBtn').prop('disabled', false);
    }

    /**
     * Navigate to a section from the review screen (T040)
     */
    navigateToSectionFromReview(sectionIndex) {
        $('#reviewScreen').hide();
        $('#wizardTabs').show();
        $('#wizardTabContent').show();
        this.switchTab('input');
        this.navigateToSection(sectionIndex);
    }

    backToEditing() {
        $('#reviewScreen').hide().addClass('d-none');
        $('#wizardTabs').show();
        $('#wizardTabContent').show();
        this.switchTab('input');
        // Navigate to last section
        if (this.wizardState) {
            const lastIdx = Math.max(0, this.wizardState.sections.length - 1);
            this.navigateToSection(lastIdx);
        }
    }

    async finalizeDocument() {
        await this.generateDocument();
    }

    // ── T034: Section summary cards ──────────────────────────────────────────

    /**
     * Build a compact summary card HTML for the wizard rail.
     * Shows the first 2-3 fields that have values, truncated to 60 chars.
     */
    renderSummaryCard(sectionId, fields) {
        if (!fields || !fields.length) return '';

        const cached = this.sectionFieldValues[sectionId] || {};

        // Collect fields that have any value, sorted by sortOrder
        const fieldsWithValues = fields
            .filter(f => {
                const v = cached[f.fieldId] || f.aiEnhancedValue || f.currentValue;
                return v != null && String(v).trim().length > 0;
            })
            .sort((a, b) => (a.sortOrder || 0) - (b.sortOrder || 0));

        if (!fieldsWithValues.length) return '';

        const previewCount = Math.min(3, fieldsWithValues.length);
        const remaining = fieldsWithValues.length - previewCount;

        // Quality score
        const totalFields = fields.length;
        const filledFields = fieldsWithValues.length;
        const aiFields = fields.filter(f => f.aiProcessingStatus === 2).length;
        const contFields = fields.filter(f => f.aiContradictions && f.aiContradictions !== '[]').length;
        const fillPct = totalFields > 0 ? Math.round((filledFields / totalFields) * 100) : 0;
        const aiPct  = totalFields > 0 ? Math.round((aiFields  / totalFields) * 100) : 0;
        const scoreColor = fillPct >= 80 ? '#198754' : fillPct >= 50 ? '#fd7e14' : '#dc3545';
        const contWarning = contFields > 0
            ? `<span style="color:#dc3545;font-size:0.75em;"> ⚠ ${contFields} تناقض</span>` : '';

        let html = `<div class="section-summary-card">
            <div style="display:flex;justify-content:space-between;align-items:center;margin-bottom:4px;font-size:0.8em;">
                <span style="color:${scoreColor};font-weight:600;">${fillPct}% مكتمل</span>
                <span style="color:#6c757d;">${aiPct}% AI${contWarning}</span>
            </div>`;
        for (let i = 0; i < previewCount; i++) {
            const f = fieldsWithValues[i];
            const raw = cached[f.fieldId] || f.aiEnhancedValue || f.currentValue || '';
            const str = String(raw);
            let truncated;
            if ([8, 9, 10].includes(f.fieldType)) {
                let cnt = 0;
                if (str.startsWith('[')) { try { cnt = JSON.parse(str).length; } catch(e) {} }
                else if (str.includes('|')) {
                    cnt = Math.max(0, str.split('\n').filter(l => l.trim().startsWith('|') && !l.trim().match(/^[\|\s\-:]+$/)).length - 1);
                }
                truncated = cnt > 0 ? `${cnt} صفوف` : 'جدول';
            } else {
                const plain = this.stripMarkdown(str);
                truncated = plain.length > 60 ? plain.substring(0, 57) + '...' : plain;
            }
            html += `<div class="section-summary-field">
                <span class="section-summary-label">${this.escapeHtml(f.displayName)}:</span>
                <span class="section-summary-value">${this.escapeHtml(truncated)}</span>
            </div>`;
        }
        if (remaining > 0) {
            html += `<div class="section-summary-more">وأيضاً ${remaining} حقول إضافية</div>`;
        }
        html += '</div>';
        return html;
    }

    /**
     * T035: Re-render just the summary card inside an existing section-item in the rail.
     */
    refreshSectionSummaryCard(sectionId) {
        const fields = this.sectionFieldsCache[sectionId];
        if (!fields) return;
        const sectionItem = $(`.section-item[data-section-id="${sectionId}"]`);
        if (!sectionItem.length) return;
        sectionItem.find('.section-summary-card').remove();
        const cardHtml = this.renderSummaryCard(sectionId, fields);
        if (cardHtml) sectionItem.append(cardHtml);
    }

    /**
     * T036: Fetch field data for completed sections that are not yet in sectionFieldsCache.
     * Uses the REST endpoint to avoid interfering with the active SectionFieldsReceived handler.
     */
    async repopulateCompletedSectionsCache() {
        if (!this.wizardState || !this.wizardState.sections || !this.currentSessionId) return;

        const missing = this.wizardState.sections.filter(
            s => s.status === 'complete' && !this.sectionFieldsCache[s.sectionId]
        );
        if (!missing.length) return;

        for (const section of missing) {
            try {
                const resp = await fetch(
                    `/api/chat/document-sessions/${this.currentSessionId}/sections/${section.sectionId}/fields`,
                    { credentials: 'include' }
                );
                if (resp.ok) {
                    const dto = await resp.json();
                    this.sectionFieldsCache[section.sectionId] = dto.fields || [];
                    this.refreshSectionSummaryCard(section.sectionId);
                }
            } catch (e) {
                console.warn('Could not prefetch fields for section', section.sectionId, e);
            }
        }
    }

    markdownToHtml(md) {
        if (typeof marked !== 'undefined') {
            // Replace processing placeholders before parsing
            let processed = md.replace(/<!-- processing:(\d+) -->/g,
                '<span class="preview-processing-placeholder">' +
                '<span class="spinner-border spinner-border-sm"></span>معالجة...</span>');
            return marked.parse(processed);
        }

        // Lightweight fallback renderer
        return md
            .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
            .replace(/<!-- processing:(\d+) -->/g,
                '<span class="preview-processing-placeholder">⏳ معالجة...</span>')
            .replace(/^### (.+)$/gm, '<h3>$1</h3>')
            .replace(/^## (.+)$/gm, '<h2>$1</h2>')
            .replace(/^# (.+)$/gm, '<h1>$1</h1>')
            .replace(/\*\*(.+?)\*\*/g, '<strong>$1</strong>')
            .replace(/^- (.+)$/gm, '<li>$1</li>')
            .replace(/(<li>.*<\/li>)/gs, '<ul>$1</ul>')
            .replace(/\n\n/g, '<br><br>');
    }
}

// Global functions for HTML onclick events
function switchTab(tabName) {
    if (window.documentApp) {
        window.documentApp.switchTab(tabName);
    }
}

function closeModal(modalId) {
    if (window.documentApp) {
        window.documentApp.closeModal(modalId);
    }
}

function submitCurrentField() {
    if (window.documentApp) {
        window.documentApp.submitCurrentField();
    }
}

function skipCurrentField() {
    if (window.documentApp) {
        window.documentApp.skipCurrentField();
    }
}

function generateDocument() {
    if (window.documentApp) {
        window.documentApp.generateDocument();
    }
}

function editDocument() {
    if (window.documentApp) {
        window.documentApp.editDocument();
    }
}

function downloadDocument() {
    if (window.documentApp) {
        window.documentApp.downloadDocument();
    }
}

function saveToBookmarks() {
    if (window.documentApp) {
        window.documentApp.saveToBookmarks();
    }
}

function refreshSections() {
    if (window.documentApp) {
        window.documentApp.loadTemplates();
    }
}

// ─────────────────────────────────────────────────────────────────────────────
// UseCaseEditor — manages the 4-tab Use Case builder UI
// Instantiated once by DocumentGeneratorApp._renderUseCasesSection()
// ─────────────────────────────────────────────────────────────────────────────
class UseCaseEditor {
    constructor(appRef) {
        this._app = appRef;
        this._sessionId = null;
        this._ucList = [];
        this._selectedUcId = null;
        this._currentUc = null;
        this._activeTab = 'main';
    }

    // ── Initialise ─────────────────────────────────────────────────────────────

    async initialize(sessionId) {
        this._sessionId = sessionId;
        await this._loadUcList();
        this._render();
    }

    async _loadUcList() {
        try {
            this._ucList = await this._app.api('GET',
                `/api/uc/${this._sessionId}`);
        } catch (e) {
            console.error('[UCEditor] Failed to load UC list', e);
            this._ucList = [];
        }
    }

    // ── Top-level render ───────────────────────────────────────────────────────

    _render() {
        const container = $('#ucEditor');
        // Preserve nav buttons that were injected by _renderUseCasesSection
        const navActionsHtml = container.find('.uc-nav-actions').prop('outerHTML') || '';

        container.html(`
            <div class="uc-editor-inner d-flex gap-3">
                <div class="uc-list-panel" id="ucListPanel" style="min-width:260px;max-width:280px;">
                    ${this._buildUcListHtml()}
                </div>
                <div class="uc-detail-panel flex-fill" id="ucDetailPanel">
                    ${this._selectedUcId && this._currentUc
                        ? this._buildUcDetailHtml()
                        : this._buildEmptyDetailHtml()}
                </div>
            </div>
            ${navActionsHtml}`);

        this._wireListEvents();
        if (this._selectedUcId && this._currentUc) {
            this._wireDetailEvents();
        }
    }

    // ── UC List panel ──────────────────────────────────────────────────────────

    _buildUcListHtml() {
        const items = this._ucList.map(uc => {
            const isActive = uc.id === this._selectedUcId;
            const badgeRules   = uc.businessRulesCount  > 0 ? `<span class="badge bg-primary ms-1">${uc.businessRulesCount}</span>` : '';
            const badgeFields  = uc.screenFieldsCount   > 0 ? `<span class="badge bg-success ms-1">${uc.screenFieldsCount}</span>` : '';
            const badgeMsgs    = uc.systemMessagesCount > 0 ? `<span class="badge bg-info ms-1">${uc.systemMessagesCount}</span>` : '';
            const typeLabel    = this._ucTypeLabel(uc.ucType);
            return `
                <div class="uc-list-item card mb-2 ${isActive ? 'border-0 border-start border-3 border-primary' : ''}"
                     data-uc-id="${uc.id}" style="cursor:pointer;${isActive ? 'background:rgba(79,70,229,0.05);' : ''}">
                    <div class="card-body p-2">
                        <div class="d-flex justify-content-between align-items-start">
                            <div>
                                <span class="fw-bold text-primary small">${this._app.escapeHtml(uc.ucCode)}</span>
                                <span class="badge bg-secondary ms-1 small">${typeLabel}</span>
                            </div>
                            <button class="btn btn-sm p-0 text-danger uc-delete-btn" data-uc-id="${uc.id}" title="حذف">
                                <i class="fas fa-times"></i>
                            </button>
                        </div>
                        <div class="small mt-1 text-truncate">${this._app.escapeHtml(uc.title || '(بدون عنوان)')}</div>
                        <div class="mt-1">${badgeRules}${badgeFields}${badgeMsgs}</div>
                    </div>
                </div>`;
        }).join('');

        return `
            <div class="uc-list-header d-flex justify-content-between align-items-center mb-2">
                <h6 class="mb-0"><i class="fas fa-list me-1"></i>حالات الاستخدام (${this._ucList.length})</h6>
                <button class="btn btn-sm btn-primary" id="addUcBtn">
                    <i class="fas fa-plus"></i>
                </button>
            </div>
            <div id="ucListItems">
                ${items || '<p class="text-muted small text-center py-3">لا توجد حالات استخدام بعد</p>'}
            </div>`;
    }

    _buildEmptyDetailHtml() {
        return `
            <div class="text-center text-muted py-5">
                <i class="fas fa-mouse-pointer fa-3x mb-3" style="opacity:0.3;"></i>
                <p>اختر حالة استخدام من القائمة أو أضف واحدة جديدة</p>
            </div>`;
    }

    // ── UC Detail panel (4 tabs) ───────────────────────────────────────────────

    _buildUcDetailHtml() {
        const uc = this._currentUc;
        const isActionOnly = (uc.ucType ?? '').toLowerCase() === 'action-only';
        const tabs = [
            { id: 'main',     icon: 'fa-info-circle', label: 'البيانات الأساسية' },
            { id: 'rules',    icon: 'fa-gavel',        label: 'قواعد العمل' },
            ...(!isActionOnly ? [{ id: 'fields', icon: 'fa-desktop', label: 'حقول الشاشة' }] : []),
            { id: 'messages', icon: 'fa-comment',      label: 'رسائل النظام' },
        ];
        const tabBtns = tabs.map(t =>
            `<button class="nav-link ${this._activeTab === t.id ? 'active' : ''}"
                     data-uc-tab="${t.id}" type="button">
                 <i class="fas ${t.icon} me-1"></i>${t.label}
             </button>`).join('');

        return `
            <div class="uc-detail-header d-flex justify-content-between align-items-center mb-2">
                <div>
                    <span class="fw-bold text-primary">${this._app.escapeHtml(uc.ucCode)}</span>
                    <span class="ms-2">${this._app.escapeHtml(uc.title)}</span>
                </div>
                <button class="btn btn-success btn-sm" id="ucGenerateAllBtn">
                    <i class="fas fa-magic me-1"></i>توليد الكل بالذكاء الاصطناعي
                </button>
            </div>
            <ul class="nav nav-tabs mb-3" id="ucTabs">
                ${tabBtns}
            </ul>
            <div id="ucTabContent">
                ${this._buildTabContentHtml()}
            </div>`;
    }

    _buildTabContentHtml() {
        switch (this._activeTab) {
            case 'main':     return this._buildMainDataTab();
            case 'rules':    return this._buildBusinessRulesTab();
            case 'fields':   return this._buildScreenFieldsTab();
            case 'messages': return this._buildSystemMessagesTab();
            default:         return '';
        }
    }

    // Tab 1: Main Data
    _buildMainDataTab() {
        const uc = this._currentUc;
        const typeOptions = ['screen', 'action-only', 'integration'].map(t =>
            `<option value="${t}" ${uc.ucType === t ? 'selected' : ''}>${this._ucTypeLabel(t)}</option>`).join('');
        const hasTitle = (uc.title ?? '').trim().length > 0;
        const hasDesc  = (uc.description ?? '').trim().length > 0;
        const agent1Disabled = (!hasTitle || !hasDesc) ? 'disabled' : '';
        return `
            <div class="uc-tab-main">
                <div class="row g-3">
                    <div class="col-md-8">
                        <label class="form-label">العنوان <span class="text-danger">*</span></label>
                        <input type="text" class="form-control" id="ucTitle" value="${this._app.escapeHtml(uc.title)}">
                    </div>
                    <div class="col-md-4">
                        <label class="form-label">النوع</label>
                        <select class="form-select" id="ucType">${typeOptions}</select>
                    </div>
                    <div class="col-12">
                        <label class="form-label">الدور</label>
                        <textarea class="form-control" id="ucRole" rows="2">${this._app.escapeHtml(uc.role ?? '')}</textarea>
                    </div>
                    <div class="col-12">
                        <label class="form-label">الوصف <span class="text-danger">*</span></label>
                        <textarea class="form-control" id="ucDescription" rows="3">${this._app.escapeHtml(uc.description ?? '')}</textarea>
                    </div>
                    <div class="col-md-6">
                        <label class="form-label">المدخلات</label>
                        <textarea class="form-control" id="ucInputs" rows="2">${this._app.escapeHtml(uc.inputs ?? '')}</textarea>
                    </div>
                    <div class="col-md-6">
                        <label class="form-label">المخرجات</label>
                        <textarea class="form-control" id="ucOutputs" rows="2">${this._app.escapeHtml(uc.outputs ?? '')}</textarea>
                    </div>
                    <div class="col-md-6">
                        <label class="form-label">نقاط التكامل</label>
                        <textarea class="form-control" id="ucIntegrationPoints" rows="2">${this._app.escapeHtml(uc.integrationPoints ?? '')}</textarea>
                    </div>
                    <div class="col-md-6">
                        <label class="form-label">متطلبات التقارير</label>
                        <textarea class="form-control" id="ucReportingRequirements" rows="2">${this._app.escapeHtml(uc.reportingRequirements ?? '')}</textarea>
                    </div>
                    <div class="col-12">
                        <label class="form-label">ملاحظات</label>
                        <textarea class="form-control" id="ucNotes" rows="2">${this._app.escapeHtml(uc.notes ?? '')}</textarea>
                    </div>
                </div>
                <div class="d-flex gap-2 mt-3">
                    <button class="btn btn-primary" id="saveMainDataBtn">
                        <i class="fas fa-save me-1"></i>حفظ
                    </button>
                    <button class="btn btn-outline-success" id="aiAgent1Btn" ${agent1Disabled} title="${agent1Disabled ? 'يجب ملء العنوان والوصف أولاً' : ''}">
                        <i class="fas fa-robot me-1"></i>تحسين بالذكاء الاصطناعي
                    </button>
                </div>
            </div>`;
    }

    // Tab 2: Business Rules
    _buildBusinessRulesTab() {
        const agentReady = (this._currentUc?.title ?? '').trim().length > 0;
        const agentDisabled = agentReady ? '' : 'disabled';
        const agentTitle = agentReady ? '' : 'يجب حفظ البيانات الأساسية أولاً';
        const rules = this._currentUc?.businessRules ?? [];
        const categories = ['validation', 'access', 'completion', 'exception', 'timing'];
        const rows = rules.map((r, i) => `
            <tr>
                <td><input type="text" class="form-control form-control-sm" data-rule-code value="${this._app.escapeHtml(r.ruleCode)}" placeholder="BR-001"></td>
                <td>
                    <select class="form-select form-select-sm" data-rule-category>
                        ${categories.map(c => `<option value="${c}" ${r.category === c ? 'selected' : ''}>${c}</option>`).join('')}
                    </select>
                </td>
                <td><textarea class="form-control form-control-sm" data-rule-text rows="2">${this._app.escapeHtml(r.ruleText)}</textarea></td>
                <td><button class="btn btn-sm btn-outline-danger rule-row-delete"><i class="fas fa-trash"></i></button></td>
            </tr>`).join('');

        return `
            <div class="uc-tab-rules">
                <div class="table-responsive">
                    <table class="table table-sm table-bordered" id="rulesTable">
                        <thead><tr>
                            <th style="width:100px;">الكود</th>
                            <th style="width:130px;">الفئة</th>
                            <th>نص القاعدة</th>
                            <th style="width:50px;"></th>
                        </tr></thead>
                        <tbody id="rulesTableBody">${rows}</tbody>
                    </table>
                </div>
                <div class="d-flex gap-2 mt-2">
                    <button class="btn btn-sm btn-outline-secondary" id="addRuleRowBtn">
                        <i class="fas fa-plus me-1"></i>إضافة قاعدة
                    </button>
                    <button class="btn btn-primary btn-sm" id="saveRulesBtn">
                        <i class="fas fa-save me-1"></i>حفظ
                    </button>
                    <button class="btn btn-outline-success btn-sm" id="aiAgent2Btn" ${agentDisabled} title="${agentTitle}">
                        <i class="fas fa-robot me-1"></i>توليد بالذكاء الاصطناعي
                    </button>
                </div>
            </div>`;
    }

    // Tab 3: Screen Fields
    _buildScreenFieldsTab() {
        const agentReady = (this._currentUc?.title ?? '').trim().length > 0;
        const agentDisabled = agentReady ? '' : 'disabled';
        const agentTitle = agentReady ? '' : 'يجب حفظ البيانات الأساسية أولاً';
        const fields = this._currentUc?.screenFields ?? [];
        const fieldTypes = ['Text','Number','Date','Dropdown','File','Button','Checkbox','RadioButton','TextArea','Label'];
        const rows = fields.map((f, i) => `
            <tr>
                <td><input type="text" class="form-control form-control-sm" data-sf-code value="${this._app.escapeHtml(f.fieldCode)}" placeholder="FLD-001"></td>
                <td><input type="text" class="form-control form-control-sm" data-sf-title value="${this._app.escapeHtml(f.fieldTitle)}"></td>
                <td>
                    <select class="form-select form-select-sm" data-sf-type>
                        ${fieldTypes.map(t => `<option value="${t}" ${f.fieldType === t ? 'selected' : ''}>${t}</option>`).join('')}
                    </select>
                </td>
                <td class="text-center"><input type="checkbox" data-sf-mandatory ${f.isMandatory ? 'checked' : ''}></td>
                <td><button class="btn btn-sm btn-outline-danger sf-row-delete"><i class="fas fa-trash"></i></button></td>
            </tr>`).join('');

        return `
            <div class="uc-tab-fields">
                <div class="table-responsive">
                    <table class="table table-sm table-bordered" id="sfTable">
                        <thead><tr>
                            <th style="width:100px;">الكود</th>
                            <th>العنوان</th>
                            <th style="width:130px;">النوع</th>
                            <th style="width:60px;">إلزامي</th>
                            <th style="width:50px;"></th>
                        </tr></thead>
                        <tbody id="sfTableBody">${rows}</tbody>
                    </table>
                </div>
                <div class="d-flex gap-2 mt-2">
                    <button class="btn btn-sm btn-outline-secondary" id="addSfRowBtn">
                        <i class="fas fa-plus me-1"></i>إضافة حقل
                    </button>
                    <button class="btn btn-primary btn-sm" id="saveSfBtn">
                        <i class="fas fa-save me-1"></i>حفظ
                    </button>
                    <button class="btn btn-outline-success btn-sm" id="aiAgent3Btn" ${agentDisabled} title="${agentTitle}">
                        <i class="fas fa-robot me-1"></i>توليد بالذكاء الاصطناعي
                    </button>
                </div>
            </div>`;
    }

    // Tab 4: System Messages
    _buildSystemMessagesTab() {
        const agentReady = (this._currentUc?.title ?? '').trim().length > 0;
        const agentDisabled = agentReady ? '' : 'disabled';
        const agentTitle = agentReady ? '' : 'يجب حفظ البيانات الأساسية أولاً';
        const messages = this._currentUc?.systemMessages ?? [];
        const msgTypes    = ['Success','Error','Warning','Info'];
        const msgChannels = ['Screen','Email','SMS'];
        const rows = messages.map((m, i) => `
            <tr>
                <td><input type="text" class="form-control form-control-sm" data-msg-code value="${this._app.escapeHtml(m.messageCode)}" placeholder="MSG-001"></td>
                <td><textarea class="form-control form-control-sm" data-msg-text-ar rows="2">${this._app.escapeHtml(m.textAr)}</textarea></td>
                <td>
                    <select class="form-select form-select-sm" data-msg-type>
                        ${msgTypes.map(t => `<option value="${t}" ${m.messageType === t ? 'selected' : ''}>${t}</option>`).join('')}
                    </select>
                </td>
                <td>
                    <select class="form-select form-select-sm" data-msg-channel>
                        ${msgChannels.map(c => `<option value="${c}" ${m.channel === c ? 'selected' : ''}>${c}</option>`).join('')}
                    </select>
                </td>
                <td><button class="btn btn-sm btn-outline-danger msg-row-delete"><i class="fas fa-trash"></i></button></td>
            </tr>`).join('');

        return `
            <div class="uc-tab-messages">
                <div class="table-responsive">
                    <table class="table table-sm table-bordered" id="msgsTable">
                        <thead><tr>
                            <th style="width:100px;">الكود</th>
                            <th>النص (عربي)</th>
                            <th style="width:100px;">النوع</th>
                            <th style="width:90px;">القناة</th>
                            <th style="width:50px;"></th>
                        </tr></thead>
                        <tbody id="msgsTableBody">${rows}</tbody>
                    </table>
                </div>
                <div class="d-flex gap-2 mt-2">
                    <button class="btn btn-sm btn-outline-secondary" id="addMsgRowBtn">
                        <i class="fas fa-plus me-1"></i>إضافة رسالة
                    </button>
                    <button class="btn btn-primary btn-sm" id="saveMsgsBtn">
                        <i class="fas fa-save me-1"></i>حفظ
                    </button>
                    <button class="btn btn-outline-success btn-sm" id="aiAgent4Btn" ${agentDisabled} title="${agentTitle}">
                        <i class="fas fa-robot me-1"></i>توليد بالذكاء الاصطناعي
                    </button>
                </div>
            </div>`;
    }

    // ── Event wiring ───────────────────────────────────────────────────────────

    _wireListEvents() {
        const self = this;

        $('#addUcBtn').off('click').on('click', () => self._addUseCase());

        $(document).off('click.uclist').on('click.uclist', '.uc-list-item', function (e) {
            if ($(e.target).closest('.uc-delete-btn').length) return;
            const ucId = parseInt($(this).data('uc-id'));
            self._selectUc(ucId);
        });

        $(document).off('click.ucdelete').on('click.ucdelete', '.uc-delete-btn', function (e) {
            e.stopPropagation();
            const ucId = parseInt($(this).data('uc-id'));
            self._deleteUseCase(ucId);
        });
    }

    _wireDetailEvents() {
        const self = this;

        // Tab switching
        $(document).off('click.uctabs').on('click.uctabs', '[data-uc-tab]', function () {
            self._activeTab = $(this).data('uc-tab');
            self._refreshTabContent();
        });

        // Generate All
        $('#ucGenerateAllBtn').off('click').on('click', () => self._runAllAgents());

        // Tab 1 actions
        $('#saveMainDataBtn').off('click').on('click', () => self._saveMainData());
        // Auto-save form data so agent sees the latest values, not stale DB values
        $('#aiAgent1Btn').off('click').on('click', async () => {
            await self._saveMainData();
            await self._runAgent(1);
        });

        // Enter key in title input triggers save (role is now a textarea — no Enter override)
        $(document).off('keydown.ucmainsave').on('keydown.ucmainsave', '#ucTitle', function (e) {
            if (e.key === 'Enter') { e.preventDefault(); self._saveMainData(); }
        });

        // Live validation: enable agent-1 button only when title + description are both filled
        function updateAgent1State() {
            const ok = $('#ucTitle').val().trim().length > 0 && $('#ucDescription').val().trim().length > 0;
            $('#aiAgent1Btn').prop('disabled', !ok)
                .attr('title', ok ? '' : 'يجب ملء العنوان والوصف أولاً');
        }
        $(document).off('input.agent1').on('input.agent1', '#ucTitle, #ucDescription', updateAgent1State);

        // Tab 2 actions
        $('#addRuleRowBtn').off('click').on('click', () => self._addTableRow('rules'));
        $(document).off('click.ruledelete').on('click.ruledelete', '.rule-row-delete', function () {
            $(this).closest('tr').remove();
        });
        $('#saveRulesBtn').off('click').on('click', () => self._saveBusinessRules());
        $('#aiAgent2Btn').off('click').on('click', () => self._runAgent(2));

        // Tab 3 actions
        $('#addSfRowBtn').off('click').on('click', () => self._addTableRow('fields'));
        $(document).off('click.sfdelete').on('click.sfdelete', '.sf-row-delete', function () {
            $(this).closest('tr').remove();
        });
        $('#saveSfBtn').off('click').on('click', () => self._saveScreenFields());
        $('#aiAgent3Btn').off('click').on('click', () => self._runAgent(3));

        // Tab 4 actions
        $('#addMsgRowBtn').off('click').on('click', () => self._addTableRow('messages'));
        $(document).off('click.msgdelete').on('click.msgdelete', '.msg-row-delete', function () {
            $(this).closest('tr').remove();
        });
        $('#saveMsgsBtn').off('click').on('click', () => self._saveSystemMessages());
        $('#aiAgent4Btn').off('click').on('click', () => self._runAgent(4));
    }

    _refreshTabContent() {
        $('#ucTabContent').html(this._buildTabContentHtml());
        this._wireDetailEvents();
        // Update tab active states
        $('[data-uc-tab]').removeClass('active');
        $(`[data-uc-tab="${this._activeTab}"]`).addClass('active');
    }

    // ── Select / add / delete UC ───────────────────────────────────────────────

    async _selectUc(ucId) {
        this._selectedUcId = ucId;
        this._activeTab = 'main';
        try {
            this._currentUc = await this._app.api('GET',
                `/api/uc/${this._sessionId}/${ucId}`);
        } catch (e) {
            console.error('[UCEditor] Failed to load UC detail', e);
            this._currentUc = null;
        }
        this._render();
    }

    async _addUseCase() {
        try {
            const result = await this._app.api('POST',
                `/api/uc/${this._sessionId}`,
                { title: '', ucType: 'screen' });
            await this._loadUcList();
            await this._selectUc(result.id ?? result);
        } catch (e) {
            this._app.showError('فشل إنشاء حالة الاستخدام');
        }
    }

    async _deleteUseCase(ucId) {
        if (!confirm('هل تريد حذف هذه الحالة؟')) return;
        try {
            await this._app.api('DELETE', `/api/uc/${this._sessionId}/${ucId}`);
            if (this._selectedUcId === ucId) {
                this._selectedUcId = null;
                this._currentUc = null;
            }
            await this._loadUcList();
            this._render();
        } catch (e) {
            this._app.showError('فشل حذف حالة الاستخدام');
        }
    }

    // ── Save methods ───────────────────────────────────────────────────────────

    async _saveMainData() {
        const btn = $('#saveMainDataBtn').prop('disabled', true);
        try {
            await this._app.api('PUT',
                `/api/uc/${this._sessionId}/${this._selectedUcId}`, {
                    title:                 $('#ucTitle').val(),
                    ucType:                $('#ucType').val(),
                    role:                  $('#ucRole').val(),
                    description:           $('#ucDescription').val(),
                    inputs:                $('#ucInputs').val(),
                    outputs:               $('#ucOutputs').val(),
                    integrationPoints:     $('#ucIntegrationPoints').val(),
                    reportingRequirements: $('#ucReportingRequirements').val(),
                    notes:                 $('#ucNotes').val()
                });
            this._app.showToast('تم الحفظ', 'success');
            await this._reloadCurrentUc();
            await this._loadUcList();
            this._refreshListPanel();
            // Update the inline header title without full re-render
            if (this._currentUc) {
                $('.uc-detail-header span.ms-2').text(this._currentUc.title ?? '');
            }
        } catch (e) {
            this._app.showError('فشل الحفظ');
        } finally {
            btn.prop('disabled', false);
        }
    }

    async _saveBusinessRules() {
        const btn = $('#saveRulesBtn').prop('disabled', true);
        try {
            const rules = [];
            $('#rulesTableBody tr').each(function () {
                rules.push({
                    ruleCode: $(this).find('[data-rule-code]').val().trim(),
                    category: $(this).find('[data-rule-category]').val(),
                    ruleText: $(this).find('[data-rule-text]').val().trim()
                });
            });
            await this._app.api('PUT',
                `/api/uc/${this._sessionId}/${this._selectedUcId}/business-rules`,
                { rules });
            this._app.showToast('تم الحفظ', 'success');
            await this._reloadCurrentUc();
            await this._loadUcList();
            this._refreshListPanel();
        } catch (e) {
            this._app.showError('فشل الحفظ');
        } finally {
            btn.prop('disabled', false);
        }
    }

    async _saveScreenFields() {
        const btn = $('#saveSfBtn').prop('disabled', true);
        try {
            const fields = [];
            $('#sfTableBody tr').each(function () {
                fields.push({
                    fieldCode:  $(this).find('[data-sf-code]').val().trim(),
                    fieldTitle: $(this).find('[data-sf-title]').val().trim(),
                    fieldType:  $(this).find('[data-sf-type]').val(),
                    isMandatory: $(this).find('[data-sf-mandatory]').is(':checked')
                });
            });
            await this._app.api('PUT',
                `/api/uc/${this._sessionId}/${this._selectedUcId}/screen-fields`,
                { fields });
            this._app.showToast('تم الحفظ', 'success');
            await this._reloadCurrentUc();
            await this._loadUcList();
            this._refreshListPanel();
        } catch (e) {
            this._app.showError('فشل الحفظ');
        } finally {
            btn.prop('disabled', false);
        }
    }

    async _saveSystemMessages() {
        const btn = $('#saveMsgsBtn').prop('disabled', true);
        try {
            const messages = [];
            $('#msgsTableBody tr').each(function () {
                messages.push({
                    messageCode: $(this).find('[data-msg-code]').val().trim(),
                    textAr:      $(this).find('[data-msg-text-ar]').val().trim(),
                    messageType: $(this).find('[data-msg-type]').val(),
                    channel:     $(this).find('[data-msg-channel]').val()
                });
            });
            await this._app.api('PUT',
                `/api/uc/${this._sessionId}/${this._selectedUcId}/system-messages`,
                { messages });
            this._app.showToast('تم الحفظ', 'success');
            await this._reloadCurrentUc();
            await this._loadUcList();
            this._refreshListPanel();
        } catch (e) {
            this._app.showError('فشل الحفظ');
        } finally {
            btn.prop('disabled', false);
        }
    }

    // ── AI agents ──────────────────────────────────────────────────────────────

    async _runAgent(agentNum) {
        const agentEndpoints = ['', 'main-data', 'business-rules', 'screen-fields', 'system-messages'];
        const endpoint = agentEndpoints[agentNum] ?? `agent${agentNum}`;
        const btnId = `#aiAgent${agentNum}Btn`;
        const btn = $(btnId).prop('disabled', true)
            .html(`<i class="fas fa-spinner fa-spin me-1"></i>جارٍ...`);
        try {
            await this._app.api('POST',
                `/api/uc/${this._sessionId}/${this._selectedUcId}/ai/${endpoint}`);
            this._app.showToast(`اكتمل الوكيل ${agentNum}`, 'success');
            await this._reloadCurrentUc();
            this._refreshTabContent();
        } catch (e) {
            this._app.showError(`فشل الوكيل ${agentNum}`);
        } finally {
            const labels = ['', 'تحسين بالذكاء الاصطناعي', 'توليد بالذكاء الاصطناعي',
                            'توليد بالذكاء الاصطناعي', 'توليد بالذكاء الاصطناعي'];
            $(btnId).prop('disabled', false)
                .html(`<i class="fas fa-robot me-1"></i>${labels[agentNum]}`);
        }
    }

    async _runAllAgents() {
        const btn = $('#ucGenerateAllBtn').prop('disabled', true)
            .html(`<i class="fas fa-spinner fa-spin me-1"></i>جارٍ...`);
        try {
            await this._app.api('POST',
                `/api/uc/${this._sessionId}/${this._selectedUcId}/ai/all`);
            this._app.showToast('اكتمل توليد جميع البيانات', 'success');
            await this._reloadCurrentUc();
            await this._loadUcList();
            this._render();
        } catch (e) {
            this._app.showError('فشل توليد البيانات');
        } finally {
            btn.prop('disabled', false)
               .html(`<i class="fas fa-magic me-1"></i>توليد الكل بالذكاء الاصطناعي`);
        }
    }

    // ── Table row helpers ──────────────────────────────────────────────────────

    _addTableRow(tabType) {
        const categories = ['validation', 'access', 'completion', 'exception', 'timing'];
        const fieldTypes  = ['Text','Number','Date','Dropdown','File','Button','Checkbox','RadioButton','TextArea','Label'];
        const msgTypes    = ['Success','Error','Warning','Info'];
        const msgChannels = ['Screen','Email','SMS'];

        if (tabType === 'rules') {
            const catOptions = categories.map(c => `<option value="${c}">${c}</option>`).join('');
            $('#rulesTableBody').append(`
                <tr>
                    <td><input type="text" class="form-control form-control-sm" data-rule-code placeholder="BR-001"></td>
                    <td><select class="form-select form-select-sm" data-rule-category>${catOptions}</select></td>
                    <td><textarea class="form-control form-control-sm" data-rule-text rows="2"></textarea></td>
                    <td><button class="btn btn-sm btn-outline-danger rule-row-delete"><i class="fas fa-trash"></i></button></td>
                </tr>`);
        } else if (tabType === 'fields') {
            const typeOptions = fieldTypes.map(t => `<option value="${t}">${t}</option>`).join('');
            $('#sfTableBody').append(`
                <tr>
                    <td><input type="text" class="form-control form-control-sm" data-sf-code placeholder="FLD-001"></td>
                    <td><input type="text" class="form-control form-control-sm" data-sf-title></td>
                    <td><select class="form-select form-select-sm" data-sf-type>${typeOptions}</select></td>
                    <td class="text-center"><input type="checkbox" data-sf-mandatory></td>
                    <td><button class="btn btn-sm btn-outline-danger sf-row-delete"><i class="fas fa-trash"></i></button></td>
                </tr>`);
        } else if (tabType === 'messages') {
            const typeOpts    = msgTypes.map(t => `<option value="${t}">${t}</option>`).join('');
            const channelOpts = msgChannels.map(c => `<option value="${c}">${c}</option>`).join('');
            $('#msgsTableBody').append(`
                <tr>
                    <td><input type="text" class="form-control form-control-sm" data-msg-code placeholder="MSG-001"></td>
                    <td><textarea class="form-control form-control-sm" data-msg-text-ar rows="2"></textarea></td>
                    <td><select class="form-select form-select-sm" data-msg-type>${typeOpts}</select></td>
                    <td><select class="form-select form-select-sm" data-msg-channel>${channelOpts}</select></td>
                    <td><button class="btn btn-sm btn-outline-danger msg-row-delete"><i class="fas fa-trash"></i></button></td>
                </tr>`);
        }
    }

    // ── Helpers ────────────────────────────────────────────────────────────────

    async _reloadCurrentUc() {
        if (!this._selectedUcId) return;
        try {
            this._currentUc = await this._app.api('GET',
                `/api/uc/${this._sessionId}/${this._selectedUcId}`);
        } catch (e) {
            console.error('[UCEditor] Failed to reload UC', e);
        }
    }

    _refreshListPanel() {
        $('#ucListPanel').html(this._buildUcListHtml());
        this._wireListEvents();
    }

    _ucTypeLabel(type) {
        const map = { 'screen': 'شاشة', 'action-only': 'إجراء', 'integration': 'تكامل' };
        return map[type] ?? type;
    }
}

// Initialize app when document is ready
$(document).ready(function () {
    window.documentApp = new DocumentGeneratorApp();
    window.app = window.documentApp; // Alias for process-editor.js compatibility
}); 