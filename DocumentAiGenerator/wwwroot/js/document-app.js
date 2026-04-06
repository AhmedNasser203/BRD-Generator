// wwwroot/js/document-app.js - Enhanced with Dynamic Fields Support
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

        // Wizard Document Builder (002)
        this.wizardState = null;
        this.activeTab = 'input';
        this.briefCompleted = false;
        this.uploadedDocText = null;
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
        this.initSignalR();
    }

    async initSignalR() {
        try {
            this.connection = new signalR.HubConnectionBuilder()
                .withUrl('/chatHub', {
                    withCredentials: true
                })
                .withAutomaticReconnect()
                .configureLogging(signalR.LogLevel.Information)
                .build();

            this.setupSignalREvents();
            await this.startConnection();

            console.log('Document Generator SignalR connection established');
        } catch (error) {
            console.error('Error initializing SignalR:', error);
            this.showConnectionError();
        }
    }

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
            console.log('Document session started:', session);

            // Auto-trigger AI generation if brief was provided in the modal
            if (this._pendingBrief) {
                const brief = this._pendingBrief;
                this._pendingBrief = null;
                this.showThinkingOverlay();
                this.connection.invoke('GenerateFromBrief', this.currentSessionId, brief)
                    .catch(err => {
                        console.error('GenerateFromBrief error:', err);
                        this.hideThinkingOverlay();
                        this.showError('حدث خطأ في الاتصال بالذكاء الاصطناعي');
                    });
            }
        });

        this.connection.on('SessionProgress', (progress) => {
            this.eventCount += 1;
            console.log('eventCount', this.eventCount);
            this.currentProgress = progress;
            this.updateProgress(progress);

            if (progress.status === 3) { // Completed
                this.showGenerateButton();
            }
        });

        // Dynamic fields events
        this.connection.on('DynamicFieldsProgress', (dynamicProgress) => {
            debugger;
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

        this.connection.on('SectionAiComplete', (data) => {
            console.log(`Section ${data.sectionId} AI complete: ${data.processedCount} processed, ${data.failedCount} failed`);
            // If review screen is visible, refresh summary to update enable state
            if ($('#reviewScreen').is(':visible')) {
                this.connection.invoke('GetReviewSummary', this.currentSessionId).catch(console.error);
            }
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

    async startConnection() {
        try {
            await this.connection.start();
            this.connectionState = 'Connected';
            this.showConnectionStatus('متصل', 'success');
        } catch (error) {
            console.error('SignalR connection failed:', error);
            this.connectionState = 'Disconnected';

            if (error.message && (error.message.includes('401') || error.message.includes('Unauthorized'))) {
                window.location.href = '/Auth/Login';
                return;
            }

            this.showConnectionError();

            if (this.reconnectAttempts < this.maxReconnectAttempts) {
                this.reconnectAttempts++;
                setTimeout(() => this.startConnection(), 5000);
            }
        }
    }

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

    // Document Types and Sections
    async loadTemplates() {
        if (this.connection && this.connectionState === 'Connected') {
            try {
                await this.connection.invoke('LoadTemplates');
            } catch (error) {
                console.error('Error loading document types:', error);
            }
        }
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
        if (this.connection && this.connectionState === 'Connected') {
            try {
                await this.connection.invoke('GetSections', typeId);
            } catch (error) {
                console.error('Error loading sections:', error);
            }
        }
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
        grid.empty();

        const allSessions = [
            ...(this.sessions.today || []),
            ...(this.sessions.previous7Days || []),
            ...(this.sessions.withinAYear || [])
        ];

        if (allSessions.length === 0) {
            grid.hide();
            label.hide();
            empty.show();
            return;
        }

        empty.hide();
        label.show();
        grid.show();

        allSessions.slice(0, 12).forEach((session, i) => {
            const statusClass = `wc-status-${session.status ?? 0}`;
            const card = $(`
                <div class="wc-session-card" data-session-id="${session.sessionId}" style="animation-delay:${i * 40}ms">
                    <div class="wc-card-top">
                        <div class="wc-card-icon"><i class="fas fa-file-alt"></i></div>
                        <span class="wc-card-badge ${statusClass}">${this.getStatusText(session.status)}</span>
                    </div>
                    <div class="wc-card-title">${session.projectName || 'وثيقة بدون عنوان'}</div>
                    <div class="wc-card-date">${this.formatDate(session.lastUpdated)}</div>
                </div>
            `);
            card.on('click', () => this.continueSessionById(session.sessionId));
            grid.append(card);
        });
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
        $('#ndBriefInput').val('');

        // Show the screen, hide others
        $('#welcomeContent').hide();
        $('#wizardContainer').hide();
        $('#documentPreview').hide();
        $('#qualityDashboard').hide();
        $('#newDocumentScreen').show();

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
        $('#welcomeContent').show();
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

            // Read from new document screen inputs (primary) or modal inputs (fallback)
            const projectName = ($('#ndProjectNameInput').val() || $('#projectNameInput').val() || '').trim();
            const brief = ($('#ndBriefInput').val() || $('#projectBriefInput').val() || '').trim();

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

            // Wait for sections to arrive if they haven't yet (SignalR race condition)
            if (this.sections.length === 0) {
                await new Promise((resolve) => {
                    const timeout = setTimeout(resolve, 3000);
                    const handler = () => {
                        clearTimeout(timeout);
                        this.connection.off('SectionsReceived', handler);
                        resolve();
                    };
                    this.connection.on('SectionsReceived', handler);
                });
            }

            // Auto-select all sections if none selected yet
            if (this.selectedSections.length === 0 && this.sections.length > 0) {
                this.selectedSections = this.sections.map(s => s.id);
            }

            // Hide new document screen and any modals
            $('#newDocumentScreen').hide();
            this.closeModal('projectNameModal');

            // If brief provided, set pending brief BEFORE starting session
            // so SessionStarted handler can trigger generation immediately
            if (brief) {
                this._pendingBrief = brief;
            }

            // Create session
            await this.connection.invoke('StartSession',
                this.selectedTemplate.id,
                this.selectedSections,
                projectName
            );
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
        $('#welcomeContent').hide();
        $('#documentPreview').hide();
        $('#qualityDashboard').hide();

        $('#wizardContainer').show();
        $('#documentTitle').text('بناء الوثيقة');
        $('#documentSubtitle').text('أكمل كل قسم بالترتيب');

        // Reset preview badge
        this.previewNewCount = 0;
        this.updatePreviewBadge();

        // Don't switch tabs if thinking overlay is active or brief is about to trigger
        if ($('#thinkingOverlay').hasClass('active') || this._pendingBrief) {
            return;
        }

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

        // Register BriefGenerationProgress handler for this session
        if (this.connection) {
            this.connection.off('BriefGenerationProgress');
            this.connection.on('BriefGenerationProgress', (data) => {
                this.onThinkingProgress(data);
            });
            this.connection.off('BriefGenerationComplete');
            this.connection.on('BriefGenerationComplete', (result) => {
                this.onBriefGenerationComplete(result);
            });
        }
    }

    onThinkingProgress(data) {
        const { status, message } = data;
        // Map n8n progress statuses to thinking steps
        if (status === 'building_template' || status === 'calling_ai') {
            this.advanceThinkingStep('structure');
        } else if (status === 'parsing' || status === 'populating') {
            this.advanceThinkingStep('generate');
        } else if (status === 'enhancing' || status === 'complete') {
            this.advanceThinkingStep('review');
        }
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

    // ── Describe & Generate Screen (kept for manual re-generation) ───────

    showDescribeScreen() {
        const mainContent = $('#wizardMainContent');
        mainContent.html(`
            <div id="describeScreen" class="describe-screen p-4">
                <div class="text-center mb-4">
                    <div class="describe-icon mb-3">
                        <i class="fas fa-magic fa-3x text-primary"></i>
                    </div>
                    <h3 class="fw-bold mb-2">وصف المشروع — مساعد الذكاء الاصطناعي</h3>
                    <p class="text-muted">اكتب وصفاً موجزاً لمشروعك وسيقوم الذكاء الاصطناعي بإنشاء مسودة كاملة لوثيقة متطلبات الأعمال</p>
                </div>

                <!-- Brief textarea -->
                <div class="mb-4">
                    <label class="form-label fw-semibold">
                        <i class="fas fa-pen-fancy me-1"></i>وصف المشروع
                    </label>
                    <textarea id="briefTextarea" class="form-control" rows="6" dir="rtl"
                        placeholder="مثال: خدمة تسجيل تطبيقات التوصيل في المنصة الموحدة — تشمل ثلاثة إجراءات رئيسية: تقديم طلب التسجيل من قبل مقدم الطلب، دراسة الطلب من قبل الفريق المختص، وإصدار شهادة التسجيل واعتماد التطبيق. المستخدمون الرئيسيون: مقدم الطلب، مدير الإدارة، الدارس، المدير التقني، الموظف التقني."
                    ></textarea>
                    <small class="text-muted">كلما كان الوصف أكثر تفصيلاً، كانت المسودة أفضل. اذكر: اسم الخدمة، الإجراءات الرئيسية، الأدوار، وأي متطلبات خاصة.</small>
                </div>

                <!-- File upload -->
                <div class="mb-4">
                    <label class="form-label fw-semibold">
                        <i class="fas fa-file-upload me-1"></i>أو ارفع وثيقة موجودة (اختياري)
                    </label>
                    <div class="upload-area border-2 border-dashed rounded p-3 text-center" id="uploadDropZone"
                         style="border-color: #dee2e6; cursor: pointer; transition: all 0.2s">
                        <i class="fas fa-cloud-upload-alt fa-2x text-muted mb-2 d-block"></i>
                        <span class="text-muted">اسحب ملف .docx هنا أو انقر للاختيار</span>
                        <input type="file" id="briefFileInput" accept=".docx" class="d-none">
                        <div id="uploadedFileName" class="mt-2 d-none">
                            <span class="badge bg-success"><i class="fas fa-file-word me-1"></i><span id="uploadedFileLabel"></span></span>
                            <button type="button" class="btn btn-sm btn-outline-danger ms-2" id="removeUploadedFile">
                                <i class="fas fa-times"></i>
                            </button>
                        </div>
                    </div>
                </div>

                <!-- Progress bar (hidden initially) -->
                <div id="briefProgress" class="mb-4 d-none">
                    <div class="d-flex justify-content-between align-items-center mb-2">
                        <span class="fw-semibold" id="briefProgressLabel">جارٍ الإنشاء...</span>
                        <span class="badge bg-primary" id="briefProgressPercent">0%</span>
                    </div>
                    <div class="progress" style="height: 8px">
                        <div class="progress-bar progress-bar-striped progress-bar-animated" id="briefProgressBar"
                             role="progressbar" style="width: 0%"></div>
                    </div>
                    <small class="text-muted mt-1 d-block" id="briefProgressDetail"></small>
                </div>

                <!-- Action buttons -->
                <div class="d-flex gap-3 justify-content-center mt-4" id="briefActions">
                    <button type="button" class="btn btn-primary btn-lg px-5" id="generateFromBriefBtn"
                            onclick="documentApp.generateFromBrief()">
                        <i class="fas fa-robot me-2"></i>إنشاء المسودة بالذكاء الاصطناعي
                    </button>
                    <button type="button" class="btn btn-outline-secondary btn-lg px-4" id="skipBriefBtn"
                            onclick="documentApp.skipDescribeScreen()">
                        <i class="fas fa-pen me-2"></i>تعبئة يدوية
                    </button>
                </div>
            </div>
        `);

        this.wireDescribeScreenEvents();
    }

    wireDescribeScreenEvents() {
        const dropZone = $('#uploadDropZone');
        const fileInput = $('#briefFileInput');

        // Click to select file
        dropZone.on('click', () => fileInput.trigger('click'));

        // File selected
        fileInput.on('change', (e) => {
            const file = e.target.files[0];
            if (file) this.handleUploadedFile(file);
        });

        // Drag & drop
        dropZone.on('dragover', (e) => {
            e.preventDefault();
            dropZone.css('border-color', '#0d6efd').css('background', '#f8f9ff');
        });
        dropZone.on('dragleave', () => {
            dropZone.css('border-color', '#dee2e6').css('background', 'transparent');
        });
        dropZone.on('drop', (e) => {
            e.preventDefault();
            dropZone.css('border-color', '#dee2e6').css('background', 'transparent');
            const file = e.originalEvent.dataTransfer.files[0];
            if (file) this.handleUploadedFile(file);
        });

        // Remove uploaded file
        $('#removeUploadedFile').on('click', (e) => {
            e.stopPropagation();
            this.uploadedDocText = null;
            $('#uploadedFileName').addClass('d-none');
            $('#briefFileInput').val('');
        });

        // Listen for BriefGenerationProgress from SignalR
        if (this.connection) {
            this.connection.off('BriefGenerationProgress');
            this.connection.on('BriefGenerationProgress', (data) => {
                this.updateBriefProgress(data);
            });
            this.connection.off('BriefGenerationComplete');
            this.connection.on('BriefGenerationComplete', (result) => {
                this.onBriefGenerationComplete(result);
            });
        }
    }

    async handleUploadedFile(file) {
        if (!file.name.endsWith('.docx')) {
            this.showError('يُقبل فقط ملفات .docx');
            return;
        }

        $('#uploadedFileLabel').text(file.name);
        $('#uploadedFileName').removeClass('d-none');

        // Upload and extract text
        const formData = new FormData();
        formData.append('file', file);

        try {
            const response = await $.ajax({
                url: '/api/documents/upload-and-extract',
                method: 'POST',
                data: formData,
                processData: false,
                contentType: false
            });

            this.uploadedDocText = response.extractedText;
            this.showSuccess(`تم استخراج نص الوثيقة (${response.extractedText.length} حرف)`);
        } catch (error) {
            console.error('Upload error:', error);
            this.showError('حدث خطأ في استخراج نص الوثيقة');
            this.uploadedDocText = null;
            $('#uploadedFileName').addClass('d-none');
        }
    }

    async generateFromBrief() {
        const brief = $('#briefTextarea').val()?.trim();
        const hasUpload = this.uploadedDocText && this.uploadedDocText.length > 0;

        if (!brief && !hasUpload) {
            this.showError('يرجى إدخال وصف المشروع أو رفع وثيقة موجودة');
            return;
        }

        // Show progress, hide actions
        $('#briefProgress').removeClass('d-none');
        $('#briefActions').addClass('d-none');
        $('#briefTextarea').prop('disabled', true);

        try {
            if (hasUpload) {
                // Use uploaded document text (richer input)
                const combinedText = brief
                    ? `${brief}\n\n--- وثيقة مرفقة ---\n${this.uploadedDocText}`
                    : this.uploadedDocText;
                await this.connection.invoke('GenerateFromUploadedText',
                    this.currentSessionId, combinedText);
            } else {
                // Use brief only
                await this.connection.invoke('GenerateFromBrief',
                    this.currentSessionId, brief);
            }
        } catch (error) {
            console.error('Generate from brief error:', error);
            this.showError('حدث خطأ في الاتصال بالذكاء الاصطناعي');
            $('#briefProgress').addClass('d-none');
            $('#briefActions').removeClass('d-none');
            $('#briefTextarea').prop('disabled', false);
        }
    }

    updateBriefProgress(data) {
        const { status, message, progress } = data;

        $('#briefProgressBar').css('width', `${progress}%`);
        $('#briefProgressPercent').text(`${progress}%`);
        $('#briefProgressDetail').text(message);

        if (status === 'error') {
            $('#briefProgressBar').removeClass('bg-primary').addClass('bg-danger');
            $('#briefProgressLabel').text('حدث خطأ');
            setTimeout(() => {
                $('#briefProgress').addClass('d-none');
                $('#briefActions').removeClass('d-none');
                $('#briefTextarea').prop('disabled', false);
                $('#briefProgressBar').removeClass('bg-danger').addClass('bg-primary');
            }, 3000);
        } else if (status === 'complete') {
            $('#briefProgressLabel').text('اكتمل الإنشاء!');
            $('#briefProgressBar').removeClass('progress-bar-animated');
        }
    }

    onBriefGenerationComplete(result) {
        if (result.success) {
            this.briefCompleted = true;

            // Clear caches so fields reload with AI-generated data
            this.sectionFieldValues = {};
            this.sectionFieldsCache = {};

            // If thinking overlay is active → smooth transition
            if ($('#thinkingOverlay').hasClass('active')) {
                this.hideThinkingOverlay(() => {
                    // Clear caches and reload wizard state with AI-populated fields
                    this.currentSectionFields = null;
                    if (this.connection && this.currentSessionId) {
                        this.connection.invoke('GetWizardState', this.currentSessionId);
                    }
                    this.switchTab('input');
                });
            } else {
                // Fallback: describe screen flow (if user used it directly)
                this.showSuccess(`تم إنشاء مسودة الوثيقة بنجاح! (${result.populatedFields} حقل)`);
                setTimeout(() => {
                    this.switchTab('input');
                    if (this.connection && this.currentSessionId) {
                        this.connection.invoke('GetWizardState', this.currentSessionId);
                    }
                }, 1500);
            }
        } else {
            // On error: hide thinking overlay if active, show wizard with empty sections
            if ($('#thinkingOverlay').hasClass('active')) {
                this.hideThinkingOverlay();
                this.showError('لم يتمكن الذكاء الاصطناعي من إنشاء المسودة. يمكنك تعبئة الأقسام يدوياً.');
                this.switchTab('input');
            } else {
                this.showError(result.error || 'فشل في إنشاء المسودة');
                $('#briefProgress').addClass('d-none');
                $('#briefActions').removeClass('d-none');
                $('#briefTextarea').prop('disabled', false);
            }
        }
    }

    skipDescribeScreen() {
        this.briefCompleted = true;
        this.switchTab('input');
    }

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
        try {
            await this.connection.invoke('GetDynamicFields', parentFieldId);
        } catch (error) {
            console.error('Error loading dynamic fields:', error);
            this.showError('حدث خطأ في تحميل الحقول الديناميكية');
        }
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
            console.log('invokCount', this.invokCount);

            await this.connection.invoke('ProcessDocumentField',
                this.currentSessionId, this.currentProgress.currentField.id,
                fieldValue, this.isInDynamicFieldsMode
            );
        } catch (error) {
            console.error('Error processing field:', error);
            this.showFieldError('حدث خطأ في معالجة البيانات');
        }
    }

    async skipCurrentField() {
        if (this.currentProgress && this.currentProgress.currentField &&
            (!this.currentProgress.currentField.isRequired || this.isInDynamicFieldsMode)) {
            try {
                if (this.isInDynamicFieldsMode) {
                    await this.connection.invoke('SkipDynamicField',
                        this.currentSessionId, this.currentProgress.currentField.id
                    );
                } else {
                    await this.connection.invoke('ProcessDocumentField',
                        this.currentSessionId, this.currentProgress.currentField.id,
                        ''
                    );
                }
            } catch (error) {
                console.error('Error skipping field:', error);
            }
        }
    }

    async skipCurrentDynamicField() {
        if (this.isInDynamicFieldsMode && this.currentProgress && this.currentProgress.currentField) {
            try {
                await this.connection.invoke('SkipDynamicField',
                    this.currentSessionId, this.currentProgress.currentField.id
                );
            } catch (error) {
                console.error('Error skipping dynamic field:', error);
                this.showError('حدث خطأ في تخطي الحقل الديناميكي');
            }
        }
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
        if (!this.currentSessionId) {
            this.showError('لا توجد جلسة نشطة');
            return;
        }

        try {
            $('#generateBtn').prop('disabled', true).html('<i class="fas fa-spinner fa-spin"></i> جاري التوليد...');

            await this.connection.invoke('GenerateDocument', this.currentSessionId, 'markdown');
        } catch (error) {
            console.error('Error generating document:', error);
            this.showError('حدث خطأ في توليد الوثيقة');
        } finally {
            $('#generateBtn').prop('disabled', false).html('<i class="fas fa-file-alt"></i> توليد الوثيقة');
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
            await this.connection.invoke('ContinueSession', sessionId);
        } catch (error) {
            console.error('Error continuing session:', error);
            this.showError('حدث خطأ في متابعة الجلسة');
        }
    }

    async renameSession() {
        const newTitle = $('#newSessionTitle').val().trim();
        if (!newTitle || !this.contextMenuTarget) return;

        try {
            await this.connection.invoke('RenameSession', this.contextMenuTarget, newTitle);
            this.closeModal('renameModal');
        } catch (error) {
            console.error('Error renaming session:', error);
            this.showError('حدث خطأ في إعادة تسمية الجلسة');
        }
    }

    async deleteSession() {
        if (!this.contextMenuTarget) return;

        try {
            await this.connection.invoke('DeleteSession', this.contextMenuTarget);
            this.closeModal('deleteModal');
        } catch (error) {
            console.error('Error deleting session:', error);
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

        $('#wizardContainer').hide();
        $('#documentPreview').hide();
        $('#newDocumentScreen').hide();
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
            await this.connection.invoke('CreateBookmark', this.currentSessionId, title, description);
            this.closeModal('bookmarkModal');
            $('#bookmarkTitle').val('');
            $('#bookmarkDescription').val('');
        } catch (error) {
            console.error('Error creating bookmark:', error);
            this.showError('حدث خطأ في إنشاء العلامة المرجعية');
        }
    }

    async deleteBookmark(bookmarkId) {
        try {
            await this.connection.invoke('DeleteBookmark', bookmarkId);
        } catch (error) {
            console.error('Error deleting bookmark:', error);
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
        $(`#${modalId}`).css('display', 'flex');
    }

    closeModal(modalId) {
        $(`#${modalId}`).hide();
    }

    escapeHtml(text) {
        const div = $('<div>').text(text);
        return div.html();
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
            // Skip navigation if thinking overlay is active (brief generation in progress)
            // or if SubmitSection already sent SectionFieldsReceived to avoid duplicate round trip
            if (!$('#thinkingOverlay').hasClass('active') && !this._suppressNextSectionNav) {
                this.navigateToSection(state.currentSectionIndex);
            }
            this._suppressNextSectionNav = false;
        } else {
            this.wizardState = state;
            // Initial load: load the first section (skip if thinking overlay active)
            if (!this.currentSectionFields && !$('#thinkingOverlay').hasClass('active')) {
                this.navigateToSection(state.currentSectionIndex);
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

        // Highlight active section in rail
        $('.section-item').removeClass('active');
        $(`.section-item[data-index="${sectionIndex}"]`).addClass('active');

        // Load section fields from server
        try {
            await this.connection.invoke('GetSectionFields', this.currentSessionId, section.sectionId);
        } catch (e) {
            console.error('Error getting section fields:', e);
        }
    }

    /**
     * Render all fields of a section as an editable form.
     */
    renderSectionForm(sectionFields) {
        const panel = $('#inputTabPanel');

        let html = `<div class="section-form-header">
            <h4 class="section-form-title">${this.escapeHtml(sectionFields.sectionName)}</h4>
        </div>
        <div class="section-fields-form" data-section-id="${sectionFields.sectionId}">`;

        sectionFields.fields.forEach(field => {
            html += this.renderFieldWithGuidance(field);
        });

        html += `</div>
        <div class="section-form-actions mt-3">
            <button class="btn btn-primary" onclick="documentApp.submitSection(${sectionFields.sectionId})">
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
     * Render a single field control with label, help text, and input.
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

        return `<div class="field-wrapper" data-field-id="${field.fieldId}">
            <label class="field-label" for="field-${field.fieldId}">
                ${this.escapeHtml(field.displayName)}${requiredMark}
            </label>
            ${helpHtml}
            ${inputHtml}
            ${charCount}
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

        // Parse saved rows
        let rows = [];
        if (savedVal) {
            try { rows = JSON.parse(savedVal); } catch(e) {}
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
            this.showSuccess && this.showSuccess(`تم لصق ${dataRows.length} صف من البيانات`);
        });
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

        // Show loading state
        const btn = form.siblings('.section-form-actions').find('button');
        btn.prop('disabled', true).html('<i class="fas fa-spinner fa-spin me-1"></i>جاري الحفظ...');

        try {
            // Server will send both WizardStateUpdated AND SectionFieldsReceived for the next section
            // Set flag so renderWizard doesn't trigger a duplicate GetSectionFields call
            this._suppressNextSectionNav = true;
            await this.connection.invoke('SubmitSection', this.currentSessionId, sectionId, JSON.stringify(fieldValues));
        } catch (e) {
            console.error('Error submitting section:', e);
            this._suppressNextSectionNav = false;
            this.showError('حدث خطأ في حفظ القسم');
            btn.prop('disabled', false).html('<i class="fas fa-arrow-left me-1"></i>القسم التالي');
        }
    }

    /**
     * Render a completed section in read-only mode.
     */
    renderSectionReadonly(sectionFields) {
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

            // Parse contradictions
            let contradictions = [];
            if (field.aiContradictions) {
                try { contradictions = JSON.parse(field.aiContradictions); } catch(e) {}
            }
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

            html += `<div class="field-summary-card" data-field-id="${field.fieldId}">
                <div class="field-summary-body">
                    <div class="field-summary-label">${this.escapeHtml(field.displayName)}</div>
                    <div class="field-summary-value">${this.escapeHtml(String(displayVal))}${aiBadge}${processingBadge}${contBadge}</div>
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

        // T039: confirm before editing a dynamic parent field (editing clears its children)
        if (field.includeDynamicFields && field.currentValue) {
            if (!confirm('تعديل هذا الحقل سيؤدي إلى مسح الحقول الديناميكية المرتبطة به. هل تريد المتابعة؟')) {
                return;
            }
        }

        const card = $(`.field-summary-card[data-field-id="${fieldId}"]`);
        const currentVal = field.currentValue || '';
        const inputHtml = this.renderInputControl(field, currentVal);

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
        const input = $(`.field-summary-card[data-field-id="${fieldId}"] .field-input`);
        const newValue = input.val() || '';

        try {
            await this.connection.invoke('UpdateField', this.currentSessionId, generatedFieldId, newValue);
            // Re-load the section to show updated values
            if (this.currentSectionFields) {
                const field = this.currentSectionFields.fields.find(f => f.fieldId === fieldId);
                if (field) { field.currentValue = newValue; field.aiEnhancedValue = null; field.aiProcessingStatus = 0; }
                this.renderSectionReadonly(this.currentSectionFields);
            }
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
        this.connection.invoke('RegenerateField', this.currentSessionId, generatedFieldId, note || null)
            .catch(e => {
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

        // Toggle tab button active class
        $('.wizard-tab-btn').removeClass('active');
        $(`#tabBtn${tabName.charAt(0).toUpperCase() + tabName.slice(1)}`).addClass('active');

        // Toggle panels
        $('.tab-panel').removeClass('active');
        if (tabName === 'input') {
            $('#inputTabPanel').addClass('active');
        } else if (tabName === 'preview') {
            $('#previewTabPanel').addClass('active');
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
            await this.connection.invoke('GetPreviewDocument', this.currentSessionId);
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
        // Hide tab bar, show review screen
        $('.wizard-tab-bar').hide();
        $('.tab-panel').removeClass('active').hide();
        $('#reviewScreen').show();

        $('#reviewScreen').html(`
            <div class="d-flex justify-content-between align-items-center mb-4">
                <h4 class="mb-0"><i class="fas fa-clipboard-check me-2 text-primary"></i>مراجعة الوثيقة وإنهاؤها</h4>
                <button class="btn btn-sm btn-outline-secondary" onclick="documentApp.backToEditing()">
                    <i class="fas fa-arrow-right me-1"></i>العودة للتحرير
                </button>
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
            <div class="mt-4 text-center">
                <button class="btn btn-success btn-lg" id="finalizeBtn" onclick="documentApp.finalizeDocument()" disabled>
                    <i class="fas fa-check-circle me-2"></i>إنهاء الوثيقة
                </button>
                <div class="text-muted small mt-2" id="finalizeHint">في انتظار اكتمال معالجة الذكاء الاصطناعي...</div>
            </div>
        `);

        // Fetch preview + review summary in parallel
        await Promise.all([
            this.connection.invoke('GetPreviewDocument', this.currentSessionId).catch(console.error),
            this.connection.invoke('GetReviewSummary', this.currentSessionId).catch(console.error)
        ]);
    }

    renderReviewSummary(summary) {
        const panel = $('#reviewSummaryPanel');
        const sectionRows = (summary.sections || []).map(s => {
            const icon = s.status === 'complete' ? '✓' : '⏳';
            const cls = s.status === 'complete' ? 'text-success' : 'text-warning';
            return `<div class="d-flex justify-content-between align-items-center py-1">
                <span class="${cls}">${icon} ${this.escapeHtml(s.displayName)}</span>
                <small class="text-muted">${s.aiProcessedCount || 0} / ${s.fieldCount || 0} حقل معالج بالذكاء</small>
            </div>`;
        }).join('');

        panel.html(`
            <div class="row g-3 mb-3">
                <div class="col-auto">
                    <span class="badge bg-success fs-6">${summary.completeSections} / ${summary.totalSections} أقسام مكتملة</span>
                </div>
                <div class="col-auto">
                    <span class="badge bg-info fs-6">${summary.aiProcessedFields} / ${summary.totalFields} حقل معالج بالذكاء</span>
                </div>
                <div class="col-auto">
                    <span class="badge bg-secondary fs-6">${summary.wordCount || 0} كلمة</span>
                </div>
            </div>
            ${sectionRows}
        `);

        // Enable/disable finalize button
        const ready = summary.isReadyToFinalize;
        $('#finalizeBtn').prop('disabled', !ready);
        $('#finalizeHint').toggle(!ready);
    }

    backToEditing() {
        $('#reviewScreen').hide();
        $('.wizard-tab-bar').show();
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
            const truncated = str.length > 60 ? str.substring(0, 57) + '...' : str;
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

// Initialize app when document is ready
$(document).ready(function () {
    if (typeof signalR !== 'undefined') {
        window.documentApp = new DocumentGeneratorApp();
    } else {
        console.error('SignalR library not loaded.');
    }
}); 