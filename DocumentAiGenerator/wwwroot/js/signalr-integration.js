// SignalR Chat Application
class SignalRChatApp {
    constructor() {
        this.currentAgentId = 1;
        this.currentSessionId = null;
        this.agents = {};
        this.sessions = {};
        this.bookmarks = {};
        this.contextMenuTarget = null;
        this.connection = null;
        this.connectionState = 'Disconnected';
        this.reconnectAttempts = 0;
        this.maxReconnectAttempts = 5;

        this.init();
    }

    init() {
        this.bindEvents();
        this.setupAutoResize();
        this.initSignalR();
    }

    async initSignalR() {
        try {
            // Create SignalR connection
            this.connection = new signalR.HubConnectionBuilder()
                .withUrl('/chatHub')
                .withAutomaticReconnect()
                .configureLogging(signalR.LogLevel.Information)
                .build();

            // Setup event handlers
            this.setupSignalREvents();

            // Start connection
            await this.startConnection();

            console.log('SignalR connection established');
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

            if (this.currentAgentId) {
                this.switchAgent(this.currentAgentId);
            }
        });

        this.connection.onclose(() => {
            this.connectionState = 'Disconnected';
            this.showConnectionStatus('انقطع الاتصال', 'error');
        });

        // Agent events
        this.connection.on('AvailableAgents', (agents) => {
            this.agents = {};
            agents.forEach(agent => {
                this.agents[agent.id] = agent;
            });
        });

        // Session events
        this.connection.on('AgentSessions', (sessions) => {
            this.sessions = sessions;
            this.renderSessions();
        });

        this.connection.on('SessionCreated', (session) => {
            this.currentSessionId = session.sessionId;
            this.clearMessages();
            this.markSessionActive(session.sessionId);
        });

        this.connection.on('SessionRenamed', (data) => {
            this.updateSessionTitle(data.sessionId, data.title);
        });

        this.connection.on('SessionDeleted', (sessionId) => {
            if (this.currentSessionId === sessionId) {
                this.currentSessionId = null;
                this.clearMessages();
            }
        });

        // Message events
        this.connection.on('ChatHistory', (messages) => {
            this.renderMessages(messages);
        });

        this.connection.on('MessageReceived', (message) => {
            this.appendMessage(message);
            this.scrollToBottom();
        });

        this.connection.on('AgentTyping', (isTyping) => {
            this.showTypingIndicator(isTyping);
        });

        // Bookmark events
        this.connection.on('AgentBookmarks', (bookmarks) => {
            this.bookmarks = bookmarks;
            this.renderBookmarks();
        });

        // Error events
        this.connection.on('Error', (errorMessage) => {
            this.showError(errorMessage);
        });
    }

    async startConnection() {
        try {
            await this.connection.start();
            this.connectionState = 'Connected';
            this.showConnectionStatus('متصل', 'success');
        } catch (error) {
            console.error('SignalR connection failed:', error);
            this.connectionState = 'Disconnected';
            this.showConnectionError();

            if (this.reconnectAttempts < this.maxReconnectAttempts) {
                this.reconnectAttempts++;
                setTimeout(() => this.startConnection(), 5000);
            }
        }
    }

    bindEvents() {
        // Agent tabs
        $('.agent-tab').on('click', (e) => {
            const agentId = parseInt($(e.currentTarget).data('agent-id'));
            this.switchAgent(agentId);
        });

        // New chat
        $('#newChatBtn').on('click', () => this.createNewChat());

        // Send message
        $('#sendButton').on('click', () => this.sendMessage());
        $('#messageInput').on('keydown', (e) => {
            if (e.key === 'Enter' && !e.shiftKey) {
                e.preventDefault();
                this.sendMessage();
            }
        });

        // Context menu
        $(document).on('contextmenu', '.chat-item', (e) => {
            e.preventDefault();
            this.showContextMenu(e);
        });

        $(document).on('click', () => this.hideContextMenu());

        $('#renameChat').on('click', () => this.showRenameModal());
        $('#deleteChat').on('click', () => this.showDeleteModal());

        // Modal actions
        $('#confirmRename').on('click', () => this.renameSession());
        $('#confirmDelete').on('click', () => this.deleteSession());
        $('#confirmBookmark').on('click', () => this.createBookmark());

        // Bookmarks
        $('#addBookmark').on('click', () => this.showBookmarkModal());
        $('#clearBookmarks').on('click', () => this.clearBookmarks());

        // Search
        $('#searchInput').on('input', (e) => this.searchChats(e.target.value));

        // Click outside modals
        $('.modal').on('click', (e) => {
            if (e.target === e.currentTarget) {
                this.closeModal($(e.currentTarget).attr('id'));
            }
        });
    }

    setupAutoResize() {
        const textarea = $('#messageInput')[0];
        textarea.addEventListener('input', function () {
            this.style.height = 'auto';
            this.style.height = Math.min(this.scrollHeight, 120) + 'px';
        });
    }

    async switchAgent(agentId) {
        this.currentAgentId = agentId;
        this.currentSessionId = null;

        // Update UI
        $('.agent-tab').removeClass('active');
        $(`.agent-tab[data-agent-id="${agentId}"]`).addClass('active');

        const agent = this.agents[agentId];
        if (agent) {
            $('#chatTitle').text('Welcome to CST ' + agent.name);
            $('#chatSubtitle').text(agent.description);
            $('#messageInput').attr('placeholder', 'Send a message to CST ' + agent.name + '...');
        }

        // Clear messages
        $('#chatMessages').empty();

        // Request agent data via SignalR
        if (this.connection && this.connectionState === 'Connected') {
            try {
                await this.connection.invoke('SwitchAgent', agentId);
            } catch (error) {
                console.error('Error switching agent:', error);
                this.showError('حدث خطأ في تبديل المساعد');
            }
        }
    }

    async createNewChat() {
        if (!this.connection || this.connectionState !== 'Connected') {
            this.showError('لا يوجد اتصال. يرجى المحاولة مرة أخرى.');
            return;
        }

        try {
            const agent = this.agents[this.currentAgentId];
            const title = 'New conversation with ' + (agent ? agent.name : 'Assistant');

            await this.connection.invoke('CreateNewSession', this.currentAgentId, title);
        } catch (error) {
            console.error('Error creating new chat:', error);
            this.showError('حدث خطأ في إنشاء محادثة جديدة');
        }
    }

    async loadSession(sessionId) {
        if (!this.connection || this.connectionState !== 'Connected') {
            this.showError('لا يوجد اتصال. يرجى المحاولة مرة أخرى.');
            return;
        }

        try {
            this.currentSessionId = sessionId;
            await this.connection.invoke('JoinSession', sessionId);
            this.markSessionActive(sessionId);
        } catch (error) {
            console.error('Error loading session:', error);
            this.showError('حدث خطأ في تحميل المحادثة');
        }
    }

    async sendMessage() {
        const input = $('#messageInput');
        const message = input.val().trim();

        if (!message) return;

        if (!this.connection || this.connectionState !== 'Connected') {
            this.showError('لا يوجد اتصال. يرجى المحاولة مرة أخرى.');
            return;
        }

        if (!this.currentSessionId) {
            await this.createNewChat();
            await new Promise(resolve => setTimeout(resolve, 500));

            if (!this.currentSessionId) {
                this.showError('لا يمكن إرسال الرسالة. يرجى إنشاء محادثة جديدة.');
                return;
            }
        }

        try {
            input.val('');
            input[0].style.height = 'auto';
            $('#sendButton').prop('disabled', true).html('<div class="spinner"></div>');

            await this.connection.invoke('SendMessage', this.currentSessionId, message);

        } catch (error) {
            console.error('Error sending message:', error);
            this.showError('حدث خطأ في إرسال الرسالة');
        } finally {
            $('#sendButton').prop('disabled', false).html('<i class="fas fa-paper-plane"></i>');
            input.focus();
        }
    }

    // UI Helper Methods
    renderSessions() {
        const container = $('#chatHistory');
        container.empty();

        const sections = [
            { key: 'today', title: 'TODAY', data: this.sessions.today || [] },
            { key: 'previous7Days', title: 'PREVIOUS 7 DAYS', data: this.sessions.previous7Days || [] },
            { key: 'withinAYear', title: 'WITHIN A YEAR', data: this.sessions.withinAYear || [] }
        ];

        sections.forEach(section => {
            if (section.data.length > 0) {
                const sectionEl = $('<div class="history-section"><h3>' + section.title + '</h3><div class="section-items"></div></div>');

                section.data.forEach(session => {
                    const chatItem = $('<div class="chat-item" data-session-id="' + session.sessionId + '">' +
                        '<div class="chat-item-content">' +
                        '<div class="chat-item-title">' + session.title + '</div>' +
                        '<div class="chat-item-preview">' + (session.lastMessage || 'No messages yet') + '</div>' +
                        '</div>' +
                        '<div class="chat-item-menu"><i class="fas fa-ellipsis-h"></i></div>' +
                        '</div>');

                    chatItem.on('click', () => this.loadSession(session.sessionId));
                    sectionEl.find('.section-items').append(chatItem);
                });

                container.append(sectionEl);
            }
        });
    }

    renderBookmarks() {
        const container = $('#bookmarksList');
        container.empty();

        $('#clearBookmarks').text('Clear All (' + this.bookmarks.length + ')');

        this.bookmarks.forEach(bookmark => {
            const bookmarkEl = $('<div class="bookmark-item" data-session-id="' + bookmark.sessionId + '">' +
                '<div class="bookmark-title">' + bookmark.title + '</div>' +
                '<div class="bookmark-delete" data-bookmark-id="' + bookmark.id + '">' +
                '<i class="fas fa-times"></i>' +
                '</div>' +
                '</div>');

            bookmarkEl.on('click', (e) => {
                if (!$(e.target).closest('.bookmark-delete').length) {
                    this.loadSession(bookmark.sessionId);
                }
            });

            bookmarkEl.find('.bookmark-delete').on('click', (e) => {
                e.stopPropagation();
                this.deleteBookmark(bookmark.id);
            });

            container.append(bookmarkEl);
        });
    }

    renderMessages(messages) {
        const container = $('#chatMessages');
        container.empty();

        messages.forEach(message => {
            this.appendMessage(message);
        });

        this.scrollToBottom();
    }

    appendMessage(message) {
        const container = $('#chatMessages');
        const isUser = message.sender === 'user';
        const time = new Date(message.timestamp).toLocaleTimeString('ar-SA', {
            hour: '2-digit',
            minute: '2-digit'
        });

        const messageEl = $('<div class="message ' + (isUser ? 'user' : 'agent') + '">' +
            '<div class="message-avatar">' +
            '<i class="fas fa-' + (isUser ? 'user' : 'robot') + '"></i>' +
            '</div>' +
            '<div class="message-content">' +
            '<div class="message-text">' + message.message + '</div>' +
            '<div class="message-time">' + time + '</div>' +
            '</div>' +
            '</div>');

        container.append(messageEl);
    }

    markSessionActive(sessionId) {
        $('.chat-item').removeClass('active');
        $('.chat-item[data-session-id="' + sessionId + '"]').addClass('active');
    }

    clearMessages() {
        $('#chatMessages').empty();
    }

    scrollToBottom() {
        const container = $('#chatMessages')[0];
        container.scrollTop = container.scrollHeight;
    }

    showTypingIndicator(isTyping) {
        if (isTyping) {
            const typingMessage = $('<div class="message agent typing-indicator">' +
                '<div class="message-avatar">' +
                '<i class="fas fa-robot"></i>' +
                '</div>' +
                '<div class="message-content">' +
                '<div class="typing-dots">' +
                '<span></span>' +
                '<span></span>' +
                '<span></span>' +
                '</div>' +
                '</div>' +
                '</div>');
            $('#chatMessages').append(typingMessage);
            this.scrollToBottom();
        } else {
            $('.typing-indicator').remove();
        }
    }

    showConnectionStatus(message, type) {
        $('.connection-status').remove();

        const statusEl = $('<div class="connection-status ' + type + '">' +
            '<div class="connection-status-indicator"></div>' +
            '<span>' + message + '</span>' +
            '</div>');

        $('body').append(statusEl);

        if (type !== 'error') {
            setTimeout(() => statusEl.fadeOut(() => statusEl.remove()), 3000);
        }
    }

    showConnectionError() {
        this.showConnectionStatus('فشل الاتصال بالخادم', 'error');
    }

    showError(message) {
        const errorEl = $('<div class="error-message">' +
            '<i class="fas fa-exclamation-circle"></i>' +
            '<span>' + message + '</span>' +
            '</div>');

        $('body').append(errorEl);
        setTimeout(() => errorEl.fadeOut(() => errorEl.remove()), 5000);
    }

    // Modal and Context Menu methods
    showContextMenu(e) {
        const chatItem = $(e.currentTarget);
        this.contextMenuTarget = chatItem.data('session-id');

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

    showRenameModal() {
        const sessionId = this.contextMenuTarget;
        const sessionTitle = $('.chat-item[data-session-id="' + sessionId + '"] .chat-item-title').text();

        $('#newChatTitle').val(sessionTitle);
        this.showModal('renameModal');
        this.hideContextMenu();
    }

    showDeleteModal() {
        const sessionId = this.contextMenuTarget;
        const sessionTitle = $('.chat-item[data-session-id="' + sessionId + '"] .chat-item-title').text();

        $('#deleteSessionTitle').text(sessionTitle);
        this.showModal('deleteModal');
        this.hideContextMenu();
    }

    showBookmarkModal() {
        if (!this.currentSessionId) {
            alert('Please select a conversation first');
            return;
        }

        $('#bookmarkTitle').val('');
        $('#bookmarkDescription').val('');
        this.showModal('bookmarkModal');
    }

    async renameSession() {
        const newTitle = $('#newChatTitle').val().trim();
        if (!newTitle || !this.contextMenuTarget) return;

        try {
            await this.connection.invoke('RenameSession', this.contextMenuTarget, newTitle);
            this.closeModal('renameModal');
        } catch (error) {
            console.error('Error renaming session:', error);
            this.showError('حدث خطأ في إعادة تسمية المحادثة');
        }
    }

    async deleteSession() {
        if (!this.contextMenuTarget) return;

        try {
            await this.connection.invoke('DeleteSession', this.contextMenuTarget);
            this.closeModal('deleteModal');
        } catch (error) {
            console.error('Error deleting session:', error);
            this.showError('حدث خطأ في حذف المحادثة');
        }
    }

    async createBookmark() {
        const title = $('#bookmarkTitle').val().trim();
        const description = $('#bookmarkDescription').val().trim();

        if (!title || !this.currentSessionId) return;

        try {
            await this.connection.invoke('CreateBookmark', this.currentAgentId, this.currentSessionId, title, description);
            this.closeModal('bookmarkModal');
        } catch (error) {
            console.error('Error creating bookmark:', error);
            this.showError('حدث خطأ في إنشاء العلامة المرجعية');
        }
    }

    async deleteBookmark(bookmarkId) {
        try {
            await this.connection.invoke('DeleteBookmark', bookmarkId, this.currentAgentId);
        } catch (error) {
            console.error('Error deleting bookmark:', error);
            this.showError('حدث خطأ في حذف العلامة المرجعية');
        }
    }

    updateSessionTitle(sessionId, newTitle) {
        $('.chat-item[data-session-id="' + sessionId + '"] .chat-item-title').text(newTitle);
    }

    searchChats(query) {
        const items = $('.chat-item');

        if (!query) {
            items.show();
            return;
        }

        items.each(function () {
            const title = $(this).find('.chat-item-title').text().toLowerCase();
            const preview = $(this).find('.chat-item-preview').text().toLowerCase();
            const searchTerm = query.toLowerCase();

            if (title.includes(searchTerm) || preview.includes(searchTerm)) {
                $(this).show();
            } else {
                $(this).hide();
            }
        });
    }

    clearBookmarks() {
        if (this.bookmarks.length === 0) return;

        if (confirm('Are you sure you want to clear all bookmarks?')) {
            this.bookmarks.forEach(bookmark => this.deleteBookmark(bookmark.id));
        }
    }

    showModal(modalId) {
        $('#' + modalId).css('display', 'flex');
    }

    closeModal(modalId) {
        $('#' + modalId).hide();
    }
}

// Global helper function for modal close
function closeModal(modalId) {
    $('#' + modalId).hide();
}

// Initialize app when document is ready
$(document).ready(function () {
    if (typeof signalR !== 'undefined') {
        window.chatApp = new SignalRChatApp();
    } else {
        console.error('SignalR library not loaded.');
    }
});