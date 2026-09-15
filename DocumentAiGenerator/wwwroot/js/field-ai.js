// wwwroot/js/field-ai.js - AI Field Enhancement with Context Awareness
class FieldAiEnhancer {
    constructor(app) {
        this.app = app;
        this.processingFields = new Set();
        this.suggestions = new Map(); // fieldCode -> suggestion data
    }

    /**
     * Enhance a field using AI with context from previously completed fields
     */
    async enhanceField(fieldCode) {
        if (this.processingFields.has(fieldCode)) {
            return; // Already processing
        }

        const fieldContainer = document.querySelector(`[data-field-code="${fieldCode}"]`);
        if (!fieldContainer) return;

        const fieldId = fieldContainer.dataset.fieldId;
        const input = fieldContainer.querySelector('.field-input');
        if (!input) return;

        const currentValue = input.value.trim();
        if (!currentValue) {
            this.app.showError('الرجاء إدخال نص للتحسين');
            return;
        }

        this.processingFields.add(fieldCode);
        this.showProcessingIndicator(fieldCode, true);
        this.hideSuggestion(fieldCode);

        try {
            // Get field metadata
            const fieldElement = fieldContainer.querySelector(`[data-field-code="${fieldCode}"]`);
            const displayName = fieldElement.querySelector('label')?.textContent?.replace('*', '').trim() || '';
            const sectionName = this.getCurrentSectionName(fieldContainer);

            // Build context from completed fields
            const contextFields = this.getCompletedFieldsContext(fieldCode, sectionName);

            // Call API
            const result = await this.app.api('POST', '/api/ai/enhance-field', {
                sessionId: this.app.currentSessionId,
                fieldId: fieldId,
                fieldCode: fieldCode,
                displayName: displayName,
                fieldValue: currentValue,
                sectionName: sectionName,
                previousFields: contextFields,
                projectName: this.app.selectedTemplate?.projectName || '',
                documentType: 'BRS'
            });

            if (result?.success && result.data) {
                this.showSuggestion(fieldCode, result.data);

                // Show contradictions if any
                if (result.data.contradictions && result.data.contradictions.length > 0) {
                    this.showContradictions(fieldCode, result.data.contradictions);
                }

                // Show improvement suggestions
                if (result.data.suggestions && result.data.suggestions.length > 0) {
                    this.showImprovementSuggestions(fieldCode, result.data.suggestions);
                }

                this.app.showSuccess('تم التحسين بنجاح');
            } else {
                this.app.showError(result?.error || 'فشل التحسين');
            }
        } catch (error) {
            console.error('Error enhancing field:', error);
            this.app.showError('حدث خطأ أثناء التحسين');
        } finally {
            this.processingFields.delete(fieldCode);
            this.showProcessingIndicator(fieldCode, false);
        }
    }

    /**
     * Get context from completed fields in same session
     */
    getCompletedFieldsContext(currentFieldCode, currentSectionName) {
        const context = [];
        const allFields = document.querySelectorAll('.field-with-ai-container');

        allFields.forEach(field => {
            const fieldCode = field.dataset.fieldCode;
            if (fieldCode === currentFieldCode) return;

            const input = field.querySelector('.field-input');
            if (!input || !input.value.trim()) return;

            const isSameSection = this.getCurrentSectionName(field) === currentSectionName;
            const value = input.value.trim();
            const displayName = field.querySelector('label')?.textContent?.replace('*', '').trim() || '';

            context.push({
                fieldCode,
                displayName,
                value,
                isSameSection,
                sectionName: this.getCurrentSectionName(field)
            });
        });

        return context;
    }

    /**
     * Get current section name from DOM
     */
    getCurrentSectionName(element) {
        const section = element.closest('[data-section-id]') || element.closest('.section-container');
        return section?.dataset.sectionName || section?.querySelector('.section-title')?.textContent?.trim() || 'عام';
    }

    /**
     * Show AI suggestion panel
     */
    showSuggestion(fieldCode, data) {
        const panel = document.getElementById(`suggestion-${fieldCode}`);
        const textContainer = document.getElementById(`suggestion-text-${fieldCode}`);
        if (!panel || !textContainer) return;

        const enhancedValue = data.enhancedValue || data.value || '';
        const diffHtml = this.generateDiffHtml(
            this.suggestions.get(fieldCode)?.originalValue || '',
            enhancedValue
        );

        textContainer.innerHTML = `
            <div class="suggestion-diff">
                ${diffHtml}
            </div>
        `;

        this.suggestions.set(fieldCode, {
            originalValue: data.originalValue || '',
            enhancedValue,
            contradictions: data.contradictions || [],
            suggestions: data.suggestions || []
        });

        panel.style.display = 'block';
    }

    /**
     * Generate diff HTML showing changes
     */
    generateDiffHtml(original, enhanced) {
        // Simple diff - highlight added/removed text
        if (!original) {
            return `<div class="diff-added">${this.escapeHtml(enhanced)}</div>`;
        }

        // For now, just show the enhanced value
        // In production, use a proper diff library
        return `<div>${this.escapeHtml(enhanced)}</div>`;
    }

    /**
     * Accept AI suggestion
     */
    async acceptSuggestion(fieldCode) {
        const suggestion = this.suggestions.get(fieldCode);
        if (!suggestion) return;

        const fieldContainer = document.querySelector(`[data-field-code="${fieldCode}"]`);
        const input = fieldContainer?.querySelector('.field-input');
        if (!input) return;

        input.value = suggestion.enhancedValue;

        // Trigger auto-save
        if (this.app.autoSaveField) {
            await this.app.autoSaveField(fieldCode, suggestion.enhancedValue);
        }

        this.hideSuggestion(fieldCode);
        this.app.showSuccess('تم قبول المقترح');
    }

    /**
     * Accept suggestion with edits
     */
    acceptWithEdit(fieldCode) {
        const suggestion = this.suggestions.get(fieldCode);
        if (!suggestion) return;

        const fieldContainer = document.querySelector(`[data-field-code="${fieldCode}"]`);
        const input = fieldContainer?.querySelector('.field-input');
        if (!input) return;

        input.value = suggestion.enhancedValue;
        input.focus();
        input.setSelectionRange(input.value.length, input.value.length);

        this.hideSuggestion(fieldCode);
    }

    /**
     * Reject AI suggestion
     */
    rejectSuggestion(fieldCode) {
        this.hideSuggestion(fieldCode);
        this.app.showInfo('تم تجاهل المقترح');
    }

    /**
     * Hide suggestion panel
     */
    hideSuggestion(fieldCode) {
        const panel = document.getElementById(`suggestion-${fieldCode}`);
        const contradictions = document.getElementById(`contradictions-${fieldCode}`);
        const suggestions = document.getElementById(`improvement-suggestions-${fieldCode}`);

        if (panel) panel.style.display = 'none';
        if (contradictions) contradictions.style.display = 'none';
        if (suggestions) suggestions.style.display = 'none';
    }

    /**
     * Show/hide processing indicator
     */
    showProcessingIndicator(fieldCode, show) {
        const indicator = document.getElementById(`processing-${fieldCode}`);
        const enhanceBtn = document.querySelector(`[data-field-code="${fieldCode}"] .btn-ai-enhance`);

        if (indicator) indicator.style.display = show ? 'flex' : 'none';
        if (enhanceBtn) enhanceBtn.disabled = show;
    }

    /**
     * Show contradictions panel
     */
    showContradictions(fieldCode, contradictions) {
        const panel = document.getElementById(`contradictions-${fieldCode}`);
        const list = document.getElementById(`contradictions-list-${fieldCode}`);
        if (!panel || !list) return;

        list.innerHTML = contradictions.map(c => `
            <li class="text-${this.getSeverityColor(c.severity)}">
                <strong>${this.escapeHtml(c.conflictingField)}:</strong>
                ${this.escapeHtml(c.description)}
            </li>
        `).join('');

        panel.style.display = 'block';
    }

    /**
     * Show improvement suggestions
     */
    showImprovementSuggestions(fieldCode, suggestions) {
        const panel = document.getElementById(`improvement-suggestions-${fieldCode}`);
        const list = document.getElementById(`suggestions-list-${fieldCode}`);
        if (!panel || !list) return;

        list.innerHTML = suggestions.map(s => `<li>💡 ${this.escapeHtml(s)}</li>`).join('');
        panel.style.display = 'block';
    }

    /**
     * Get color class for severity
     */
    getSeverityColor(severity) {
        switch (severity) {
            case 'high': return 'danger';
            case 'medium': return 'warning';
            default: return 'info';
        }
    }

    /**
     * Escape HTML
     */
    escapeHtml(text) {
        if (!text) return '';
        const div = document.createElement('div');
        div.textContent = text;
        return div.innerHTML;
    }
}

// Global functions for onclick handlers
async function enhanceField(fieldCode) {
    if (window.fieldAiEnhancer) {
        await window.fieldAiEnhancer.enhanceField(fieldCode);
    }
}

function acceptSuggestion(fieldCode) {
    if (window.fieldAiEnhancer) {
        window.fieldAiEnhancer.acceptSuggestion(fieldCode);
    }
}

function acceptWithEdit(fieldCode) {
    if (window.fieldAiEnhancer) {
        window.fieldAiEnhancer.acceptWithEdit(fieldCode);
    }
}

function rejectSuggestion(fieldCode) {
    if (window.fieldAiEnhancer) {
        window.fieldAiEnhancer.rejectSuggestion(fieldCode);
    }
}

function hideSuggestion(fieldCode) {
    if (window.fieldAiEnhancer) {
        window.fieldAiEnhancer.hideSuggestion(fieldCode);
    }
}

function addListItem(fieldCode) {
    const container = document.getElementById(`list-${fieldCode}`);
    if (!container) return;

    const itemHtml = `
        <div class="input-group mb-2">
            <input type="text" class="form-control" placeholder="أدخل العنصر..." />
            <button type="button" class="btn btn-outline-danger" onclick="this.parentElement.remove()">
                <i class="fas fa-trash"></i>
            </button>
        </div>
    `;
    container.insertAdjacentHTML('beforeend', itemHtml);
}

// Initialize on document ready
document.addEventListener('DOMContentLoaded', () => {
    if (window.app && typeof FieldAiEnhancer !== 'undefined') {
        window.fieldAiEnhancer = new FieldAiEnhancer(window.app);
    }
});
