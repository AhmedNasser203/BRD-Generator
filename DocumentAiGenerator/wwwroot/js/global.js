//// Global helper functions for Document Generator
//function closeModal(modalId) {
//    $('#' + modalId).hide();
//}

//// Document generation functions
//function showProjectNameModal() {
//    if (window.documentApp) {
//        window.documentApp.showProjectNameModal();
//    }
//}

//function startDocumentCreation() {
//    if (window.documentApp) {
//        window.documentApp.startDocumentCreation();
//    }
//}

//function submitCurrentField() {
//    if (window.documentApp) {
//        window.documentApp.submitCurrentField();
//    }
//}

//function skipCurrentField() {
//    if (window.documentApp) {
//        window.documentApp.skipCurrentField();
//    }
//}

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

function previewDocument() {
    if (window.documentApp) {
        window.documentApp.previewDocument();
    }
}

function refreshSections() {
    if (window.documentApp && window.documentApp.connection) {
        window.documentApp.loadTemplates();
    }
}

// Template selection functions
function selectTemplate(typeId) {
    if (window.documentApp) {
        window.documentApp.selectTemplate(typeId);
    }
}

// Session management functions
function continueSession() {
    if (window.documentApp) {
        window.documentApp.continueSession();
    }
}

function renameSession() {
    if (window.documentApp) {
        window.documentApp.renameSession();
    }
}

function deleteSession() {
    if (window.documentApp) {
        window.documentApp.deleteSession();
    }
}

// Bookmark functions
function createBookmark() {
    if (window.documentApp) {
        window.documentApp.createBookmark();
    }
}

function deleteBookmark(bookmarkId) {
    if (window.documentApp) {
        window.documentApp.deleteBookmark(bookmarkId);
    }
}

// Modal functions
function showRenameModal() {
    if (window.documentApp) {
        window.documentApp.showRenameModal();
    }
}

function showDeleteModal() {
    if (window.documentApp) {
        window.documentApp.showDeleteModal();
    }
}

function showBookmarkModal() {
    if (window.documentApp) {
        window.documentApp.showBookmarkModal();
    }
}

// Utility functions
function escapeHtml(text) {
    const div = document.createElement('div');
    div.textContent = text;
    return div.innerHTML;
}

function formatFileSize(bytes) {
    if (bytes === 0) return '0 Bytes';
    const k = 1024;
    const sizes = ['Bytes', 'KB', 'MB', 'GB'];
    const i = Math.floor(Math.log(bytes) / Math.log(k));
    return parseFloat((bytes / Math.pow(k, i)).toFixed(2)) + ' ' + sizes[i];
}

function formatDate(dateString) {
    const date = new Date(dateString);
    return date.toLocaleDateString('ar-SA', {
        year: 'numeric',
        month: 'short',
        day: 'numeric',
        hour: '2-digit',
        minute: '2-digit'
    });
}

function copyToClipboard(text) {
    if (navigator.clipboard && window.isSecureContext) {
        return navigator.clipboard.writeText(text);
    } else {
        // Fallback for older browsers
        const textarea = document.createElement('textarea');
        textarea.value = text;
        document.body.appendChild(textarea);
        textarea.select();
        document.execCommand('copy');
        document.body.removeChild(textarea);
        return Promise.resolve();
    }
}

function showNotification(message, type = 'info', duration = 3000) {
    const notification = document.createElement('div');
    notification.className = `notification notification-${type}`;
    notification.innerHTML = `
        <div class="notification-content">
            <i class="fas fa-${getIconForType(type)}"></i>
            <span>${message}</span>
        </div>
    `;

    // Add styles
    notification.style.cssText = `
        position: fixed;
        top: 20px;
        right: 20px;
        background: ${getColorForType(type)};
        color: white;
        padding: 12px 16px;
        border-radius: 8px;
        z-index: 1003;
        box-shadow: 0 4px 12px rgba(0,0,0,0.15);
        animation: slideIn 0.3s ease;
    `;

    document.body.appendChild(notification);

    setTimeout(() => {
        notification.style.animation = 'slideOut 0.3s ease';
        setTimeout(() => {
            if (notification.parentNode) {
                notification.parentNode.removeChild(notification);
            }
        }, 300);
    }, duration);
}

function getIconForType(type) {
    switch (type) {
        case 'success': return 'check-circle';
        case 'error': return 'exclamation-circle';
        case 'warning': return 'exclamation-triangle';
        default: return 'info-circle';
    }
}

function getColorForType(type) {
    switch (type) {
        case 'success': return '#059669';
        case 'error': return '#dc2626';
        case 'warning': return '#f59e0b';
        default: return '#3b82f6';
    }
}

// Loading indicator functions
function showLoadingIndicator(container, message = 'جاري التحميل...') {
    const loading = document.createElement('div');
    loading.className = 'loading-indicator';
    loading.innerHTML = `
        <div class="loading-spinner"></div>
        <div class="loading-message">${message}</div>
    `;

    loading.style.cssText = `
        position: absolute;
        top: 0;
        left: 0;
        right: 0;
        bottom: 0;
        background: rgba(255,255,255,0.9);
        display: flex;
        flex-direction: column;
        align-items: center;
        justify-content: center;
        z-index: 100;
    `;

    const spinner = loading.querySelector('.loading-spinner');
    spinner.style.cssText = `
        width: 40px;
        height: 40px;
        border: 4px solid #e5e7eb;
        border-top: 4px solid #10b981;
        border-radius: 50%;
        animation: spin 1s linear infinite;
        margin-bottom: 16px;
    `;

    if (typeof container === 'string') {
        container = document.getElementById(container) || document.querySelector(container);
    }

    if (container) {
        container.style.position = 'relative';
        container.appendChild(loading);
    }

    return loading;
}

function hideLoadingIndicator(container) {
    if (typeof container === 'string') {
        container = document.getElementById(container) || document.querySelector(container);
    }

    if (container) {
        const loading = container.querySelector('.loading-indicator');
        if (loading) {
            loading.remove();
        }
    }
}

// Validation functions
function validateEmail(email) {
    const re = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
    return re.test(email);
}

function validateRequired(value) {
    return value && value.toString().trim().length > 0;
}

function validateMinLength(value, minLength) {
    return value && value.toString().length >= minLength;
}

function validateMaxLength(value, maxLength) {
    return !value || value.toString().length <= maxLength;
}

// Local storage helpers
function saveToLocalStorage(key, data) {
    try {
        localStorage.setItem(key, JSON.stringify(data));
        return true;
    } catch (e) {
        console.warn('Could not save to localStorage:', e);
        return false;
    }
}

function loadFromLocalStorage(key, defaultValue = null) {
    try {
        const data = localStorage.getItem(key);
        return data ? JSON.parse(data) : defaultValue;
    } catch (e) {
        console.warn('Could not load from localStorage:', e);
        return defaultValue;
    }
}

function removeFromLocalStorage(key) {
    try {
        localStorage.removeItem(key);
        return true;
    } catch (e) {
        console.warn('Could not remove from localStorage:', e);
        return false;
    }
}

// Debounce function
function debounce(func, wait, immediate) {
    let timeout;
    return function executedFunction(...args) {
        const later = () => {
            timeout = null;
            if (!immediate) func(...args);
        };
        const callNow = immediate && !timeout;
        clearTimeout(timeout);
        timeout = setTimeout(later, wait);
        if (callNow) func(...args);
    };
}

// Throttle function
function throttle(func, limit) {
    let inThrottle;
    return function (...args) {
        if (!inThrottle) {
            func.apply(this, args);
            inThrottle = true;
            setTimeout(() => inThrottle = false, limit);
        }
    };
}

// Text processing functions
function sanitizeHtml(str) {
    const temp = document.createElement('div');
    temp.textContent = str;
    return temp.innerHTML;
}

function truncateText(text, maxLength, suffix = '...') {
    if (!text || text.length <= maxLength) {
        return text;
    }
    return text.substring(0, maxLength - suffix.length) + suffix;
}

function removeMarkdown(text) {
    return text
        .replace(/#+\s/g, '') // Headers
        .replace(/\*\*(.*?)\*\*/g, '$1') // Bold
        .replace(/\*(.*?)\*/g, '$1') // Italic
        .replace(/`(.*?)`/g, '$1') // Code
        .replace(/\[(.*?)\]\(.*?\)/g, '$1') // Links
        .replace(/^\s*[-*+]\s/gm, '') // Lists
        .replace(/^\s*\d+\.\s/gm, ''); // Numbered lists
}

// Document specific helpers
function getFieldTypeIcon(fieldType) {
    switch (fieldType) {
        case 1: // Text
            return 'fas fa-font';
        case 2: // Textarea
            return 'fas fa-align-left';
        case 3: // Number
            return 'fas fa-hashtag';
        case 4: // Date
            return 'fas fa-calendar';
        case 5: // Boolean
            return 'fas fa-check-square';
        case 6: // Select
            return 'fas fa-list';
        case 7: // List
            return 'fas fa-list-ul';
        case 8: // StructuredList
            return 'fas fa-table';
        default:
            return 'fas fa-edit';
    }
}

function getStatusColor(status) {
    switch (status) {
        case 0: // Started
            return '#3b82f6';
        case 1: // InProgress
            return '#f59e0b';
        case 2: // Completed
            return '#10b981';
        default:
            return '#6b7280';
    }
}

function getStatusText(status) {
    switch (status) {
        case 0:
            return 'بدأت';
        case 1:
            return 'قيد التقدم';
        case 2:
            return 'مكتملة';
        default:
            return 'غير معروف';
    }
}

// Initialize global styles
const globalStyles = `
    @keyframes slideIn {
        from { transform: translateX(100%); opacity: 0; }
        to { transform: translateX(0); opacity: 1; }
    }
    
    @keyframes slideOut {
        from { transform: translateX(0); opacity: 1; }
        to { transform: translateX(100%); opacity: 0; }
    }
    
    @keyframes spin {
        0% { transform: rotate(0deg); }
        100% { transform: rotate(360deg); }
    }
`;

// Add global styles to document
if (!document.getElementById('global-styles')) {
    const styleSheet = document.createElement('style');
    styleSheet.id = 'global-styles';
    styleSheet.textContent = globalStyles;
    document.head.appendChild(styleSheet);
}

// Initialize app when document is ready
$(document).ready(function () {
    // Initialize tooltips if needed
    if (typeof bootstrap !== 'undefined' && bootstrap.Tooltip) {
        const tooltipTriggerList = [].slice.call(document.querySelectorAll('[data-bs-toggle="tooltip"]'));
        tooltipTriggerList.map(function (tooltipTriggerEl) {
            return new bootstrap.Tooltip(tooltipTriggerEl);
        });
    }

    // Global keyboard shortcuts
    document.addEventListener('keydown', function (e) {
        // Ctrl/Cmd + S to save/submit current field
        if ((e.ctrlKey || e.metaKey) && e.key === 's') {
            e.preventDefault();
            if (window.documentApp && typeof window.documentApp.submitCurrentField === 'function') {
                window.documentApp.submitCurrentField();
            }
        }

        // Escape to close modals
        if (e.key === 'Escape') {
            $('.modal').hide();
        }
    });

    // Initialize SignalR app
    if (typeof signalR !== 'undefined') {
        window.documentApp = new DocumentGeneratorApp();
    } else {
        console.error('SignalR library not loaded.');
    }
});

// Export functions for use in other scripts
window.DocumentUtils = {
    closeModal,
    showNotification,
    showLoadingIndicator,
    hideLoadingIndicator,
    validateEmail,
    validateRequired,
    validateMinLength,
    validateMaxLength,
    saveToLocalStorage,
    loadFromLocalStorage,
    removeFromLocalStorage,
    debounce,
    throttle,
    sanitizeHtml,
    truncateText,
    removeMarkdown,
    getFieldTypeIcon,
    getStatusColor,
    getStatusText,
    copyToClipboard,
    formatFileSize,
    formatDate,
    escapeHtml
};