// wwwroot/js/gathering-chat.js — Conversational BRS builder (006)
// Gathering chat with the n8n BA expert, background section builds, and the section-specific chat tab.
// Hooks into DocumentGeneratorApp (document-app.js) instead of duplicating its wizard logic.

class GatheringChat {
    static STATUS_LABELS = {
        not_started: 'لم يبدأ',
        gathering: 'قيد النقاش',
        ready: 'جاهز للبناء',
        building: 'جارٍ البناء',
        built: 'جاهز للمراجعة',
        complete: 'مكتمل',
        editor: 'من محرر حالات الاستخدام'
    };

    static USE_CASES = 'USE_CASES';

    constructor(app) {
        this.app = app;
        this.sessionId = null;      // session shown in the gathering chat
        this.projectName = '';
        this.sections = [];
        this.currentSectionCode = null;
        this.sectionChatCode = null;
        this.modes = {};            // sessionId → creationMode
        this.busy = { gathering: false, section: false };

        this.bindEvents();
        this.hookApp();
        this.bindSse();
    }

    // ── Wiring ───────────────────────────────────────────────────────────────

    bindEvents() {
        $(document).on('submit', '#gcComposer', (e) => { e.preventDefault(); this.sendFromComposer('gathering'); });
        $(document).on('submit', '#scComposer', (e) => { e.preventDefault(); this.sendFromComposer('section'); });
        $(document).on('keydown', '#gcInput, #scInput', (e) => {
            if (e.key === 'Enter' && !e.shiftKey && !e.originalEvent?.isComposing) {
                e.preventDefault();
                this.sendFromComposer(e.target.id === 'scInput' ? 'section' : 'gathering');
            }
        });
        $(document).on('input', '#gcInput, #scInput', (e) => this.autoGrow(e.target));

        $(document).on('click', '#gcShowSectionsBtn', () => this.openWizard());
        $(document).on('click', '#gcGenerateBtn', () => this.generateDocument());
        $(document).on('click keydown', '.gc-section-item', (e) => {
            if (e.type === 'keydown' && e.key !== 'Enter' && e.key !== ' ') return;
            if ($(e.target).closest('.gc-build-btn').length) return;
            e.preventDefault();
            this.onSectionClick($(e.currentTarget).data('code'));
        });
        $(document).on('click', '.gc-build-btn', (e) => { e.stopPropagation(); this.startBuild($(e.currentTarget).data('code')); });
        $(document).on('click', '.gc-open-section', (e) => this.openSectionByCode($(e.currentTarget).data('code')));
        $(document).on('click', '#gcBackToChatBtn, .gc-back-to-chat', () => this.returnToChat());

        $(document).on('shown.bs.tab', '#tabBtnSectionChat', () => this.onSectionChatShown());
        $(document).on('hide.bs.tab', '#tabBtnSectionChat', (e) => this.onSectionChatHidden(e));
    }

    hookApp() {
        const app = this.app;

        const continueSession = app.continueSessionById.bind(app);
        app.continueSessionById = async (sessionId, options = {}) => {
            if (!options.forceWizard && await this.tryResume(sessionId)) return;
            this.hideContainer();
            await continueSession(sessionId);
            this.decorateWizard();
        };

        const renderForm = app.renderSectionForm.bind(app);
        app.renderSectionForm = (sectionFields) => { renderForm(sectionFields); this.decorateSection(sectionFields); };

        const renderReadonly = app.renderSectionReadonly.bind(app);
        app.renderSectionReadonly = (sectionFields) => { renderReadonly(sectionFields); this.decorateSection(sectionFields); };

        const submitSection = app.submitSection.bind(app);
        app.submitSection = async (sectionId) => {
            await submitSection(sectionId);
            await this.afterSectionSubmit(sectionId);
        };

        const showNewDocumentScreen = app.showNewDocumentScreen.bind(app);
        app.showNewDocumentScreen = () => { this.hideContainer(); showNewDocumentScreen(); };

        const resetToWelcome = app.resetToWelcome.bind(app);
        app.resetToWelcome = () => { this.hideContainer(); this.sessionId = null; resetToWelcome(); };
    }

    bindSse() {
        const es = this.app._sse;
        if (!es) return;
        es.addEventListener('SectionBuildStarted', (e) => {
            const d = JSON.parse(e.data);
            this.patchSection(d.sessionId, d.sectionCode, { status: 'building' });
        });
        es.addEventListener('SectionBuilt', (e) => this.onSectionBuilt(JSON.parse(e.data)));
        es.addEventListener('SectionBuildFailed', (e) => this.onSectionBuildFailed(JSON.parse(e.data)));
    }

    // ── Open / resume ────────────────────────────────────────────────────────

    /** Opens the chat instead of the wizard for conversation sessions that still have sections to discuss. */
    async tryResume(sessionId) {
        let state;
        try {
            state = await this.app.api('GET', `/api/conversation/${sessionId}`);
        } catch {
            return false;
        }
        if (!state) return false;

        this.modes[sessionId] = state.creationMode;
        if (state.creationMode !== 'conversation') return false;

        const pending = state.sections.some(s => !this.isDone(s));
        if (!pending) {
            this.cacheState(state);
            return false;
        }

        this.app.currentSessionId = sessionId;
        this.showContainer();
        this.applyState(state);
        if (!state.messages.length) await this.start(sessionId);
        if (history.replaceState) history.replaceState({}, '', `/Chat/${sessionId}`);
        return true;
    }

    async open(sessionId, { start = false } = {}) {
        this.app.currentSessionId = sessionId;
        this.sessionId = sessionId;
        this.modes[sessionId] = 'conversation';
        this.showContainer();
        if (history.replaceState) history.replaceState({}, '', `/Chat/${sessionId}`);

        if (start) {
            this.view('gathering').messages.empty();
            return this.start(sessionId);
        }
        try {
            const state = await this.app.api('GET', `/api/conversation/${sessionId}`);
            if (!state) return;
            this.applyState(state);
            if (!state.messages.length) await this.start(sessionId);
        } catch (e) {
            this.renderError('gathering', e, () => this.open(sessionId));
        }
    }

    async start(sessionId) {
        this.sessionId = sessionId;
        this.setBusy('gathering', true);
        try {
            const state = await this.app.api('POST', `/api/conversation/${sessionId}/start`);
            if (state) this.applyState(state);
        } catch (e) {
            this.renderError('gathering', e, () => this.start(sessionId));
        } finally {
            this.setBusy('gathering', false);
        }
    }

    returnToChat() {
        const sessionId = this.app.currentSessionId || this.sessionId;
        if (sessionId) this.open(sessionId);
    }

    showContainer() {
        $('#welcomeContent, #newDocumentScreen, #wizardContainer, #documentPreview, #qualityDashboard').hide();
        $('#newDocumentBtn').hide();
        $('body').addClass('gathering-mode').removeClass('wizard-mode');
        $('#gatheringContainer').show();
        setTimeout(() => this.view('gathering').input.trigger('focus'), 50);
    }

    hideContainer() {
        $('#gatheringContainer').hide();
        $('body').removeClass('gathering-mode');
    }

    cacheState(state) {
        if (state.sessionId !== this.sessionId) return;
        this.projectName = state.projectName;
        this.updateSections(state.sections, state.currentSectionCode);
    }

    applyState(state) {
        this.sessionId = state.sessionId;
        this.projectName = state.projectName;
        this.modes[state.sessionId] = state.creationMode;
        $('#gcProjectName').text(state.projectName || '');
        this.updateSections(state.sections, state.currentSectionCode);

        const v = this.view('gathering');
        v.messages.empty();
        state.messages.forEach(m => this.appendMessage('gathering', m));
        this.renderQuickReplies('gathering', this.lastAssistant(state.messages));
        this.scrollToEnd('gathering');
    }

    // ── Section rail ─────────────────────────────────────────────────────────

    updateSections(sections, currentSectionCode) {
        if (Array.isArray(sections)) this.sections = sections;
        if (currentSectionCode) this.currentSectionCode = currentSectionCode;
        this.renderRail();
    }

    patchSection(sessionId, code, changes) {
        if (sessionId !== this.sessionId) return;
        const section = this.sections.find(s => s.code === code);
        if (!section) return;
        Object.assign(section, changes);
        this.renderRail();
    }

    isDone(section) {
        return section.status === 'built' || section.wizardStatus === 'complete';
    }

    statusKey(section) {
        if (section.wizardStatus === 'complete') return 'complete';
        // Use cases are gathered in the conversation too; the editor only shows the editor status once work started there.
        return section.code === GatheringChat.USE_CASES && section.status === 'not_started' && section.wizardStatus !== 'not_started'
            ? 'editor'
            : section.status;
    }

    renderRail() {
        const list = $('#gcSectionList').empty();
        const buildable = this.sections;
        const done = buildable.filter(s => this.isDone(s)).length;
        const pct = buildable.length ? Math.round((done / buildable.length) * 100) : 0;
        // Use cases may still be written in their editor, so they never block generating the document.
        const required = buildable.filter(s => s.code !== GatheringChat.USE_CASES);

        $('#gcProgressFill').css('width', `${pct}%`);
        $('#gcProgressLabel').text(buildable.length ? `${done} من ${buildable.length} أقسام جاهزة` : '');
        $('#gcGenerateBtn').prop('disabled', required.length === 0 || required.some(s => !this.isDone(s)));

        this.sections.forEach(section => {
            const key = this.statusKey(section);
            const item = $('<li class="gc-section-item" role="button" tabindex="0"></li>')
                .attr('data-code', section.code)
                .addClass(`status-${key}`)
                .toggleClass('is-current', section.code === this.currentSectionCode);

            item.append($('<div class="gc-section-name"></div>').text(section.name));

            const meta = $('<div class="gc-section-meta"></div>');
            meta.append($('<span class="gc-status-chip"></span>').text(GatheringChat.STATUS_LABELS[key] || GatheringChat.STATUS_LABELS.not_started));
            if (section.status === 'building') meta.append('<i class="fas fa-spinner fa-spin gc-building-icon" aria-hidden="true"></i>');
            item.append(meta);

            if (!this.isDone(section) && section.status !== 'building') {
                const readiness = Math.max(0, Math.min(100, section.readiness | 0));
                item.append(`<div class="gc-readiness" title="اكتمال المعلومات ${readiness}%"><div class="gc-readiness-fill" style="width:${readiness}%"></div></div>`);
            }
            if (section.status === 'ready') {
                item.append($('<button type="button" class="btn btn-sm btn-success gc-build-btn"></button>')
                    .attr('data-code', section.code)
                    .html('<i class="fas fa-hammer me-1" aria-hidden="true"></i>ابدأ البناء'));
            }
            list.append(item);
        });
    }

    onSectionClick(code) {
        const section = this.sections.find(s => s.code === code);
        if (!section) return;
        if (this.isDone(section) || section.wizardStatus !== 'not_started') {
            this.openSectionInWizard(section.index);
            return;
        }
        const v = this.view('gathering');
        v.input.val(`لننتقل إلى قسم «${section.name}»`).trigger('focus');
        this.autoGrow(v.input[0]);
    }

    // ── Messages ─────────────────────────────────────────────────────────────

    view(name) {
        return name === 'section'
            ? { messages: $('#scMessages'), typing: $('#scTyping'), quick: $('#scQuickReplies'), input: $('#scInput'), send: $('#scSendBtn') }
            : { messages: $('#gcMessages'), typing: $('#gcTyping'), quick: $('#gcQuickReplies'), input: $('#gcInput'), send: $('#gcSendBtn') };
    }

    /** The latest assistant reply that can carry quick replies; build notices and results carry none. */
    lastAssistant(messages) {
        const last = messages?.[messages.length - 1];
        if (!last || last.role !== 'assistant') return null;
        return [...messages].reverse().find(m => m.role === 'assistant' && (!m.payload?.kind || m.payload.kind === 'reply')) || null;
    }

    appendMessage(viewName, msg, { pending = false } = {}) {
        const payload = msg.payload || {};
        const isUser = msg.role === 'user';
        const row = $('<div class="gc-msg"></div>')
            .addClass(isUser ? 'gc-msg-user' : 'gc-msg-assistant')
            .addClass(`gc-kind-${payload.kind || 'reply'}`)
            .toggleClass('is-pending', pending);
        if (msg.id) row.attr('data-message-id', msg.id);

        const bubble = $('<div class="gc-bubble" dir="auto"></div>');
        if (isUser) bubble.text(msg.content || '');
        else bubble.html(this.app.renderMarkdownSafe(msg.content || ''));

        if (payload.openPoints?.length) {
            const box = $('<div class="gc-open-points"><div class="gc-open-points-title">نقاط تحتاج تأكيداً منك</div><ul></ul></div>');
            payload.openPoints.forEach(point => box.find('ul').append($('<li dir="auto"></li>').text(point)));
            bubble.append(box);
        }
        if (payload.kind === 'build_result' && msg.sectionCode && viewName === 'gathering') {
            bubble.append($('<button type="button" class="btn btn-sm btn-outline-primary gc-open-section mt-2"></button>')
                .attr('data-code', msg.sectionCode)
                .html('<i class="fas fa-folder-open me-1" aria-hidden="true"></i>فتح القسم للمراجعة'));
        }
        (payload.fieldProposals || []).forEach(proposal => bubble.append(this.renderProposal(proposal)));

        row.append(bubble);
        this.view(viewName).messages.append(row);
        return row;
    }

    appendNotice(viewName, text) {
        const row = $('<div class="gc-msg gc-notice"></div>').append($('<div class="gc-notice-text" dir="auto"></div>').text(text));
        this.view(viewName).messages.append(row);
        this.scrollToEnd(viewName);
    }

    renderError(viewName, error, retry) {
        const raw = error?.message || '';
        const message = /[؀-ۿ]/.test(raw) ? raw : 'تعذر الاتصال بالخادم. تحقق من الاتصال وحاول مرة أخرى.';
        const row = $('<div class="gc-msg gc-msg-assistant gc-error-row"></div>');
        const bubble = $('<div class="gc-bubble gc-bubble-error" dir="auto"></div>');
        bubble.append($('<div></div>').append('<i class="fas fa-exclamation-triangle me-1" aria-hidden="true"></i>').append(document.createTextNode(message)));
        if (retry) {
            bubble.append($('<button type="button" class="btn btn-sm btn-outline-danger mt-2"></button>')
                .html('<i class="fas fa-redo me-1" aria-hidden="true"></i>إعادة المحاولة')
                .on('click', () => { row.remove(); retry(); }));
        }
        this.view(viewName).messages.append(row.append(bubble));
        this.scrollToEnd(viewName);
    }

    renderQuickReplies(viewName, msg) {
        const v = this.view(viewName);
        v.quick.empty();
        if (!msg || msg.role !== 'assistant') return;

        const payload = msg.payload || {};
        const question = payload.question;
        const ready = payload.readyToBuild;
        if (viewName === 'gathering' && ready?.ready) {
            const section = this.sections.find(s => s.code === ready.sectionCode);
            if (section?.status === 'ready') {
                // The build offer is the question itself: answer it with the build chips only.
                const isBuildQuestion = question?.type === 'yesno' && /بناء|نبني|نبدأ/.test(question.text || '');
                if (!question || isBuildQuestion) {
                    v.quick.append(this.chip('نعم، ابدأ البناء', () => this.startBuild(ready.sectionCode), 'primary'));
                    v.quick.append(this.chip('ليس بعد', () => this.send(viewName, 'ليس بعد، لنكمل النقاش حول هذا القسم.')));
                    return;
                }
                // Small models may flag readiness while asking about something else: offer the build next to that question's answers.
                v.quick.append(this.chip(`ابدأ بناء قسم «${section.name}»`, () => this.startBuild(ready.sectionCode), 'primary'));
            }
        }

        if (!question) return;
        if (question.type === 'yesno') {
            v.quick.append(this.chip('نعم', () => this.send(viewName, 'نعم')));
            v.quick.append(this.chip('لا', () => this.send(viewName, 'لا')));
        } else if (question.type === 'single') {
            (question.options || []).forEach(option => v.quick.append(this.chip(option, () => this.send(viewName, option))));
        } else if (question.type === 'multi' && question.options?.length) {
            const selected = new Set();
            const sendBtn = $('<button type="button" class="gc-chip gc-chip-primary" disabled></button>').text('إرسال الاختيارات');
            question.options.forEach(option => {
                const chip = this.chip(option, () => {
                    selected.has(option) ? selected.delete(option) : selected.add(option);
                    chip.toggleClass('is-selected', selected.has(option)).attr('aria-pressed', selected.has(option));
                    sendBtn.prop('disabled', selected.size === 0);
                });
                v.quick.append(chip);
            });
            sendBtn.on('click', () => this.send(viewName, [...selected].join('، ')));
            v.quick.append(sendBtn);
        }
    }

    chip(text, onClick, variant) {
        return $('<button type="button" class="gc-chip"></button>')
            .addClass(variant ? `gc-chip-${variant}` : '')
            .text(text)
            .on('click', onClick);
    }

    renderProposal(proposal) {
        const card = $('<div class="gc-proposal"></div>');
        card.append($('<div class="gc-proposal-title"></div>').text(`صياغة مقترحة لحقل «${proposal.fieldName || proposal.fieldCode}»`));
        if (proposal.reason) card.append($('<div class="gc-proposal-reason" dir="auto"></div>').text(proposal.reason));
        card.append($('<div class="gc-proposal-body md-body" dir="auto"></div>').html(this.app.renderMarkdownSafe(proposal.value)));

        const actions = $('<div class="gc-proposal-actions"></div>');
        const apply = $('<button type="button" class="btn btn-sm btn-primary"></button>').html('<i class="fas fa-check me-1" aria-hidden="true"></i>تطبيق');
        const dismiss = $('<button type="button" class="btn btn-sm btn-outline-secondary"></button>').text('تجاهل');
        apply.on('click', () => {
            if (!this.applyProposal(proposal)) return;
            card.addClass('is-applied');
            actions.html('<span class="gc-proposal-state"><i class="fas fa-check-circle me-1" aria-hidden="true"></i>طُبّقت — احفظ القسم لتثبيتها</span>');
        });
        dismiss.on('click', () => {
            card.addClass('is-dismissed');
            actions.html('<span class="gc-proposal-state">تم التجاهل</span>');
        });
        return card.append(actions.append(apply, dismiss));
    }

    // ── Turns ────────────────────────────────────────────────────────────────

    sendFromComposer(viewName) {
        const v = this.view(viewName);
        const text = (v.input.val() || '').trim();
        if (!text || this.busy[viewName]) return;
        v.input.val('');
        this.autoGrow(v.input[0]);
        this.send(viewName, text);
    }

    send(viewName, text) {
        const message = (text || '').trim();
        if (!message) return;
        const body = viewName === 'section'
            ? { scope: 'section', sectionCode: this.sectionChatCode, message }
            : { scope: 'gathering', message };
        return this.runTurn(viewName, body, message);
    }

    async runTurn(viewName, body, userText = null) {
        if (this.busy[viewName]) return;
        const sessionId = viewName === 'section' ? this.app.currentSessionId : this.sessionId;
        if (!sessionId) return;

        const v = this.view(viewName);
        v.messages.find('.gc-error-row').remove();
        v.quick.empty();
        const pending = userText ? this.appendMessage(viewName, { role: 'user', content: userText }, { pending: true }) : null;
        this.setBusy(viewName, true);
        this.scrollToEnd(viewName);

        try {
            const res = await this.app.api('POST', `/api/conversation/${sessionId}/turn`, body);
            if (!res) return;
            pending?.removeClass('is-pending').attr('data-message-id', res.userMessage?.id || '');
            this.appendMessage(viewName, res.assistantMessage);
            if (sessionId === this.sessionId) this.updateSections(res.sections, res.currentSectionCode);
            this.renderQuickReplies(viewName, res.assistantMessage);
        } catch (e) {
            pending?.remove();
            if (userText && !v.input.val()) {
                v.input.val(userText);
                this.autoGrow(v.input[0]);
            }
            this.renderError(viewName, e, () => {
                v.input.val('');
                this.runTurn(viewName, body, userText);
            });
        } finally {
            this.setBusy(viewName, false);
            this.scrollToEnd(viewName);
        }
    }

    setBusy(viewName, busy) {
        this.busy[viewName] = busy;
        const v = this.view(viewName);
        v.typing.prop('hidden', !busy);
        v.send.prop('disabled', busy);
    }

    // ── Section builds ───────────────────────────────────────────────────────

    async startBuild(code) {
        const section = this.sections.find(s => s.code === code);
        if (!section || !this.sessionId) return;
        this.view('gathering').quick.empty();

        try {
            const sections = await this.app.api('POST', `/api/conversation/${this.sessionId}/sections/${encodeURIComponent(code)}/build`);
            if (sections) this.updateSections(sections);
        } catch (e) {
            this.renderError('gathering', e, () => this.startBuild(code));
            return;
        }

        this.appendNotice('gathering', `يُبنى قسم «${section.name}» الآن في الخلفية، وسأنبهك عند اكتماله.`);
        await this.runTurn('gathering', { scope: 'gathering', action: 'continue_after_build' });
    }

    onSectionBuilt(d) {
        if (d.sessionId !== this.sessionId && d.sessionId !== this.app.currentSessionId) return;
        this.patchSection(d.sessionId, d.sectionCode, { status: 'built', readiness: 100, wizardStatus: 'in_progress' });

        if ($('#gatheringContainer').is(':visible') && d.sessionId === this.sessionId) {
            this.appendMessage('gathering', {
                role: 'assistant',
                sectionCode: d.sectionCode,
                content: d.summary
                    ? `اكتمل بناء قسم «${d.sectionName}». ${d.summary}`
                    : `اكتمل بناء قسم «${d.sectionName}». يمكنك مراجعته وتعديله الآن.`,
                payload: { kind: 'build_result', openPoints: d.openPoints || [] }
            });
            this.scrollToEnd('gathering');
        }

        this.app.showToast(`اكتمل بناء قسم «${this.app.escapeHtml(d.sectionName)}» وهو جاهز للمراجعة.`, 'success');
        if (d.skippedUserFields?.length) {
            this.app.showToast('لم نغيّر الحقول التي عدّلتها بنفسك؛ ستجد صياغاتها المقترحة في تبويب «المحادثة» داخل القسم.', 'info');
        }
        if ($('#wizardContainer').is(':visible') && d.sessionId === this.app.currentSessionId) this.refreshWizardState();
    }

    onSectionBuildFailed(d) {
        if (d.sessionId !== this.sessionId && d.sessionId !== this.app.currentSessionId) return;
        this.patchSection(d.sessionId, d.sectionCode, { status: 'ready' });
        if ($('#gatheringContainer').is(':visible') && d.sessionId === this.sessionId) {
            this.renderError('gathering', { message: d.message }, () => this.startBuild(d.sectionCode));
        } else {
            this.app.showToast(this.app.escapeHtml(d.message), 'danger');
        }
    }

    // ── Wizard hand-off ──────────────────────────────────────────────────────

    openWizard() {
        const built = this.sections.find(s => this.isDone(s));
        const current = this.sections.find(s => s.code === this.currentSectionCode);
        this.openSectionInWizard((built || current || this.sections[0])?.index ?? 0);
    }

    openSectionByCode(code) {
        const section = this.sections.find(s => s.code === code);
        if (section) this.openSectionInWizard(section.index);
    }

    async openSectionInWizard(index) {
        const app = this.app;
        const sessionId = this.sessionId || app.currentSessionId;
        if (!sessionId) return;

        this.hideContainer();
        if (app.currentSessionId !== sessionId || !app.wizardState) {
            await app.continueSessionById(sessionId, { forceWizard: true });
        } else {
            app.showWizardContainer();
            this.decorateWizard();
        }
        await this.refreshWizardState();
        await app.navigateToSection(index);
    }

    async refreshWizardState() {
        const app = this.app;
        let state = null;
        try {
            state = await app.api('GET', `/api/chat/document-sessions/${app.currentSessionId}/wizard-state`);
        } catch { /* keep the current rail */ }
        if (!state) return;

        // Re-render the rail only; navigation is explicit.
        const hadFields = !!app.currentSectionFields;
        if (!hadFields) app.currentSectionFields = { _placeholder: true };
        app._suppressNextSectionNav = true;
        app.renderWizard(state);
        app._suppressNextSectionNav = false;
        if (!hadFields) app.currentSectionFields = null;
    }

    decorateWizard() {
        $('#gcBackToChatBtn').remove();
        if (this.modes[this.app.currentSessionId] !== 'conversation') return;
        $('#wizardRail .wizard-rail-header').append(
            '<button type="button" class="btn btn-sm btn-outline-primary w-100 mt-2" id="gcBackToChatBtn">' +
            '<i class="fas fa-comments me-1" aria-hidden="true"></i>العودة للمحادثة</button>');
    }

    decorateSection(sectionFields) {
        this.sectionChatCode = (sectionFields?.sectionCode || '').toUpperCase() || null;
        if ($('#tabBtnSectionChat').hasClass('active')) this.onSectionChatShown();

        const sessionId = this.app.currentSessionId;
        if (this.modes[sessionId] !== 'conversation' || sessionId !== this.sessionId) return;
        const section = this.sections.find(s => s.sectionId === sectionFields?.sectionId);
        if (section?.status !== 'built') return;

        const panel = $('#inputTabPanel');
        if (panel.find('.gc-built-banner').length) return;
        panel.prepend(
            '<div class="gc-built-banner" role="note">' +
            '<i class="fas fa-magic" aria-hidden="true"></i>' +
            '<span>تمت تعبئة هذا القسم من المحادثة — راجع المحتوى وعدّله ثم احفظ.</span>' +
            '<button type="button" class="btn btn-sm btn-link gc-back-to-chat">العودة للمحادثة</button>' +
            '</div>');
    }

    async afterSectionSubmit(sectionId) {
        const app = this.app;
        const sessionId = app.currentSessionId;
        if (this.modes[sessionId] !== 'conversation') return;

        const state = app.wizardState;
        if (state?.sections?.find(s => s.sectionId === sectionId)?.status !== 'complete') return; // submit failed

        // Resumed straight into the wizard: the chat's section list was never loaded, so load it before deciding
        // whether the next section is already built (otherwise every save bounces the analyst back to the chat).
        if (!this.sections.length || this.sessionId !== sessionId) {
            try {
                const chatState = await app.api('GET', `/api/conversation/${sessionId}`);
                if (chatState) {
                    this.sessionId = sessionId;
                    this.projectName = chatState.projectName;
                    this.updateSections(chatState.sections, chatState.currentSectionCode);
                }
            } catch {
                // Without chat state, returning to the chat below is the safe default.
            }
        }

        if (sessionId === this.sessionId) this.patchSection(sessionId, this.sections.find(s => s.sectionId === sectionId)?.code, { wizardStatus: 'complete' });

        const next = state.sections[state.currentSectionIndex];
        const nextView = next && this.sections.find(s => s.sectionId === next.sectionId);
        // Keep reviewing when the next section is already built or already started.
        if (nextView && (this.isDone(nextView) || nextView.wizardStatus !== 'not_started')) return;

        const chatWorkLeft = this.sections.some(s => !this.isDone(s));
        app.showToast(chatWorkLeft
            ? 'حُفظ القسم. لنكمل الحديث مع خبير التحليل عن القسم التالي.'
            : 'حُفظ القسم. جميع الأقسام جاهزة، ويمكنك توليد الوثيقة الآن.', 'success');
        await this.open(sessionId);
    }

    generateDocument() {
        if (!this.sessionId) return;
        this.app.currentSessionId = this.sessionId;
        this.app.generateDocument();
    }

    // ── Section chat tab ─────────────────────────────────────────────────────

    async onSectionChatShown() {
        const app = this.app;
        if (!this._editorsVisible) {
            this._editorsVisible = { process: $('#processEditor').is(':visible'), uc: $('#ucEditor').is(':visible') };
        }
        $('#processEditor, #ucEditor').hide();

        const sectionFields = app.currentSectionFields;
        const code = (sectionFields?.sectionCode || '').toUpperCase();
        const v = this.view('section');
        v.messages.empty();
        v.quick.empty();
        $('#scSectionName').text(sectionFields?.sectionName || '');

        if (!app.currentSessionId || !code) {
            v.input.prop('disabled', true);
            this.appendNotice('section', 'افتح قسماً أولاً لبدء المحادثة حوله.');
            return;
        }
        v.input.prop('disabled', false);
        this.sectionChatCode = code;

        try {
            const state = await app.api('GET', `/api/conversation/${app.currentSessionId}?scope=section&sectionCode=${encodeURIComponent(code)}`);
            if (this.sectionChatCode !== code) return;
            const messages = state?.messages || [];
            if (!messages.length) {
                this.appendNotice('section', `هنا نناقش قسم «${sectionFields.sectionName}» فقط. اطلب إضافة محتوى أو تحسين صياغة، وسأجهز لك صياغة مقترحة تطبقها بنفسك.`);
            }
            messages.forEach(m => this.appendMessage('section', m));
            this.renderQuickReplies('section', this.lastAssistant(messages));
            this.scrollToEnd('section');
        } catch (e) {
            this.renderError('section', e, () => this.onSectionChatShown());
        }
    }

    onSectionChatHidden(e) {
        const visible = this._editorsVisible;
        this._editorsVisible = null;
        if (!visible || e?.relatedTarget?.id !== 'tabBtnInput') return;
        if (visible.process) $('#processEditor').show();
        if (visible.uc) $('#ucEditor').show();
    }

    /** Puts a proposal into the open section form (keeping other unsaved edits); nothing is saved until the BA saves. */
    applyProposal(proposal) {
        const app = this.app;
        const sectionFields = app.currentSectionFields;
        if (!sectionFields?.fields || !proposal.fieldId) {
            app.showToast('افتح القسم في المحرر أولاً لتطبيق الصياغة.', 'info');
            return false;
        }
        const field = sectionFields.fields.find(f => f.fieldId === proposal.fieldId);
        if (!field) {
            app.showToast('هذا الحقل ليس في القسم المفتوح حالياً.', 'info');
            return false;
        }

        const values = this.collectFormValues(sectionFields.sectionId);
        values[proposal.fieldId] = proposal.value;
        app.sectionFieldValues[sectionFields.sectionId] = values;
        field.currentValue = proposal.value;

        app.switchTab('input');
        app.renderSectionForm(sectionFields);

        const target = document.querySelector(`.field-wrapper[data-field-id="${proposal.fieldId}"]`);
        if (target) {
            target.scrollIntoView({ behavior: 'smooth', block: 'center' });
            target.classList.add('gc-field-flash');
            setTimeout(() => target.classList.remove('gc-field-flash'), 2000);
        }
        app.showToast(`طُبّقت الصياغة على حقل «${app.escapeHtml(field.displayName)}». احفظ القسم لتثبيتها.`, 'success');
        return true;
    }

    /** Same collection rules as DocumentGeneratorApp.submitSection. */
    collectFormValues(sectionId) {
        const values = {};
        $(`.section-fields-form[data-section-id="${sectionId}"]`).find('.field-input').each((_, el) => {
            const $el = $(el);
            const fieldId = $el.data('field-id');
            if (!fieldId) return;
            if ($el.is('[type=checkbox]') && !$el.closest('.field-options-group').length) {
                values[fieldId] = $el.is(':checked') ? 'true' : 'false';
            } else if ($el.is('[type=checkbox], [type=radio]')) {
                if ($el.is(':checked')) values[fieldId] = $el.val();
            } else {
                values[fieldId] = $el.val() || '';
            }
        });
        return values;
    }

    // ── Small helpers ────────────────────────────────────────────────────────

    scrollToEnd(viewName) {
        const el = this.view(viewName).messages[0];
        if (el) el.scrollTop = el.scrollHeight;
    }

    autoGrow(textarea) {
        if (!textarea) return;
        textarea.style.height = 'auto';
        textarea.style.height = `${Math.min(textarea.scrollHeight, 160)}px`;
    }
}

$(function () {
    const attach = () => {
        if (!window.documentApp) {
            setTimeout(attach, 50);
            return;
        }
        if (!window.gatheringChat) window.gatheringChat = new GatheringChat(window.documentApp);
    };
    attach();
});
