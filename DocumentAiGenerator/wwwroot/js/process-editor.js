// wwwroot/js/process-editor.js - Process and Activity Management (US1, US3)
class ProcessEditor {
    constructor(app) {
        this.app = app;
        this.currentSessionId = null;
        this.processes = [];
        this.currentProcessId = null;
        this.activities = {};
        this.expandedActivityId = null;
    }

    // Initialize editor for a session
    async initialize(sessionId) {
        this.currentSessionId = sessionId;
        await this.loadProcesses();
        this.bindEvents();
    }

    bindEvents() {
        // All click handlers use global function wrappers (bottom of file)
        // that delegate to window.processEditorApp — no separate event delegation needed.

        // Tab / Enter keyboard navigation inside screen-field rows
        document.addEventListener('keydown', (e) => {
            const cell = e.target.closest('.sf-cell');
            if (!cell) return;

            const row = cell.closest('tr');
            const tbody = row?.closest('tbody.screen-fields-body');
            if (!row || !tbody) return;

            if (e.key === 'Tab') {
                e.preventDefault();
                const cells = Array.from(row.querySelectorAll('.sf-cell'));
                const idx   = cells.indexOf(cell);
                if (!e.shiftKey && idx < cells.length - 1) {
                    cells[idx + 1].focus();
                } else if (e.shiftKey && idx > 0) {
                    cells[idx - 1].focus();
                } else if (!e.shiftKey) {
                    // Last cell → move to first cell of next row or add new row
                    const nextRow = row.nextElementSibling;
                    if (nextRow) {
                        nextRow.querySelector('.sf-cell')?.focus();
                    } else {
                        const addBtn = row.closest('[id^="actFields-"]')?.querySelector('.btn-outline-primary');
                        if (addBtn) addBtn.click();
                    }
                }
            } else if (e.key === 'Enter') {
                e.preventDefault();
                const cells = Array.from(row.querySelectorAll('.sf-cell'));
                if (cells.indexOf(cell) === cells.length - 1) {
                    // Enter on last cell → add new row
                    const addBtn = row.closest('[id^="actFields-"]')?.querySelector('.btn-outline-primary');
                    if (addBtn) addBtn.click();
                }
            }
        });

        // Inject screen-field styles once
        if (!document.getElementById('sf-styles')) {
            const style = document.createElement('style');
            style.id = 'sf-styles';
            style.textContent = `
.sf-table { border-collapse: collapse; }
.sf-table th { font-size: 0.78rem; font-weight: 600; color: #6c757d; padding: 4px 6px; border-bottom: 2px solid #dee2e6; }
.sf-cell { display: block; min-height: 1.4em; padding: 3px 6px; border-radius: 4px; outline: none; font-size: 0.85rem; white-space: pre-wrap; word-break: break-word; }
.sf-cell:focus { background: #f0f4ff; box-shadow: 0 0 0 2px #6366f1; }
.sf-cell:empty:before { content: attr(data-col); color: #adb5bd; }
.sf-pills { display: flex; flex-wrap: wrap; gap: 3px; }
.sf-pill { padding: 2px 7px; font-size: 0.72rem; border: 1px solid #ced4da; border-radius: 20px; background: #f8f9fa; color: #495057; cursor: pointer; transition: all .15s; }
.sf-pill:hover { border-color: #6366f1; color: #6366f1; }
.sf-pill-active { background: #6366f1; border-color: #6366f1; color: #fff !important; }
.sf-mand-btn { padding: 2px 8px; font-size: 0.72rem; border: 1px solid #ced4da; border-radius: 4px; background: #f8f9fa; color: #6c757d; cursor: pointer; transition: all .15s; white-space: nowrap; }
.sf-mand-on { background: #198754; border-color: #198754; color: #fff; }
.sf-row-actions { display: flex; gap: 2px; justify-content: center; }
.sf-act-btn { padding: 2px 5px; font-size: 0.72rem; border: 1px solid transparent; border-radius: 3px; background: transparent; color: #6c757d; cursor: pointer; transition: all .12s; }
.sf-act-btn:hover { background: #f0f4ff; border-color: #6366f1; color: #6366f1; }
.sf-act-del:hover { background: #fff0f0; border-color: #dc3545; color: #dc3545; }
@keyframes sfEnter { from { opacity: 0; transform: translateY(-6px); } to { opacity: 1; transform: none; } }
.sf-row-enter { animation: sfEnter .18s ease-out; }
.sf-table-wrap { overflow-x: auto; }`;
            document.head.appendChild(style);
        }
    }

    // ── Process CRUD ─────────────────────────────────────────────────────────
    async loadProcesses() {
        if (!this.currentSessionId) return;

        try {
            const result = await this.app.api('GET', `/api/processes/${this.currentSessionId}`);
            if (result?.success) {
                this.processes = result.data || [];
                this.renderProcessList();
            }
        } catch (error) {
            console.error('Error loading processes:', error);
            this.app.showError('فشل تحميل إجراءات العمل');
        }
    }

    renderProcessList() {
        const container = document.getElementById('processList');
        if (!container) return;

        if (this.processes.length === 0) {
            container.innerHTML = `
                <div class="text-center text-muted py-5" id="noProcessesMessage">
                    <i class="fas fa-folder-open fa-3x mb-3"></i>
                    <p>لا توجد إجراءات عمل بعد. أضف الإجراء الأول.</p>
                </div>`;
            // Note: #processEditor visibility is managed by the parent app
            // (_renderProcessesSection shows it, renderSectionForm/renderSectionReadonly hides it)
            return;
        }

        document.getElementById('noProcessesMessage')?.remove();

        container.innerHTML = this.processes.map((p, index) => `
            <div class="process-item card mb-3 shadow-sm" data-process-id="${p.id}">
                <div class="card-header d-flex justify-content-between align-items-center bg-light">
                    <div class="d-flex align-items-center">
                        <span class="process-code badge bg-primary me-2">PROC-${String(index + 1).padStart(3, '0')}</span>
                        <h5 class="mb-0 process-title">${this.escapeHtml(p.title) || 'بدون عنوان'}</h5>
                    </div>
                    <div class="btn-group" role="group">
                        <button type="button" class="btn btn-sm btn-outline-primary" onclick="toggleProcessActivities(${p.id})">
                            <i class="fas fa-chevron-${this.activities[p.id] ? 'up' : 'down'}"></i>
                        </button>
                        <button type="button" class="btn btn-sm btn-outline-secondary" onclick="editProcessTitle(${p.id})">
                            <i class="fas fa-edit"></i>
                        </button>
                        <button type="button" class="btn btn-sm btn-outline-primary" onclick="addNewActivity(${p.id})">
                            <i class="fas fa-plus"></i> نشاط
                        </button>
                        <button type="button" class="btn btn-sm btn-outline-danger" onclick="deleteProcess(${p.id})">
                            <i class="fas fa-trash"></i>
                        </button>
                    </div>
                </div>
                <div class="process-body card-body" style="display: ${this.activities[p.id] ? 'block' : 'none'}">
                    <p class="text-muted mb-3">${this.escapeHtml(p.description) || 'لا يوجد وصف'}</p>

                    <!-- Activities List -->
                    <div class="activities-container" id="activities-${p.id}">
                        ${this.renderActivities(p.id)}
                    </div>
                </div>
            </div>
        `).join('');
    }

    renderActivities(processId) {
        const activities = this.activities[processId] || [];
        if (activities.length === 0) {
            return `
                <div class="text-center text-muted py-3">
                    <i class="fas fa-tasks fa-2x mb-2"></i>
                    <p>لا توجد أنشطة بعد. أضف النشاط الأول.</p>
                </div>`;
        }

        return activities.map((a, idx) => `
            <div class="activity-item card mb-2 border-start border-4 border-primary" data-activity-id="${a.id}">
                <div class="card-body py-2">
                    <div class="d-flex justify-content-between align-items-center">
                        <div class="d-flex align-items-center">
                            <span class="activity-code badge bg-secondary me-2">${this.escapeHtml(a.activityCode) || `ACT-${String(idx + 1).padStart(3, '0')}`}</span>
                            <span class="activity-title fw-bold">${this.escapeHtml(a.title)}</span>
                            <span class="text-muted mx-2">|</span>
                            <span class="activity-role text-muted">الدور: ${this.escapeHtml(a.role)}</span>
                        </div>
                        <div class="btn-group" role="group">
                            <button type="button" class="btn btn-sm btn-outline-primary" onclick="expandActivity(${a.id})">
                                <i class="fas fa-expand"></i>
                            </button>
                            <button type="button" class="btn btn-sm btn-outline-success" onclick="regenerateActivity(${a.id})">
                                <i class="fas fa-magic"></i>
                            </button>
                            <button type="button" class="btn btn-sm btn-outline-danger" onclick="deleteActivity(${a.id})">
                                <i class="fas fa-trash"></i>
                            </button>
                        </div>
                    </div>
                    <div class="activity-summary mt-2 text-muted small">
                        <span class="me-3"><i class="fas fa-inbox"></i> المدخلات: ${this.escapeHtml(a.inputs)}</span>
                        <span><i class="fas fa-paper-plane"></i> المخرجات: ${this.escapeHtml(a.outputs)}</span>
                    </div>
                </div>
            </div>
        `).join('');
    }

    async addNewProcess() {
        const title = prompt('أدخل عنوان إجراء العمل:');
        if (!title) return;

        try {
            const result = await this.app.api('POST', '/api/processes', {
                sessionId: this.currentSessionId,
                title: title
            });

            if (result?.success) {
                await this.loadProcesses();
                this.app.showSuccess('تم إضافة إجراء العمل بنجاح');
            }
        } catch (error) {
            console.error('Error creating process:', error);
            this.app.showError('فشل إضافة إجراء العمل');
        }
    }

    async deleteProcess(processId) {
        if (!confirm('هل أنت متأكد من حذف إجراء العمل وجميع أنشطته؟')) return;

        try {
            const result = await this.app.api('DELETE', `/api/processes/${processId}`);
            if (result?.success) {
                await this.loadProcesses();
                this.app.showSuccess('تم حذف إجراء العمل بنجاح');
            }
        } catch (error) {
            console.error('Error deleting process:', error);
            this.app.showError('فشل حذف إجراء العمل');
        }
    }

    // ── Activity CRUD ────────────────────────────────────────────────────────
    async loadActivities(processId) {
        try {
            const result = await this.app.api('GET', `/api/processes/${processId}/activities`);
            if (result?.success) {
                this.activities[processId] = result.data || [];
                return this.activities[processId];
            }
            return [];
        } catch (error) {
            console.error('Error loading activities:', error);
            return [];
        }
    }

    async addNewActivity(processId) {
        const title = prompt('أدخل عنوان النشاط:');
        if (!title) return;

        const role = prompt('أدخل الدور المسؤول عن النشاط:') || 'غير محدد';

        try {
            const result = await this.app.api('POST', `/api/processes/${processId}/activities`, {
                title: title,
                role: role
            });

            if (result?.success) {
                await this.loadActivities(processId);
                this.renderProcessList();
                this.app.showSuccess('تم إضافة النشاط بنجاح');
            }
        } catch (error) {
            console.error('Error creating activity:', error);
            this.app.showError('فشل إضافة النشاط');
        }
    }

    async deleteActivity(activityId) {
        if (!confirm('هل أنت متأكد من حذف هذا النشاط وجميع بياناته المرتبطة؟')) return;

        try {
            const result = await this.app.api('DELETE', `/api/processes/activity/${activityId}`);
            if (result?.success) {
                // Reload parent process activities
                const processId = this.findProcessIdForActivity(activityId);
                if (processId) {
                    await this.loadActivities(processId);
                    this.renderProcessList();
                }
                this.app.showSuccess('تم حذف النشاط بنجاح');
            }
        } catch (error) {
            console.error('Error deleting activity:', error);
            this.app.showError('فشل حذف النشاط');
        }
    }

    async regenerateActivity(activityId) {
        try {
            this.app.showSuccess('جاري إعادة توليد النشاط بالذكاء الاصطناعي... قد يستغرق دقيقة');
            const result = await this.app.api('POST', `/api/processes/activity/${activityId}/regenerate`);
            if (result?.success) {
                // Refresh activities from REST response and re-render
                const processId = this.findProcessIdForActivity(activityId);
                if (processId) {
                    await this.loadActivities(processId);
                    this.renderProcessList();
                }
                this.app.showSuccess('تم إعادة توليد النشاط بنجاح');
            } else {
                this.app.showError(result?.error || 'فشل إعادة توليد النشاط');
            }
        } catch (error) {
            console.error('Error regenerating activity:', error);
            const msg = error?.message || '';
            if (msg.includes('fetch') || msg.includes('network') || msg.includes('Failed')) {
                this.app.showError('فشل الاتصال بخدمة الذكاء الاصطناعي (N8n) — تأكد من تشغيل الخدمة');
            } else {
                this.app.showError('فشل توليد النشاط: ' + (msg || 'خطأ غير متوقع'));
            }
        }
    }

    async saveActivity(activityId) {
        // Prefer full editor if open, fall back to inline card
        const activityCard = document.querySelector(`.activity-full-editor[data-activity-id="${activityId}"]`)
                          || document.querySelector(`[data-activity-id="${activityId}"]`);
        if (!activityCard) return;

        try {
            // Gather data from form
            const description = activityCard.querySelector('[data-field="description"]')?.value || '';
            const inputs = activityCard.querySelector('[data-field="inputs"]')?.value || '';
            const outputs = activityCard.querySelector('[data-field="outputs"]')?.value || '';

            // Business rules
            const rules = [];
            activityCard.querySelectorAll('.business-rule-item').forEach(ruleEl => {
                rules.push({
                    ruleCode: ruleEl.querySelector('.input-group-text')?.textContent || '',
                    ruleText: ruleEl.querySelector('input')?.value || ''
                });
            });

            // Screen fields (pill-based contenteditable UX)
            const fields = [];
            activityCard.querySelectorAll('.screen-fields-body tr').forEach(fieldEl => {
                const cell = (col) => fieldEl.querySelector(`.sf-cell[data-col="${col}"]`)?.textContent?.trim() || '';
                const activeType = fieldEl.querySelector('.sf-pill-active')?.dataset?.type || 'Text';
                const isMandatory = fieldEl.querySelector('.sf-mand-btn')?.classList.contains('sf-mand-on') ?? true;
                fields.push({
                    fieldCode:  cell('fieldCode'),
                    fieldTitle: cell('fieldTitle'),
                    fieldType:  activeType,
                    isMandatory,
                    notes:      cell('notes')
                });
            });

            // System messages
            const messages = [];
            activityCard.querySelectorAll('.system-message-item').forEach(msgEl => {
                messages.push({
                    messageCode: msgEl.querySelector('.input-group-text:first-child')?.textContent || '',
                    messageText: msgEl.querySelector('input')?.value || '',
                    messageType: msgEl.querySelector('.badge')?.className.includes('bg-success') ? 'Success' :
                                 msgEl.querySelector('.badge')?.className.includes('bg-danger') ? 'Error' :
                                 msgEl.querySelector('.badge')?.className.includes('bg-warning') ? 'Warning' : 'Info'
                });
            });

            // Update activity
            await this.app.api('PUT', `/api/processes/activity/${activityId}`, {
                description, inputs, outputs
            });

            // Update child entities
            if (rules.length > 0) {
                await this.app.api('PUT', `/api/processes/activity/${activityId}/business-rules`, { rules });
            }
            if (fields.length > 0) {
                await this.app.api('PUT', `/api/processes/activity/${activityId}/screen-fields`, { fields });
            }
            if (messages.length > 0) {
                await this.app.api('PUT', `/api/processes/activity/${activityId}/system-messages`, { messages });
            }

            this.app.showSuccess('تم حفظ النشاط بنجاح');
        } catch (error) {
            console.error('Error saving activity:', error);
            this.app.showError('فشل حفظ النشاط');
        }
    }

    // ── Business Rules Management ────────────────────────────────────────────
    addBusinessRule(btn) {
        const container = btn.closest('.business-rules-container');
        if (!container) return;

        const ruleCode = `BR-${container.querySelectorAll('.business-rule-item').length + 1}`;
        const ruleHtml = `
            <div class="input-group mb-2 business-rule-item">
                <span class="input-group-text text-muted">${ruleCode}</span>
                <input type="text" class="form-control" placeholder="نص قاعدة العمل..." />
                <button type="button" class="btn btn-outline-danger" onclick="removeBusinessRule(this)">
                    <i class="fas fa-trash"></i>
                </button>
            </div>`;

        container.insertAdjacentHTML('beforeend', ruleHtml);
    }

    removeBusinessRule(btn) {
        btn.closest('.business-rule-item')?.remove();
    }

    // ── Screen Fields Management ─────────────────────────────────────────────
    _sfRowHtml(f = {}) {
        const types = [
            { val: 'Text',     ar: 'نص' },
            { val: 'Number',   ar: 'رقم' },
            { val: 'Date',     ar: 'تاريخ' },
            { val: 'Dropdown', ar: 'قائمة' },
            { val: 'File',     ar: 'ملف' },
            { val: 'Button',   ar: 'زر' },
        ];
        const cur = f.fieldType || 'Text';
        const pills = types.map(t =>
            `<button type="button" class="sf-pill${t.val === cur ? ' sf-pill-active' : ''}" data-type="${t.val}"
                onclick="this.closest('tr').querySelectorAll('.sf-pill').forEach(p=>p.classList.remove('sf-pill-active'));this.classList.add('sf-pill-active')"
            >${t.ar}</button>`
        ).join('');
        const mand = f.isMandatory !== false;
        return `<tr class="sf-row-enter" data-field-id="${f.id || 'new'}">
            <td><span class="sf-cell" contenteditable="true" data-col="fieldCode" dir="ltr">${this.escapeHtml(f.fieldCode || '')}</span></td>
            <td><span class="sf-cell" contenteditable="true" data-col="fieldTitle">${this.escapeHtml(f.fieldTitle || '')}</span></td>
            <td class="sf-type-cell"><div class="sf-pills">${pills}</div></td>
            <td class="text-center">
                <button type="button" class="sf-mand-btn${mand ? ' sf-mand-on' : ''}"
                    onclick="this.classList.toggle('sf-mand-on')"
                    title="${mand ? 'إلزامي' : 'اختياري'}">${mand ? 'إلزامي' : 'اختياري'}</button>
            </td>
            <td><span class="sf-cell" contenteditable="true" data-col="notes">${this.escapeHtml(f.notes || '')}</span></td>
            <td class="sf-row-actions">
                <button type="button" class="sf-act-btn" title="أعلى" onclick="this.closest('tr').previousElementSibling?.before(this.closest('tr'))"><i class="fas fa-chevron-up"></i></button>
                <button type="button" class="sf-act-btn" title="أسفل" onclick="this.closest('tr').nextElementSibling?.after(this.closest('tr'))"><i class="fas fa-chevron-down"></i></button>
                <button type="button" class="sf-act-btn sf-act-del" title="حذف" onclick="removeScreenField(this)"><i class="fas fa-times"></i></button>
            </td>
        </tr>`;
    }

    addScreenField(btn) {
        const tbody = btn.closest('.mb-3')?.querySelector('.screen-fields-body')
                   || btn.closest('[id^="actFields-"]')?.querySelector('.screen-fields-body');
        if (!tbody) return;
        tbody.insertAdjacentHTML('beforeend', this._sfRowHtml());
        // Auto-focus the first cell of the new row
        const newRow = tbody.querySelector('tr:last-child');
        requestAnimationFrame(() => {
            const cell = newRow?.querySelector('.sf-cell[data-col="fieldCode"]');
            if (cell) { cell.focus(); window.getSelection()?.selectAllChildren(cell); }
        });
    }

    removeScreenField(btn) {
        btn.closest('tr')?.remove();
    }

    // ── System Messages Management ───────────────────────────────────────────
    addSystemMessage(btn) {
        const container = btn.closest('.system-messages-container');
        if (!container) return;

        const msgCode = `MSG-${container.querySelectorAll('.system-message-item').length + 1}`;
        const msgHtml = `
            <div class="input-group mb-2 system-message-item">
                <span class="input-group-text text-muted">${msgCode}</span>
                <span class="input-group-text">
                    <span class="badge bg-info">معلومات</span>
                </span>
                <input type="text" class="form-control" placeholder="نص الرسالة..." />
                <button type="button" class="btn btn-outline-danger" onclick="removeSystemMessage(this)">
                    <i class="fas fa-trash"></i>
                </button>
            </div>`;

        container.insertAdjacentHTML('beforeend', msgHtml);
    }

    removeSystemMessage(btn) {
        btn.closest('.system-message-item')?.remove();
    }

    // ── Utility Methods ──────────────────────────────────────────────────────
    getProcessIdFromElement(element) {
        const processCard = element.closest('[data-process-id]');
        return processCard?.dataset?.processId ? parseInt(processCard.dataset.processId) : null;
    }

    getActivityIdFromElement(element) {
        const activityCard = element.closest('[data-activity-id]');
        return activityCard?.dataset?.activityId ? parseInt(activityCard.dataset.activityId) : null;
    }

    findProcessIdForActivity(activityId) {
        for (const [processId, activities] of Object.entries(this.activities)) {
            if (activities.some(a => a.id === activityId)) {
                return parseInt(processId);
            }
        }
        return null;
    }

    escapeHtml(text) {
        if (!text) return '';
        const div = document.createElement('div');
        div.textContent = text;
        return div.innerHTML;
    }
}

// Global functions for onclick handlers
function toggleProcessActivities(processId) {
    const app = window.processEditorApp;
    if (!app) return;

    const body = document.querySelector(`[data-process-id="${processId}"] .process-body`);
    if (body) {
        const isVisible = body.style.display !== 'none';
        body.style.display = isVisible ? 'none' : 'block';
        if (!isVisible) {
            app.loadActivities(processId).then(() => app.renderProcessList());
        }
    }
}

function expandActivity(activityId) {
    const app = window.processEditorApp;
    if (!app) return;

    // Find activity data
    const processId = app.findProcessIdForActivity(activityId);
    const activities = app.activities[processId] || [];
    const activity = activities.find(a => a.id === activityId);
    if (!activity) return;

    // Hide process list and header, show full-width activity editor
    const editor = document.getElementById('processEditor');
    if (!editor) return;

    const esc = (v) => app.escapeHtml(v);

    // Store original content reference
    const header = editor.querySelector('.process-header');
    const list = document.getElementById('processList');
    const navActions = editor.querySelector('.process-nav-actions');
    if (header) header.style.display = 'none';
    if (list) list.style.display = 'none';
    if (navActions) navActions.style.display = 'none';

    // Remove existing full editor if any
    editor.querySelector('.activity-full-editor')?.remove();

    const fullEditorHtml = `
        <div class="activity-full-editor" data-activity-id="${activityId}" style="padding: 8px 0;">
            <div class="d-flex justify-content-between align-items-center mb-3 pb-2 border-bottom">
                <div class="d-flex align-items-center gap-2">
                    <button class="btn btn-sm btn-outline-secondary" onclick="closeActivityEditor()">
                        <i class="fas fa-arrow-right me-1"></i>رجوع
                    </button>
                    <h5 class="mb-0">
                        <span class="badge bg-secondary me-2">${esc(activity.activityCode || 'ACT')}</span>
                        ${esc(activity.title)}
                        <small class="text-muted fw-normal me-2">| الدور: ${esc(activity.role)}</small>
                    </h5>
                </div>
                <button class="btn btn-primary btn-sm" onclick="saveActivityFromPanel(${activityId})">
                    <i class="fas fa-save me-1"></i>حفظ النشاط
                </button>
            </div>

            <ul class="nav nav-tabs mb-3" role="tablist">
                <li class="nav-item"><a class="nav-link active" data-bs-toggle="tab" href="#actDetail-${activityId}"><i class="fas fa-info-circle me-1"></i>التفاصيل</a></li>
                <li class="nav-item"><a class="nav-link" data-bs-toggle="tab" href="#actRules-${activityId}"><i class="fas fa-gavel me-1"></i>قواعد العمل</a></li>
                <li class="nav-item"><a class="nav-link" data-bs-toggle="tab" href="#actFields-${activityId}"><i class="fas fa-desktop me-1"></i>حقول الشاشة</a></li>
                <li class="nav-item"><a class="nav-link" data-bs-toggle="tab" href="#actMessages-${activityId}"><i class="fas fa-comment me-1"></i>رسائل النظام</a></li>
            </ul>

            <div class="tab-content" style="min-height: 300px;">
                <div class="tab-pane fade show active" id="actDetail-${activityId}">
                    <div class="mb-3">
                        <label class="form-label fw-bold">الوصف</label>
                        <textarea class="form-control" data-field="description" rows="5" placeholder="وصف تفصيلي للنشاط...">${esc(activity.description)}</textarea>
                    </div>
                    <div class="row mb-3">
                        <div class="col-md-6">
                            <label class="form-label fw-bold">المدخلات</label>
                            <textarea class="form-control" data-field="inputs" rows="3" placeholder="المدخلات المطلوبة...">${esc(activity.inputs)}</textarea>
                        </div>
                        <div class="col-md-6">
                            <label class="form-label fw-bold">المخرجات</label>
                            <textarea class="form-control" data-field="outputs" rows="3" placeholder="المخرجات المتوقعة...">${esc(activity.outputs)}</textarea>
                        </div>
                    </div>
                </div>

                <div class="tab-pane fade" id="actRules-${activityId}">
                    <div class="business-rules-container">
                        ${(activity.businessRules || []).map(r => `
                            <div class="input-group mb-2 business-rule-item">
                                <span class="input-group-text text-muted">${esc(r.ruleCode)}</span>
                                <input type="text" class="form-control" value="${esc(r.ruleText)}" placeholder="نص قاعدة العمل..." />
                                <button type="button" class="btn btn-outline-danger" onclick="removeBusinessRule(this)"><i class="fas fa-trash"></i></button>
                            </div>`).join('')}
                    </div>
                    <button type="button" class="btn btn-sm btn-outline-primary mt-2" onclick="addBusinessRule(this)"><i class="fas fa-plus me-1"></i>إضافة قاعدة</button>
                </div>

                <div class="tab-pane fade" id="actFields-${activityId}">
                    <div class="sf-table-wrap mb-2">
                        <table class="table table-sm sf-table">
                            <thead><tr>
                                <th style="width:13%">الرمز</th>
                                <th style="width:25%">العنوان</th>
                                <th style="width:28%">النوع</th>
                                <th style="width:10%">إلزامي</th>
                                <th>ملاحظات</th>
                                <th style="width:7%"></th>
                            </tr></thead>
                            <tbody class="screen-fields-body">
                                ${(activity.screenFields || []).map(f => app._sfRowHtml(f)).join('')}
                            </tbody>
                        </table>
                    </div>
                    <button type="button" class="btn btn-sm btn-outline-primary" onclick="addScreenField(this)"><i class="fas fa-plus me-1"></i>إضافة حقل</button>
                </div>

                <div class="tab-pane fade" id="actMessages-${activityId}">
                    <div class="system-messages-container">
                        ${(activity.systemMessages || []).map(m => `
                            <div class="input-group mb-2 system-message-item">
                                <span class="input-group-text text-muted">${esc(m.messageCode)}</span>
                                <span class="input-group-text"><span class="badge bg-info">${esc(m.messageType)}</span></span>
                                <input type="text" class="form-control" value="${esc(m.messageText)}" placeholder="نص الرسالة..." />
                                <button type="button" class="btn btn-outline-danger" onclick="removeSystemMessage(this)"><i class="fas fa-trash"></i></button>
                            </div>`).join('')}
                    </div>
                    <button type="button" class="btn btn-sm btn-outline-primary mt-2" onclick="addSystemMessage(this)"><i class="fas fa-plus me-1"></i>إضافة رسالة</button>
                </div>
            </div>
        </div>`;

    editor.insertAdjacentHTML('afterbegin', fullEditorHtml);
}

function closeActivityEditor() {
    const editor = document.getElementById('processEditor');
    if (!editor) return;

    // Remove full editor
    editor.querySelector('.activity-full-editor')?.remove();

    // Restore process list and header
    const header = editor.querySelector('.process-header');
    const list = document.getElementById('processList');
    const navActions = editor.querySelector('.process-nav-actions');
    if (header) header.style.display = '';
    if (list) list.style.display = '';
    if (navActions) navActions.style.display = '';
}

function saveActivityFromPanel(activityId) {
    const app = window.processEditorApp;
    if (app) app.saveActivity(activityId);
}

function deleteActivity(activityId) {
    const app = window.processEditorApp;
    if (app) app.deleteActivity(activityId);
}

function regenerateActivity(activityId) {
    const app = window.processEditorApp;
    if (app) app.regenerateActivity(activityId);
}

function addBusinessRule(btn) {
    const app = window.processEditorApp;
    if (app) app.addBusinessRule(btn);
}

function removeBusinessRule(btn) {
    const app = window.processEditorApp;
    if (app) app.removeBusinessRule(btn);
}

function addScreenField(btn) {
    const app = window.processEditorApp;
    if (app) app.addScreenField(btn);
}

function removeScreenField(btn) {
    const app = window.processEditorApp;
    if (app) app.removeScreenField(btn);
}

function addSystemMessage(btn) {
    const app = window.processEditorApp;
    if (app) app.addSystemMessage(btn);
}

function removeSystemMessage(btn) {
    const app = window.processEditorApp;
    if (app) app.removeSystemMessage(btn);
}

function addNewProcess() {
    const app = window.processEditorApp;
    if (app) app.addNewProcess();
}

function deleteProcess(processId) {
    const app = window.processEditorApp;
    if (app) app.deleteProcess(processId);
}

function addNewActivity(processId) {
    const app = window.processEditorApp;
    if (app) app.addNewActivity(processId);
}

function editProcessTitle(processId) {
    const app = window.processEditorApp;
    if (!app) return;

    const process = app.processes.find(p => p.id === processId);
    if (!process) return;

    const newTitle = prompt('تعديل العنوان:', process.title);
    if (newTitle && newTitle !== process.title) {
        window.documentApp.api('PUT', `/api/processes/${processId}`, { title: newTitle })
            .then(() => app.loadProcesses());
    }
}

// Initialize on document ready
document.addEventListener('DOMContentLoaded', () => {
    if (window.documentApp && typeof ProcessEditor !== 'undefined') {
        window.processEditorApp = new ProcessEditor(window.documentApp);
    }
});
