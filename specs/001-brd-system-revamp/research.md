# Research: BRD System Production Revamp

**Branch**: `001-brd-system-revamp` | **Date**: 2026-03-20

## R1: Word Document (.docx) Generation Library

### Decision: Syncfusion DocIO (Community License) — primary; Aspose.Words as fallback

### Rationale

Evaluated 7 libraries against requirements: auto-generated TOC with page numbers, headers/footers, corporate branding templates, professional tables, bookmarked sections, and PDF export.

| Library | TOC (with pages) | PDF Export | .NET 8 | License | Verdict |
|---------|:-:|:-:|:-:|---------|---------|
| Open XML SDK | Field only (no page calc) | No | Yes | MIT (free) | Insufficient — no PDF, no TOC page numbers |
| DocX (Xceed free) | Field only | No | No | Dead | Eliminated — abandoned, .NET 8 incompatible |
| **Aspose.Words** | **Yes (full)** | **Yes (best)** | **Yes** | **~$1,599/yr** | **Fallback — best features, high cost** |
| NPOI | Very limited | No | Yes | Apache 2.0 | Eliminated — Word support too incomplete |
| **Syncfusion DocIO** | **Yes** | **Yes** | **Yes** | **Free community** | **Primary — full features, free for qualifying teams** |
| GemBox.Document | Yes | Yes | Yes | ~$590 one-time | Good alternative if Syncfusion ineligible |
| TemplateEngine.Docx | No | No | Uncertain | MIT | Eliminated — too limited, unmaintained |

**Why Syncfusion DocIO wins:**
- Free Community License (< $1M revenue, < 5 developers) with no watermarks or feature restrictions
- Full TOC with page number calculation via its layout engine
- Built-in PDF export via `DocIORenderer` (no LibreOffice dependency)
- Hybrid template approach: load a branded `.docx` template, programmatically insert dynamic sections
- Clean API, excellent documentation, responsive support even for community license holders

**Why Aspose as fallback:**
- If Syncfusion community license does not apply (team > 5 devs or revenue > $1M)
- Has native `LoadFormat.Markdown` import — could reuse existing Markdown generation as starting point
- Best layout engine and PDF fidelity in the .NET ecosystem
- Most battle-tested enterprise library

### Alternatives Considered

- **Open XML SDK + LibreOffice headless for PDF**: Zero cost but requires LibreOffice installation on server, TOC page numbers only populate when processed through LibreOffice, much more code. Viable budget-zero option but adds infrastructure complexity.
- **GemBox.Document**: Good middle ground ($590 one-time) if Syncfusion is ineligible and Aspose is too expensive. Smaller community but solid features.

---

## R2: Document Generation Architecture — Hybrid Template + Programmatic

### Decision: Hybrid approach — branded template shell + programmatic content insertion

### Rationale

Three approaches evaluated for converting BRD field data into professional DOCX:

| Approach | Pros | Cons | Fit |
|----------|------|------|-----|
| Pure template (placeholders in Word) | Designer-friendly, exact control | Can't handle dynamic sections, variable tables | Poor — BRD sections are user-selected |
| Pure programmatic (code builds everything) | Maximum flexibility | Hard to maintain branding, more code | Medium — works but branding changes need deploys |
| **Hybrid (template shell + programmatic body)** | **Best of both: branding in template, dynamic content in code** | **Slightly more complex setup** | **Best — matches BRD generation model** |

**Implementation design:**
1. Design a `.docx` template in Word containing: cover page layout, style definitions (Heading 1-4, Body, Table styles), header/footer with page numbers, company logo placeholder, TOC placeholder
2. `DocxGeneratorService` loads the template, then iterates through `GeneratedDocumentFieldDto` records grouped by section
3. For each section: insert a heading (using template's Heading styles), then insert field content as paragraphs, tables, or lists depending on content structure
4. After all sections inserted: update TOC, save as DOCX bytes, optionally convert to PDF

---

## R3: AI Context Management — App-Side Context with Compressed Payloads

### Decision: .NET app sends compressed session context in webhook payload; n8n remains stateless

### Rationale

Two patterns evaluated for passing BRD context to AI during field processing:

| Pattern | Approach | Pros | Cons |
|---------|----------|------|------|
| **App sends context** | .NET loads previous fields, sends with request | No circular deps, app controls compression, simple n8n | Larger payload |
| n8n fetches from DB | n8n calls back to .NET API | Smaller initial payload | Circular dependency, extra endpoint, auth complexity, latency |

**Why app-side wins:**
- `DynamicSessionManager.GetCollectedDataAsync()` already loads session data — adding context to the payload is minimal code change
- `GeneratedDocumentRepository.GetGeneratedFieldsAsync()` returns all fields for a session — ready to use
- No circular dependency (app → n8n → app) which adds failure points
- n8n workflows stay stateless as designed

**Context compression strategy for large BRDs (200+ fields):**
- Group fields by section
- For current section: send full field values (all sibling fields)
- For other sections: send condensed summary (field name + first 200 chars of AI-enhanced value)
- Cap total context payload at ~50KB
- New `ContextBuilderService` handles this logic

---

## R4: n8n Workflow Architecture — Multi-Route with Model Routing

### Decision: Replace single If-node with Switch-node routing to multiple AI agent nodes

### Rationale

The current n8n workflow uses a single `If` node routing to either AI (type=2) or Simple (type=1) processing. The enhanced system needs 4 processing routes:

| Route | Trigger | AI Model | Purpose |
|-------|---------|----------|---------|
| Simple Processing | `DataProcessingTypeId=1` | None | Trim/validate simple fields |
| AI Enhancement | `DataProcessingTypeId=2` | Gemini 2.5 Pro or Claude Sonnet | Full BRD-specific field enhancement |
| Contradiction Check | `DataProcessingTypeId=3` (new) | Claude Sonnet (analytical) | Cross-section consistency analysis |
| Suggestion Generation | `DataProcessingTypeId=4` (new) | Gemini Flash or Claude Haiku | Fast, cheap pre-population suggestions |

**New workflow structure:**
```
Webhook Start
  → Context Builder (Code node: build system prompt with session history)
  → Switch node (routes on DataProcessingTypeId)
    → Route 1: Simple Text Processor (existing)
    → Route 2: AI Enhancement Agent (Gemini 2.5 Pro — existing, updated prompt)
    → Route 3: Contradiction Detector Agent (Claude Sonnet — new)
    → Route 4: Suggestion Generator Agent (Gemini Flash — new)
  → Response Merger
  → Webhook Response
```

**New webhook endpoint needed:** `webhook/document-review` for full-document consistency analysis before final generation. This is a separate workflow that receives the complete BRD content and returns `{contradictions, gaps, suggestions, overallScore}`.

### Alternatives Considered

- **Single model for all tasks**: Simpler but wasteful. Using Gemini 2.5 Pro for suggestions costs ~10x more than Gemini Flash for equivalent quality.
- **Direct API calls from .NET (bypass n8n)**: Eliminates n8n as middleware but loses the visual workflow builder, makes prompt changes require code deployments, and removes n8n's built-in retry/error handling.
- **n8n sub-workflows**: Could organize routes as sub-workflows for cleaner structure. Worth considering but adds n8n configuration complexity without functional benefit.

---

## R5: Full Document Review — Single AI Call, Not Chunked

### Decision: Single AI call with complete BRD content for consistency review

### Rationale

| Approach | Pros | Cons |
|----------|------|------|
| **Single call (full BRD)** | **Can detect cross-section contradictions, simpler, one round-trip** | **Large context, higher token cost per call** |
| Chunked (section-by-section) | Smaller per-call context, cheaper per call | Cannot detect cross-section issues, more round-trips, more complex orchestration |

**Why single call wins:**
- Cross-section contradiction detection is the primary goal — chunked analysis fundamentally cannot do this
- Worst-case BRD size: 10 sections x 50 fields x ~300 chars = ~150K chars ≈ ~40K tokens. Fits easily within Gemini 2.5 Pro's 1M token window or Claude Sonnet's 200K token window
- The existing `GenerateCompleteDocumentAsync()` already aggregates all content — the review step follows the same pattern

**Implementation:**
- New n8n webhook: `webhook/document-review`
- Called after all fields processed, before final document generation
- AI returns structured JSON: `{contradictions: [...], gaps: [...], ambiguities: [...], score: number}`
- Results displayed in quality dashboard UI
- Analyst can address issues before generating final document

---

## R6: AI Provider Strategy — Stay with OpenRouter

### Decision: Continue using OpenRouter as the AI gateway

### Rationale

| Option | Pros | Cons |
|--------|------|------|
| **OpenRouter** | **One API key, one billing, instant model switching, all models available** | **1-3% markup on token costs** |
| Direct API calls (Anthropic + Google + OpenAI) | No markup, direct relationships | 3 API keys, 3 auth schemes, 3 response formats, 3 billing dashboards |
| Azure OpenAI | Enterprise compliance, SLAs | Limited model selection, Azure subscription required |

**OpenRouter is the right choice because:**
- Multi-model routing (Gemini Pro, Claude Sonnet, Gemini Flash) requires only configuration changes in n8n, not code changes
- The 1-3% markup is negligible (~$0.01-0.03 per BRD) compared to operational simplicity
- Adding new models as they release requires zero code changes

---

## R7: Version Control & Quality Scoring Architecture

### Decision: Database-backed versioning with snapshot-on-generate pattern

### Rationale

- Each "Generate Document" action creates a new version record with a full snapshot of all field values
- Versions are immutable — editing creates work on the "current draft" which becomes a new version on next generation
- Quality scores are computed by the AI review step (R5) and stored per-version
- Diff comparison between versions operates on the structured field data, not on raw document text

### Alternatives Considered

- **Git-based versioning**: Overkill for this use case, adds infrastructure complexity
- **Event sourcing**: Elegant but over-engineered for BRD versioning — simple snapshots are sufficient
- **Document-level diff only**: Insufficient — field-level diff provides more actionable comparison

---

## R8: Competitive Positioning — Key Differentiators

### Market Analysis Summary

The BRD tool market segments into three tiers:

| Tier | Examples | Price | AI Quality | BRD Expertise |
|------|----------|-------|------------|---------------|
| Heavyweight / Regulated | IBM DOORS, Jama Connect, Polarion | $100+/user/mo | Low-Medium | High (traceability) |
| Mid-market | Modern Requirements, SpiraTeam | $25-50/user/mo | Medium | Medium |
| Lightweight / Generic | ChatGPT, Notion AI, MS Copilot | $10-30/user/mo | High (generic) | None |

**The gap our system fills:** A BRD-specific tool with modern AI quality at accessible pricing. No existing tool combines:
1. Domain-specific BRD intelligence (not generic AI)
2. Professional Word output (not just text)
3. Cross-section consistency checking (ChatGPT can't do this)
4. Version control with diff (chat tools have no memory)
5. Organizational knowledge retention (per-session tools can't learn)

These five differentiators are the core of this revamp and must be clearly visible to business analysts from their first session.
