/* ============================================
   THEME TOGGLE FUNCTIONALITY
   ============================================ */

class ThemeManager {
    constructor() {
        this.currentTheme = this.getStoredTheme() || this.getSystemTheme();
        this.init();
    }

    init() {
        this.createToggleButton();
        this.applyTheme(this.currentTheme);
        this.setupEventListeners();
        this.observeSystemThemeChanges();
    }

    getStoredTheme() {
        try {
            return localStorage.getItem('theme');
        } catch (e) {
            console.warn('localStorage not available, using system theme');
            return null;
        }
    }

    getSystemTheme() {
        return window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light';
    }

    setStoredTheme(theme) {
        try {
            localStorage.setItem('theme', theme);
        } catch (e) {
            console.warn('Could not save theme preference');
        }
    }

    createToggleButton() {
        // Check if button already exists
        if (document.getElementById('themeToggle')) {
            return;
        }

        const toggleButton = document.createElement('button');
        toggleButton.id = 'themeToggle';
        toggleButton.className = 'theme-toggle';
        toggleButton.setAttribute('aria-label', 'تبديل الوضع المظلم');
        toggleButton.setAttribute('title', 'تبديل بين الوضع الفاتح والمظلم');

        // Set initial icon
        this.updateToggleIcon(toggleButton);

        document.body.appendChild(toggleButton);

        // Add click event
        toggleButton.addEventListener('click', () => this.toggleTheme());

        // Add keyboard support
        toggleButton.addEventListener('keydown', (e) => {
            if (e.key === 'Enter' || e.key === ' ') {
                e.preventDefault();
                this.toggleTheme();
            }
        });
    }

    updateToggleIcon(button) {
        const icon = button.querySelector('i') || document.createElement('i');
        icon.className = this.currentTheme === 'dark'
            ? 'fas fa-sun'
            : 'fas fa-moon';

        if (!button.contains(icon)) {
            button.appendChild(icon);
        }
    }

    applyTheme(theme) {
        const root = document.documentElement;

        // Remove existing theme classes
        root.removeAttribute('data-theme');

        // Apply new theme
        if (theme === 'dark') {
            root.setAttribute('data-theme', 'dark');
        }

        this.currentTheme = theme;
        this.setStoredTheme(theme);

        // Update toggle button icon
        const toggleButton = document.getElementById('themeToggle');
        if (toggleButton) {
            this.updateToggleIcon(toggleButton);
        }

        // Dispatch theme change event
        this.dispatchThemeChangeEvent(theme);

        // Update meta theme-color for mobile browsers
        this.updateMetaThemeColor(theme);

        console.log(`Theme applied: ${theme}`);
    }

    toggleTheme() {
        const toggleButton = document.getElementById('themeToggle');

        // Add switching animation
        if (toggleButton) {
            toggleButton.classList.add('switching');
            setTimeout(() => {
                toggleButton.classList.remove('switching');
            }, 600);
        }

        const newTheme = this.currentTheme === 'light' ? 'dark' : 'light';
        this.applyTheme(newTheme);

        // Add haptic feedback if supported
        if (navigator.vibrate) {
            navigator.vibrate(50);
        }

        // Show toast notification
        this.showThemeChangeNotification(newTheme);
    }

    setupEventListeners() {
        // Listen for storage changes (sync across tabs)
        window.addEventListener('storage', (e) => {
            if (e.key === 'theme' && e.newValue !== this.currentTheme) {
                this.applyTheme(e.newValue || this.getSystemTheme());
            }
        });

        // Listen for page visibility changes
        document.addEventListener('visibilitychange', () => {
            if (!document.hidden) {
                // Check if theme was changed in another tab
                const storedTheme = this.getStoredTheme();
                if (storedTheme && storedTheme !== this.currentTheme) {
                    this.applyTheme(storedTheme);
                }
            }
        });
    }

    observeSystemThemeChanges() {
        const mediaQuery = window.matchMedia('(prefers-color-scheme: dark)');

        mediaQuery.addEventListener('change', (e) => {
            // Only apply system theme if user hasn't set a preference
            const storedTheme = this.getStoredTheme();
            if (!storedTheme) {
                const systemTheme = e.matches ? 'dark' : 'light';
                this.applyTheme(systemTheme);
            }
        });
    }

    dispatchThemeChangeEvent(theme) {
        const event = new CustomEvent('themeChanged', {
            detail: { theme: theme }
        });
        document.dispatchEvent(event);
    }

    updateMetaThemeColor(theme) {
        let metaThemeColor = document.querySelector('meta[name="theme-color"]');

        if (!metaThemeColor) {
            metaThemeColor = document.createElement('meta');
            metaThemeColor.name = 'theme-color';
            document.head.appendChild(metaThemeColor);
        }

        const colors = {
            light: '#ffffff',
            dark: '#1e293b'
        };

        metaThemeColor.content = colors[theme];
    }

    showThemeChangeNotification(theme) {
        // Remove existing notification
        const existingNotification = document.querySelector('.theme-notification');
        if (existingNotification) {
            existingNotification.remove();
        }

        const notification = document.createElement('div');
        notification.className = 'theme-notification toast info';
        notification.innerHTML = `
            <i class="fas fa-${theme === 'dark' ? 'moon' : 'sun'}"></i>
            <span>تم التبديل إلى الوضع ${theme === 'dark' ? 'المظلم' : 'الفاتح'}</span>
        `;

        document.body.appendChild(notification);

        // Auto remove after 3 seconds
        setTimeout(() => {
            if (notification.parentNode) {
                notification.style.opacity = '0';
                notification.style.transform = 'translateX(100%)';
                setTimeout(() => {
                    notification.remove();
                }, 300);
            }
        }, 2000);
    }

    // Public methods for external use
    getCurrentTheme() {
        return this.currentTheme;
    }

    setTheme(theme) {
        if (theme === 'light' || theme === 'dark') {
            this.applyTheme(theme);
        }
    }

    resetToSystemTheme() {
        try {
            localStorage.removeItem('theme');
        } catch (e) {
            console.warn('Could not remove theme preference');
        }
        this.applyTheme(this.getSystemTheme());
    }
}

/* ============================================
   THEME AWARE COMPONENTS
   ============================================ */

class ThemeAwareComponents {
    constructor(themeManager) {
        this.themeManager = themeManager;
        this.init();
    }

    init() {
        // Listen for theme changes
        document.addEventListener('themeChanged', (e) => {
            this.onThemeChange(e.detail.theme);
        });

        // Initialize components with current theme
        this.onThemeChange(this.themeManager.getCurrentTheme());
    }

    onThemeChange(theme) {
        this.updateChartsTheme(theme);
        this.updateCodeHighlighting(theme);
        this.updateModalBackdrops(theme);
        this.updateScrollbars(theme);
    }

    updateChartsTheme(theme) {
        // Update chart colors if charts exist
        const charts = document.querySelectorAll('.chart-container');
        charts.forEach(chart => {
            // This would depend on your charting library
            // Example for Chart.js:
            if (chart.chart) {
                const newColors = this.getChartColors(theme);
                chart.chart.options.plugins.legend.labels.color = newColors.text;
                chart.chart.options.scales.x.ticks.color = newColors.text;
                chart.chart.options.scales.y.ticks.color = newColors.text;
                chart.chart.update();
            }
        });
    }

    updateCodeHighlighting(theme) {
        // Update syntax highlighting theme
        const codeBlocks = document.querySelectorAll('pre code');
        codeBlocks.forEach(block => {
            block.className = block.className.replace(/hljs-theme-\w+/, '');
            block.classList.add(`hljs-theme-${theme}`);
        });
    }

    updateModalBackdrops(theme) {
        // Update modal backdrop opacity based on theme
        const modals = document.querySelectorAll('.modal');
        modals.forEach(modal => {
            if (theme === 'dark') {
                modal.style.backgroundColor = 'rgba(0, 0, 0, 0.8)';
            } else {
                modal.style.backgroundColor = 'rgba(0, 0, 0, 0.5)';
            }
        });
    }

    updateScrollbars(theme) {
        // Update custom scrollbar colors dynamically
        const style = document.getElementById('dynamic-scrollbar-styles') ||
            document.createElement('style');
        style.id = 'dynamic-scrollbar-styles';

        const colors = theme === 'dark'
            ? { track: '#334155', thumb: '#475569' }
            : { track: '#f1f5f9', thumb: '#cbd5e1' };

        style.textContent = `
            ::-webkit-scrollbar-track {
                background: ${colors.track} !important;
            }
            ::-webkit-scrollbar-thumb {
                background: ${colors.thumb} !important;
            }
        `;

        if (!style.parentNode) {
            document.head.appendChild(style);
        }
    }

    getChartColors(theme) {
        if (theme === 'dark') {
            return {
                text: '#f1f5f9',
                background: '#1e293b',
                border: '#334155'
            };
        } else {
            return {
                text: '#1e293b',
                background: '#ffffff',
                border: '#e2e8f0'
            };
        }
    }
}

/* ============================================
   THEME TRANSITIONS
   ============================================ */

class ThemeTransitions {
    constructor() {
        this.transitionElements = [];
        this.isTransitioning = false;
        this.init();
    }

    init() {
        document.addEventListener('themeChanged', (e) => {
            this.smoothTransition(e.detail.theme);
        });
    }

    smoothTransition(theme) {
        if (this.isTransitioning) return;

        this.isTransitioning = true;

        // Add transition classes to key elements
        const elements = document.querySelectorAll(`
            .sidebar,
            .main-document,
            .modal-content,
            .template-item,
            .session-item,
            .bookmark-item,
            .feature-card
        `);

        elements.forEach(el => {
            el.style.transition = 'all 0.3s cubic-bezier(0.4, 0, 0.2, 1)';
        });

        // Reset transitions after animation completes
        setTimeout(() => {
            elements.forEach(el => {
                el.style.transition = '';
            });
            this.isTransitioning = false;
        }, 300);
    }
}

/* ============================================
   THEME PERSISTENCE & SYNC
   ============================================ */

class ThemeSync {
    constructor(themeManager) {
        this.themeManager = themeManager;
        this.init();
    }

    init() {
        // Sync theme across browser tabs
        this.setupCrossTabSync();

        // Sync with system preference changes
        this.setupSystemSync();

        // Handle page visibility changes
        this.setupVisibilitySync();
    }

    setupCrossTabSync() {
        window.addEventListener('storage', (e) => {
            if (e.key === 'theme' && e.newValue) {
                this.themeManager.setTheme(e.newValue);
            }
        });
    }

    setupSystemSync() {
        const mediaQuery = window.matchMedia('(prefers-color-scheme: dark)');
        mediaQuery.addEventListener('change', (e) => {
            // Only sync if no manual preference is set
            if (!this.themeManager.getStoredTheme()) {
                const systemTheme = e.matches ? 'dark' : 'light';
                this.themeManager.setTheme(systemTheme);
            }
        });
    }

    setupVisibilitySync() {
        document.addEventListener('visibilitychange', () => {
            if (!document.hidden) {
                const storedTheme = this.themeManager.getStoredTheme();
                const currentTheme = this.themeManager.getCurrentTheme();

                if (storedTheme && storedTheme !== currentTheme) {
                    this.themeManager.setTheme(storedTheme);
                }
            }
        });
    }
}

/* ============================================
   INITIALIZATION
   ============================================ */

// Wait for DOM to be ready
function initializeThemeSystem() {
    // Initialize theme manager
    const themeManager = new ThemeManager();

    // Initialize theme-aware components
    const themeAwareComponents = new ThemeAwareComponents(themeManager);

    // Initialize smooth transitions
    const themeTransitions = new ThemeTransitions();

    // Initialize theme sync
    const themeSync = new ThemeSync(themeManager);

    // Make theme manager globally available
    window.themeManager = themeManager;

    // Add keyboard shortcuts
    document.addEventListener('keydown', (e) => {
        // Ctrl/Cmd + Shift + T to toggle theme
        if ((e.ctrlKey || e.metaKey) && e.shiftKey && e.key === 'T') {
            e.preventDefault();
            themeManager.toggleTheme();
        }
    });

    console.log('Theme system initialized successfully');
}

// Initialize when DOM is ready
if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', initializeThemeSystem);
} else {
    initializeThemeSystem();
}

/* ============================================
   UTILITY FUNCTIONS
   ============================================ */

// Public API for external scripts
window.ThemeAPI = {
    getCurrentTheme: () => window.themeManager?.getCurrentTheme(),
    setTheme: (theme) => window.themeManager?.setTheme(theme),
    toggleTheme: () => window.themeManager?.toggleTheme(),
    resetToSystemTheme: () => window.themeManager?.resetToSystemTheme(),

    // Event listeners
    onThemeChange: (callback) => {
        document.addEventListener('themeChanged', (e) => {
            callback(e.detail.theme);
        });
    }
};

// Export for module systems
if (typeof module !== 'undefined' && module.exports) {
    module.exports = {
        ThemeManager,
        ThemeAwareComponents,
        ThemeTransitions,
        ThemeSync
    };
}