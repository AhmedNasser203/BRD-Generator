// wwwroot/js/mermaid-renderer.js - Mermaid Flow Diagram Renderer
class MermaidRenderer {
    constructor() {
        this.initialized = false;
        this.diagrams = new Map();
    }

    async initialize() {
        if (this.initialized) return;

        // Load Mermaid.js from CDN if not already loaded
        if (typeof mermaid === 'undefined') {
            await this.loadMermaidScript();
        }

        // Configure Mermaid for RTL Arabic support
        mermaid.initialize({
            startOnLoad: false,
            theme: 'default',
            flowchart: {
                useMaxWidth: true,
                htmlLabels: true,
                curve: 'basis',
                defaultRenderer: 'dagre-d3'
            },
            fontFamily: 'Cairo, Tahoma, Arial, sans-serif'
        });

        this.initialized = true;
    }

    async loadMermaidScript() {
        return new Promise((resolve, reject) => {
            const script = document.createElement('script');
            script.src = 'https://cdn.jsdelivr.net/npm/mermaid@10/dist/mermaid.min.js';
            script.onload = resolve;
            script.onerror = () => reject(new Error('Failed to load Mermaid.js'));
            document.head.appendChild(script);
        });
    }

    async renderDiagram(containerId, mermaidCode) {
        await this.initialize();

        const container = document.getElementById(containerId);
        if (!container) {
            console.error('Mermaid container not found:', containerId);
            return;
        }

        try {
            // Clear previous diagram
            container.innerHTML = '';

            // Create SVG element
            const { svg } = await mermaid.render(containerId, mermaidCode);
            container.innerHTML = svg;

            // Apply RTL styling
            this.applyRTLStyling(container);

            // Store diagram reference
            this.diagrams.set(containerId, { code: mermaidCode, element: container });
        } catch (error) {
            console.error('Error rendering Mermaid diagram:', error);
            container.innerHTML = `
                <div class="alert alert-warning" role="alert">
                    <i class="fas fa-exclamation-triangle"></i>
                    فشل عرض المخطط: ${error.message}
                </div>`;
        }
    }

    applyRTLStyling(container) {
        const svg = container.querySelector('svg');
        if (!svg) return;

        // Set RTL direction
        svg.setAttribute('dir', 'rtl');
        svg.style.fontFamily = 'Cairo, Tahoma, Arial, sans-serif';

        // Style nodes
        const nodes = container.querySelectorAll('.node');
        nodes.forEach(node => {
            node.setAttribute('text-anchor', 'middle');
            const label = node.querySelector('.label');
            if (label) {
                label.style.direction = 'rtl';
                label.style.textAlign = 'center';
            }
        });

        // Style edges
        const edges = container.querySelectorAll('.edgeLabel');
        edges.forEach(edge => {
            edge.style.direction = 'rtl';
        });
    }

    async renderAllDiagrams() {
        await this.initialize();

        const mermaidElements = document.querySelectorAll('.mermaid');
        for (const el of mermaidElements) {
            const mermaidCode = el.textContent.trim();
            if (mermaidCode && el.id) {
                await this.renderDiagram(el.id, mermaidCode);
            }
        }
    }

    async refreshDiagram(activityId) {
        const diagram = this.diagrams.get(`mermaid-${activityId}`);
        if (diagram) {
            await this.renderDiagram(`mermaid-${activityId}`, diagram.code);
        }
    }
}

// Global renderer instance
window.mermaidRenderer = new MermaidRenderer();

// Global function for onclick handlers
async function refreshMermaidDiagram(btn) {
    const preview = btn.closest('.mermaid-preview');
    if (!preview) return;

    const activityId = preview?.dataset?.activityId;
    if (activityId) {
        await window.mermaidRenderer.refreshDiagram(activityId);
    }
}

// Auto-render on DOM ready
document.addEventListener('DOMContentLoaded', async () => {
    await window.mermaidRenderer.initialize();
    await window.mermaidRenderer.renderAllDiagrams();
});
