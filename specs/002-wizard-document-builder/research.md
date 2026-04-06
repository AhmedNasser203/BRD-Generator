# Research: Wizard Document Builder

**Feature Branch**: `002-wizard-document-builder`
**Date**: 2026-03-21

## R1: Background Processing Pattern for SignalR + N8n

**Decision**: `Task.Run` with `IHubContext<ChatHub>` callback pattern + `SemaphoreSlim(3)` concurrency limiter.

**Rationale**: When a section is submitted, field values are saved to the database synchronously. Then a fire-and-forget background task processes each field through n8n. As each field completes, the service uses `IHubContext<ChatHub>` (injected via DI) to push a `FieldProcessingComplete` event to the specific user's SignalR group (`user_{userId}`). This pattern is already used in the codebase — `ChatHub` sends events to `Clients.Caller`, and services can use `IHubContext` to send to specific groups.

The `SemaphoreSlim(3)` limits concurrent n8n HTTP calls per section submission to avoid overwhelming the workflow server. The existing `N8nService` already has retry logic (`MaxRetryAttempts: 3`, `RetryDelaySeconds: 5`).

**Alternatives considered**:
- `IHostedService` with `Channel<T>` — adds a persistent background worker and message queue. More robust for high-throughput scenarios but over-engineered for single-user document sessions where sections are submitted sequentially.
- `BackgroundService` with `ConcurrentQueue` — similar to Channel approach. Adds lifecycle management complexity without proportional benefit.
- Sequential `await` per field then batch notify — blocks the HTTP response, making the user wait for all AI processing before advancing (rejected per FR-004).

---

## R2: Section-Level State Tracking

**Decision**: Extend `Sessions` table with `WizardState` JSON column. Extend `GeneratedFields` with `AiProcessingStatus` INT column.

**Rationale**: The existing `Sessions` table already uses JSON columns (`SelectedSections`, `CollectedData`). Adding `WizardState` follows the same pattern. The wizard state is read/written as a single JSON blob, avoiding the need for a separate join table. Field-level processing status in `GeneratedFields` enables efficient queries like "how many fields in section X are complete?" via `WHERE SectionId = @SectionId AND AiProcessingStatus = 2`.

Status values for `AiProcessingStatus`:
- 0 = pending (field saved, not yet sent to AI)
- 1 = processing (sent to n8n, awaiting response)
- 2 = complete (AI-enhanced value received and stored)
- 3 = failed (n8n call failed after retry)

**Alternatives considered**:
- Separate `WizardSectionStates` table with one row per section per session — normalized, but adds a join for every wizard state read. The state is always read/written as a whole (all sections at once), making JSON more natural.
- In-memory tracking only (SignalR connection state) — loses state on browser close, violating FR-010. Also lost on server restart.

---

## R3: Tab-Based UI Layout Pattern

**Decision**: CSS flexbox two-panel layout + vanilla JavaScript tab switching.

**Rationale**: The existing frontend uses vanilla ES6+ JavaScript with DOM manipulation and SignalR event handlers (no SPA framework). The `DocumentGeneratorApp` class manages all UI state. Adding a tab mechanism is straightforward: two `<div>` panels with `display: none/block` toggling. The wizard rail is a fixed-width left column in a flexbox container.

CSS structure:
```css
#wizardContainer { display: flex; height: 100%; }
#wizardRail { width: 280px; flex-shrink: 0; overflow-y: auto; }
#wizardContent { flex-grow: 1; display: flex; flex-direction: column; }
.tab-panel { display: none; flex-grow: 1; overflow-y: auto; }
.tab-panel.active { display: block; }
```

**Alternatives considered**:
- Bootstrap tab component — the project uses some Bootstrap classes but doesn't import Bootstrap JS plugins. Adding the full Bootstrap JS bundle for one tab component is wasteful.
- React/Vue integration — massive scope change, rewrite of all UI logic. Not justified for this feature.
- iframe-based preview — isolation overkill for a markdown preview.

---

## R4: Preview Document Assembly

**Decision**: Server-side assembly returning structured markdown, client-side HTML rendering.

**Rationale**: The existing `DynamicDocumentGenerator.GenerateDocumentAsync` method assembles the final document as markdown by iterating through sections and fields. The preview uses the same assembly logic but reads from `GeneratedFields` where `AiProcessingStatus` determines which value to show (enhanced vs. raw). This guarantees preview/final parity.

The server returns markdown because:
1. The existing document generation pipeline produces markdown
2. Markdown-to-HTML conversion on the client is fast (a simple regex-based converter handles headings, bold, lists, paragraphs)
3. The client can add CSS styling to the rendered HTML

For sections still being processed, the server returns placeholder markers: `<!-- processing:fieldId -->` which the client renders as a subtle "processing..." indicator.

**Alternatives considered**:
- Client-side assembly from cached field data — the client would need to replicate the section/field ordering logic that exists on the server. If field ordering, content templates, or display names change, the preview would diverge from the final document.
- Server returns full HTML — heavier payload, harder to style consistently with the app's CSS.

---

## R5: Notification Badge Implementation

**Decision**: Client-side counter tracked in `DocumentGeneratorApp.previewNewCount`.

**Rationale**: The badge is purely a UI hint. When a `FieldProcessingComplete` event arrives and the user is on the Input tab (`this.activeTab === 'input'`), increment `previewNewCount` and update the badge DOM element. When the user switches to the Preview tab, reset to 0 and hide the badge.

Implementation:
```javascript
// On FieldProcessingComplete event:
if (this.activeTab === 'input') {
    this.previewNewCount++;
    this.updatePreviewBadge();
}

// On tab switch to preview:
this.previewNewCount = 0;
this.updatePreviewBadge();
```

No server state needed. No persistence needed (badge resets on page reload, which is fine).

---

## R6: Section Form — All Fields Simultaneous Display

**Decision**: Render all fields for a section in a single `<form>` element. Each field is rendered based on its `FieldType` enum with appropriate HTML input controls. The form is submitted as a whole via `SubmitSection` SignalR call.

**Rationale**: The current system renders one field at a time via `updateProgress()` which replaces the field input area. The new approach renders all fields at once by fetching the full field list for a section (`GetSectionFields`) and building the form dynamically.

Field type → input control mapping:
| FieldType | HTML Control |
|-----------|-------------|
| Text (1) | `<input type="text">` |
| Textarea (2) | `<textarea>` with character counter |
| Number (3) | `<input type="number">` |
| Date (4) | `<input type="date">` |
| Boolean (5) | `<input type="checkbox">` toggle |
| Select (6) | `<select>` with options from FieldOptions JSON |
| List (7) | `<textarea>` with "one item per line" guidance |
| StructuredList (8) | Dynamic table rows with labeled columns |
| Email (13) | `<input type="email">` |
| Checkbox (14) | Checkbox group from FieldOptions |
| Radio (15) | Radio group from FieldOptions |

Each field wrapper includes:
- Label (DisplayName)
- Help text (HelpText from DB, shown as description)
- Placeholder (PlaceholderText from DB)
- Inline validation (parsed from ValidationRules JSON)
- Required indicator (from IsRequired)

---

## R7: Read-Only Section Summary View

**Decision**: When navigating to a completed section, render a card-based read-only view showing each field as a label-value pair. "Edit" button per field and "Edit Section" button at the top.

**Rationale**: Matches the clarification decision (Q4: read-only by default). The read-only view is simpler to render than the full form and prevents accidental edits. Clicking "Edit" on a field replaces just that field's value display with the appropriate input control (pre-filled). Clicking "Edit Section" replaces the entire read-only view with the full editable form.

Layout:
```
┌─────────────────────────────────────────┐
│ Section Name                [Edit Section]│
├─────────────────────────────────────────┤
│ Field Label 1          [Edit]            │
│ Entered value displayed here             │
├─────────────────────────────────────────┤
│ Field Label 2          [Edit]            │
│ Entered value displayed here             │
├─────────────────────────────────────────┤
│ ...                                      │
└─────────────────────────────────────────┘
```
