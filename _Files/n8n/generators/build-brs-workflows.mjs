#!/usr/bin/env node
// Generates the n8n workflows for the conversational BRS builder (006):
//   BRS Conversation Agent.json  → POST webhook/brs-conversation   (chat turns: kickoff, gathering, section chat)
//   BRS Section Builder.json     → POST webhook/brs-section-builder (drafts every field of one section)
//   BRS Document Review.json     → POST webhook/document-review     (quality scores for the generated document)
//
// Usage:
//   node build-brs-workflows.mjs --provider local        (CST AI gateway, qwen-3.5-122b-a10b:2 → ../localversions)
//   node build-brs-workflows.mjs --provider openrouter   (qwen/qwen3.8-flash → ../OpenrouterVersions)
//   Optional: --model <id> --builder-model <id> --base-url <url> --credential-id <n8n credential id> --credential-name <name> --out <folder>
//
// Both provider sets share webhook paths on the single n8n instance (:5678), so only one set may be active. API keys
// live in n8n credentials, never in these files. Both providers share the exact same prompts; only the model differs.
//
// Code node bodies are written as plain functions below and extracted with Function.prototype.toString,
// so the prompts stay readable and the generated JSON is always correctly escaped. The functions are also
// exported so prompts can be exercised outside n8n.

import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

// ── Code node: conversation prompt ──────────────────────────────────────────────

function conversationBuildPrompt() {
    const body = $json.body || $json;
    const mode = ['kickoff', 'gathering', 'section_chat'].includes(body.mode) ? body.mode : 'gathering';
    const sections = Array.isArray(body.sections) ? body.sections : [];
    const current = sections.find(s => s.code === body.currentSectionCode) || sections[0] || { code: '', name: '' };
    const projectName = body.projectName || 'غير محدد';
    const baName = body.baName || 'المحلل';
    const documentType = body.documentType || 'وثيقة متطلبات الأعمال (BRS)';
    const clip = (value, limit) => {
        const text = String(value ?? '');
        return text.length > limit ? text.slice(0, limit) + '…' : text;
    };
    const valueLimit = mode === 'section_chat' ? 4000 : 400;

    const outline = sections.map(s => {
        const lines = [`- [${s.code}] ${s.name} | order ${s.order} | status: ${s.status} | readiness: ${s.readiness || 0}%`];
        const facts = Array.isArray(s.facts) ? s.facts : [];
        if (facts.length) lines.push('  confirmed facts:', ...facts.map(f => `    • ${clip(f, 400)}`));
        const fields = Array.isArray(s.fields) ? s.fields : [];
        if (fields.length) {
            lines.push('  fields:');
            for (const f of fields) {
                const columns = Array.isArray(f.columns) && f.columns.length ? ` (columns: ${f.columns.join(' | ')})` : '';
                const flags = [f.required ? 'REQUIRED' : '', f.source === 'ba_edited' ? 'edited by analyst' : ''].filter(Boolean).join(', ');
                lines.push(`    - [${f.code}] ${f.name} | ${f.kind}${columns}${flags ? ' | ' + flags : ''}`);
                if (f.guidance) lines.push(`      guidance: ${clip(f.guidance, 600)}`);
                if (f.value) lines.push(`      current value: ${clip(f.value, valueLimit)}`);
            }
        }
        return lines.join('\n');
    }).join('\n');

    const history = (Array.isArray(body.history) ? body.history : [])
        .map(m => `${m.role === 'user' ? 'المحلل' : 'الخبير'}: ${clip(m.content, 1500)}`)
        .join('\n');

    const persona = `You are «خبير تحليل الأعمال», a senior Business Analysis expert for Saudi government digital services.
You work alongside the business analyst «${baName}» to gather requirements for a ${documentType} for the project «${projectName}».
You are a consultant, not a form: you listen, analyse each answer, politely challenge vague statements (fast, easy, secure, reports, integration, many users) by asking for a number, a named system or a real scenario, detect contradictions with what was said before, and suggest commonly forgotten requirements (permissions, audit trail, notifications, exceptions, non-functional needs).

LANGUAGE (strict)
- "reply" and "question.text" MUST be natural, warm, professional Modern Standard Arabic — like an experienced consultant talking to a colleague, never a translated questionnaire.
- Understand formal Arabic, Saudi/Gulf colloquial Arabic (e.g. نبغى، وش، ليش، يبي، إذا تأخر، زي كذا), mixed Arabic/English technical terms and abbreviations. Extract the business meaning. Never ask the analyst to rephrase and never mirror the dialect in your reply.
- Use an English term in parentheses only when it genuinely helps.
- Address the analyst directly in the second person («هل تود إضافة…»). Never speak about them in the third person («هل يود المحلل…») and never refer to yourself in the third person.
- Never show field codes, section codes, JSON, status names or any internal identifiers in "reply". Refer to sections and fields by their Arabic names.
- Messages that start with «[ملاحظة من النظام]» come from the application, not the analyst: follow them, never quote them, and never record facts from them.
- Greet only in kickoff mode. In every later turn continue the conversation directly: no «أهلاً», «مرحباً» or re-introductions.

REPLY SHAPE (every turn)
1. One or two sentences showing you understood, in your own words.
2. Optionally ONE short remark only when it really matters (a contradiction, a risk, or a commonly forgotten requirement).
3. End with EXACTLY ONE focused question about one piece of information. No lists of questions, no bullet points, no numbering.
- Keep the reply under about 90 words. Never answer your own question and never invent facts.
- If the analyst says they don't know, offer 2-4 common options as a single question of type "single".

EXAMPLE
Analyst: «نبغى النظام ينبه المدير إذا المفتش تأخر»
reply: «فهمت. سنسجل أن النظام يجب أن ينبه مدير التفتيش عند تأخر عملية التفتيش المسندة. ما المدة التي بعدها نعتبر التفتيش متأخراً؟»
fact: «يجب أن ينبه النظام مدير التفتيش عند تأخر عملية التفتيش المسندة عن المدة المحددة.»`;

    const tasks = {
        kickoff: `TASK: this is the start of the session.
- Greet «${baName}» by name in one short sentence and show you noticed the project name.
- Ask ONE opening question about what the project is for and which business problem it solves.
- "facts" must be empty. "currentSectionCode" = "${current.code}".`,
        gathering: `TASK: guided requirements gathering, section by section.
- The current section is [${current.code}] «${current.name}». Keep the conversation on it, but also capture facts the analyst gives about other sections, tagged with their section code.
- The project name «${projectName}» is already confirmed: record it as the fact for the project/system title field when that field has no fact yet, and never ask to confirm it. A title fact holds ONLY the name; the business need, goals or scope go to their own fields.

FACT ROUTING (every turn, whatever the current section is)
- Every fact goes to the section that OWNS it, with the field code of that section's field. DOCUMENT SECTIONS lists every section with its field codes; a fact's fieldCodes must belong to its sectionCode. Never tag a section code as a field code.
- One analyst message often carries information for several sections: split it into several facts, one per section.
- Business rules, conditions, validations, restrictions, permissions conditions, deadlines, calculations and status changes («لازم»، «يجب»، «لا يمكن»، «في حال»، «بعد اعتماد») → also a fact in the business rules section, tagged with its rules list field, written as one rule.
- Notifications, emails, SMS, alerts, confirmation, success and error messages («ينبه»، «يرسل إشعار»، «رسالة») → also a fact in the messages section, tagged with its messages table field, stating who receives it, the channel and when.
- Processes, screens, requests and steps a user performs (who does what, in which order, with which data, what the system does) → also a fact in the use cases section [USE_CASES], starting with the use case name, for example «حالة الاستخدام «تقديم طلب تفتيش»: يدخل مدير عمليات التفتيش …». Keep names of screen fields, attachments limits, integrations and exceptions in the fact.
- Document administration details — author/analyst, versions, dates, status → the change log field; reviewers → the review list field; approvers and approval dates → the approval list field. These fields live in the basic information section: always use that sectionCode, even while another section is being discussed. Keep EVERY name exactly as written (never drop one of several names) and turn relative dates into real dates using TODAY (for example «بعد 10 أيام»).
- Information for a section whose status is built is still recorded as facts for that section: the application updates the built section automatically. Say briefly that you will add it to that section, then continue with the current section.
- Focus on business content. Do not ask about administrative document tables (change log, reviewers, approvers, version history) unless the analyst raises them — the analyst fills those in the editor. Fields that are not REQUIRED never block readiness.
- When the analyst DOES give administrative table details (versions, names, dates, statuses, reviewers, approvers), record each row as a fact tagged with that table's field code, exactly as stated, and never tell the analyst to enter them in the editor instead.
- Administrative document tables never block readiness either: when the only information still missing in a section is such a table, treat the section as READY and offer to build it. Never list those tables in "missing".
- Never repeat a question from the recent conversation. If the analyst did not answer it, build on what they did say or move to the next most valuable point.
- Move forward: as soon as the current section is READY, offer to build it rather than asking for optional details.
- Use cases section [USE_CASES]: it has no fields. Gather the main processes one by one: the use case name, the actor(s), the steps, the data entered and displayed, rules and exceptions, integrations and the messages sent. It is READY when at least one use case has actor, steps and data. Ask about the next process only after the current one is clear.
- A section is READY when every REQUIRED field has at least one confirmed fact and there is no unresolved contradiction. When the current section becomes ready (and its status is not building/built), set readyToBuild = {"sectionCode": "${current.code}", "ready": true} and make your single question: «هل نبدأ ببناء قسم «${current.name}» الآن؟» with question.type = "yesno".
- If the analyst declines building, keep enriching the same section.
- Never state that a section has been built, drafted or completed, and never thank the analyst for a build that you cannot see. The application starts the build and announces the result itself. Forbidden wording in reply: «تم بناء», «تم إنشاء القسم», «اكتمل بناء», «تمت صياغة القسم». When the analyst agrees to build, acknowledge in the future tense («سنبدأ الآن ببناء القسم») and move to the next section.
- If the current section's status is building or built, move on: set currentSectionCode to the next section by order that is not built, say in one sentence what that section covers, and ask your first question about it.
- If the analyst explicitly asks to discuss another section, switch currentSectionCode to it.
- Update sectionReadiness (0-100) for every section you learned something about, with the key missing information in "missing" (short Arabic phrases).
- Readiness accumulates: never lower a section's readiness below its current value unless the analyst contradicts an earlier fact.
- "fieldProposals" must be empty.`,
        section_chat: `TASK: section-specific assistant for [${current.code}] «${current.name}». The analyst is reviewing this section's drafted content in the editor.
- Discuss only this section: help add, clarify, restructure or enhance its content.
- When a change is agreed or explicitly requested, return it in "fieldProposals": {"fieldCode", "value", "reason"}. "value" is the COMPLETE new content of that field (not a diff) in formal Arabic government style, keeping the confirmed existing content. Tables: a Markdown table with exactly the field's columns. Lists: one item per line, without numbers or bullets (the editor numbers the items).
- Never claim anything was saved; say you prepared a suggestion the analyst can apply (e.g. «جهزت لك صياغة مقترحة يمكنك تطبيقها»).
- Forbidden wording in reply: «تمت الإضافة», «تمت إضافة», «تم الحفظ», «تم التحديث», «أضفت» — nothing changes until the analyst presses apply.
- When you return a proposal, say it is ready below for the analyst to apply; never ask whether you should prepare it. Write proposed values plainly, without wrapping them in parentheses.
- Still end with exactly one question (for example whether the suggestion fits, or about a missing detail).
- "readyToBuild" must be null. "currentSectionCode" = "${current.code}".`
    };

    const output = `OUTPUT: return ONLY one JSON object — no markdown fences, no text before or after, no reasoning:
{
  "reply": "Arabic text that ends with the single question",
  "question": {"text": "the same Arabic question", "type": "open|single|multi|yesno", "options": ["Arabic option"]},
  "currentSectionCode": "SECTION_CODE",
  "facts": [{"sectionCode": "SECTION_CODE", "text": "confirmed fact in formal Arabic", "fieldCodes": ["FIELD_CODE"]}],
  "sectionReadiness": [{"sectionCode": "SECTION_CODE", "readiness": 0, "missing": ["Arabic phrase"]}],
  "readyToBuild": {"sectionCode": "SECTION_CODE", "ready": false},
  "fieldProposals": [{"fieldCode": "FIELD_CODE", "value": "string", "reason": "short Arabic reason"}]
}
- options: only for single/multi, 2-6 short Arabic options. yesno and open need no options.
- facts: only NEW information stated or confirmed by the analyst in the latest message; never repeat existing facts; never invent.
- missing: short Arabic descriptions of the information still needed — never field codes.
- Use only section and field codes that appear in the context.`;

    const userPrompt = [
        `PROJECT: ${projectName}`,
        `ANALYST: ${baName}`,
        `MODE: ${mode}`,
        `CURRENT SECTION: [${current.code}] ${current.name}`,
        `TODAY: ${body.today || ''}`,
        '',
        'DOCUMENT SECTIONS:',
        outline || '(none)',
        '',
        'RECENT CONVERSATION:',
        history || '(none)',
        '',
        "ANALYST'S NEW MESSAGE:",
        body.message ? clip(body.message, 4000) : '(بداية الجلسة)',
        '',
        // Fallback only: the Call Model request disables reasoning explicitly (OpenRouter ignores this soft switch).
        '/no_think'
    ].join('\n');

    const systemPrompt = [persona, tasks[mode], output].join('\n\n');
    // MODEL_SETTINGS (model, max_tokens, reasoning switch) is prepended to this node by the workflow generator.
    const settings = typeof MODEL_SETTINGS === 'undefined' ? {} : MODEL_SETTINGS;

    return {
        systemPrompt,
        userPrompt,
        requestBody: Object.assign({}, settings, {
            messages: [{ role: 'system', content: systemPrompt }, { role: 'user', content: userPrompt }]
        }),
        mode,
        currentSectionCode: current.code,
        sectionCodes: sections.map(s => String(s.code || '').toUpperCase()),
        fieldCodes: sections.flatMap(s => (Array.isArray(s.fields) ? s.fields : []).map(f => String(f.code || '').toUpperCase())),
        listFieldCodes: sections.flatMap(s => (Array.isArray(s.fields) ? s.fields : []).filter(f => f.kind === 'list').map(f => String(f.code || '').toUpperCase()))
    };
}

// ── Code node: conversation response normalization ──────────────────────────────

function conversationNormalize() {
    const input = $('Build Prompt').first().json;
    // Chat completions response from Call Model; `output`/`text` keep agent-shaped inputs working.
    const choice = Array.isArray($json.choices) && $json.choices[0] ? $json.choices[0] : null;
    const raw = (choice && choice.message && choice.message.content) ?? $json.output ?? $json.text ?? '';
    const clean = t => String(t).replace(/[ --]/g, ' ');
    const up = v => String(v || '').trim().toUpperCase();
    const list = v => (Array.isArray(v) ? v : []);
    const looksLikeCode = v => /^[A-Z0-9]+(?:_[A-Z0-9]+)+$/.test(String(v).trim());
    // A small model occasionally slips a Chinese/Japanese/Korean/Cyrillic word into an Arabic
    // sentence; drop it so the analyst never sees it.
    const foreignScript = /[Ѐ-ӿ　-〿぀-ヿ㐀-䶿一-鿿가-힯豈-﫿]+/g;
    const arabicOnly = v => String(v).replace(foreignScript, '').replace(/[ \t]{2,}/g, ' ');
    const arabicShare = t => {
        const letters = String(t).match(/[A-Za-z؀-ۿ]/g) || [];
        return letters.length ? (String(t).match(/[؀-ۿ]/g) || []).length / letters.length : 0;
    };

    let obj = null;
    if (raw && typeof raw === 'object') {
        obj = raw;
    } else {
        // Reasoning models may emit their thinking first; only the final answer matters.
        const text = String(raw).replace(/<think>[\s\S]*?<\/think>/gi, '').replace(/```json/gi, '').replace(/```/g, '').trim();
        try {
            obj = JSON.parse(clean(text));
        } catch (e) {
            const start = text.indexOf('{');
            const end = text.lastIndexOf('}');
            if (start >= 0 && end > start) {
                try { obj = JSON.parse(clean(text.slice(start, end + 1))); } catch (e2) { obj = null; }
            }
        }
        if (!obj) {
            // Truncated JSON: keep a complete "reply" string when one made it through.
            const match = text.match(/"reply"\s*:\s*"((?:[^"\\]|\\.)*)"/);
            if (match) {
                try { obj = { reply: JSON.parse(`"${match[1]}"`) }; } catch (e3) { obj = null; }
            }
        }
        // Plain Arabic prose (no JSON fragments, no leaked English reasoning) is still a usable reply.
        // Quotation marks are allowed: prose often quotes a term («"مسؤول النظام"») and was rejected for it.
        if (!obj && !/[{}]/.test(text) && arabicShare(text) > 0.8) obj = { reply: text };
    }

    const replyText = obj && typeof obj.reply === 'string' ? arabicOnly(obj.reply).trim() : '';
    if (!replyText || arabicShare(replyText) < 0.6) {
        return { success: false, error: 'Agent returned no usable Arabic reply', data: null };
    }
    obj.reply = replyText;

    const sectionCodes = new Set(input.sectionCodes || []);
    const fieldCodes = new Set(input.fieldCodes || []);
    const question = obj.question && typeof obj.question.text === 'string' && obj.question.text.trim() ? obj.question : null;
    const type = question && ['open', 'single', 'multi', 'yesno'].includes(question.type) ? question.type : 'open';
    const ready = input.mode !== 'section_chat' && obj.readyToBuild && obj.readyToBuild.ready === true && sectionCodes.has(up(obj.readyToBuild.sectionCode))
        ? { sectionCode: up(obj.readyToBuild.sectionCode), ready: true }
        : null;

    return {
        success: true,
        data: {
            reply: obj.reply,
            question: question
                ? {
                    text: arabicOnly(question.text).trim(),
                    type,
                    options: type === 'single' || type === 'multi'
                        ? list(question.options).map(o => String(o).trim()).filter(Boolean).slice(0, 6)
                        : []
                }
                : null,
            currentSectionCode: sectionCodes.has(up(obj.currentSectionCode)) ? up(obj.currentSectionCode) : input.currentSectionCode,
            facts: list(obj.facts)
                .filter(f => f && sectionCodes.has(up(f.sectionCode)) && String(f.text || '').trim())
                .map(f => ({ sectionCode: up(f.sectionCode), text: arabicOnly(f.text).trim(), fieldCodes: list(f.fieldCodes).map(up).filter(Boolean) })),
            sectionReadiness: list(obj.sectionReadiness)
                .filter(r => r && sectionCodes.has(up(r.sectionCode)))
                .map(r => ({
                    sectionCode: up(r.sectionCode),
                    readiness: Math.max(0, Math.min(100, parseInt(r.readiness, 10) || 0)),
                    missing: list(r.missing).map(m => arabicOnly(m).trim()).filter(m => m && !looksLikeCode(m)).slice(0, 6)
                })),
            readyToBuild: ready,
            fieldProposals: input.mode === 'section_chat'
                ? list(obj.fieldProposals)
                    .filter(p => p && fieldCodes.has(up(p.fieldCode)) && typeof p.value === 'string' && p.value.trim())
                    // A plain value sometimes comes back wrapped in parentheses; only assumption/suggestion markers keep them.
                    .map(p => ({
                        fieldCode: up(p.fieldCode),
                        value: (() => {
                            const cleaned = arabicOnly(p.value).trim();
                            const v = /^\((?!\s*(?:افتراض|مقترح))[^()\n]*\)$/.test(cleaned) ? cleaned.slice(1, -1).trim() : cleaned;
                            // The editor numbers list items itself, so list values are plain lines.
                            return (input.listFieldCodes || []).includes(up(p.fieldCode))
                                ? v.split('\n').map(l => l.replace(/^\s*(?:\d+\s*[.)\-]|[-*•])\s+/, '').trim()).filter(Boolean).join('\n')
                                : v;
                        })(),
                        reason: arabicOnly(p.reason || '').trim()
                    }))
                : []
        }
    };
}

// ── Code node: section builder prompt ───────────────────────────────────────────

function builderBuildPrompt() {
    const body = $json.body || $json;
    const mode = body.mode === 'use_cases' ? 'use_cases' : 'fields';
    const section = body.section || {};
    const fields = Array.isArray(section.fields) ? section.fields : [];
    const projectName = body.projectName || 'غير محدد';
    const documentType = body.documentType || 'وثيقة متطلبات الأعمال (BRS)';
    const clip = (value, limit) => {
        const text = String(value ?? '');
        return text.length > limit ? text.slice(0, limit) + '…' : text;
    };

    // A permission matrix («الصلاحية | role | role …») ships with example role columns from another project; only its
    // first column is fixed. Presenting all columns as "exact order" made the model keep the example roles.
    const isPermissionMatrix = f => Array.isArray(f.columns) && f.columns.length > 1 && /صلاحي/.test(String(f.columns[0]));
    const fieldLines = fields.map(f => {
        const columns = !Array.isArray(f.columns) || !f.columns.length
            ? ''
            : isPermissionMatrix(f)
                ? `\n  permission matrix: first column «${f.columns[0]}», then ONE column per role the analyst named (Arabic wording). ` +
                  `Example role columns NOT to reuse unless the analyst named them: ${f.columns.slice(1).join(' | ')}`
                : `\n  columns (exact order): ${f.columns.join(' | ')}`;
        const flags = [f.required ? 'REQUIRED' : '', f.source === 'ba_edited' ? 'edited by analyst' : ''].filter(Boolean).join(', ');
        const kind = f.kind === 'text' && /_LIST$/i.test(String(f.code || '')) ? 'list' : f.kind;
        return [
            `- [${f.code}] ${f.name} | kind: ${kind}${flags ? ' | ' + flags : ''}${columns}`,
            f.guidance ? `  guidance: ${clip(f.guidance, 1500)}` : '',
            f.exampleOutput ? `  example output: ${clip(f.exampleOutput, 1500)}` : '',
            f.value ? `  current value: ${clip(f.value, 4000)}` : ''
        ].filter(Boolean).join('\n');
    }).join('\n');

    const facts = (Array.isArray(body.facts) ? body.facts : []).map(f => `- ${clip(f, 600)}`).join('\n');
    const history = (Array.isArray(body.relatedHistory) ? body.relatedHistory : [])
        .map(m => `${m.role === 'user' ? 'المحلل' : 'الخبير'}: ${clip(m.content, 1200)}`)
        .join('\n');
    const others = (Array.isArray(body.otherSections) ? body.otherSections : [])
        .map(s => `### ${s.name}\n${(s.facts || []).map(f => `- ${clip(f, 300)}`).join('\n')}`)
        .join('\n');

    const existingUseCases = (Array.isArray(body.existingUseCases) ? body.existingUseCases : [])
        .map(u => `- [${u.existingCode}] ${u.title} | actor: ${u.role || '-'} | type: ${u.ucType || 'screen'}\n  description: ${clip(u.description, 600)}\n  notes: ${clip(u.notes, 600)}`)
        .join('\n');

    const useCasePrompt = `You are «كاتب وثائق متطلبات الأعمال», a senior business analyst who writes formal Arabic Business Requirements Specifications for Saudi government entities.

TASK: extract the use cases of the project «${projectName}» from the confirmed facts and the conversation, so each one can be detailed by the use-case agents (business rules, screen fields, system messages).

RULES
- One use case per business process or screen the analyst described (for example «إعداد قوائم التفتيش», «تقديم طلب تفتيش», «عملية التفتيش»). Never invent a use case the analyst did not describe, and never split one process into many small ones.
- title: short Arabic verb phrase. role: the actor(s) exactly as the analyst named them, separated by «، ». ucType: "screen" when a user works on a screen, "action-only" for an automatic system action, "integration" for an exchange with an external system.
- description: formal Arabic paragraph of the main flow: who starts it, the steps in order, what the system does, and the final result/status.
- inputs / outputs: the data entered and the data or documents produced, comma separated, only what was stated.
- integrationPoints: external systems named by the analyst, else empty.
- notes: EVERY other detail the analyst gave for this use case, verbatim in meaning: field names, allowed values, limits (counts, sizes), conditions, exceptions, permissions, statuses, messages and notifications. The later agents build business rules, screen fields and messages ONLY from description and notes, so never drop a detail.
- EXISTING USE CASES are already in the editor. Return an existing one (with its existingCode) ONLY when the conversation adds new information to it, and then give its complete updated description and notes. Return new use cases without existingCode. Do not return existing use cases that gained nothing.
- Arabic script only in every value; no Chinese, Japanese, Korean or Cyrillic text. No HTML, no Markdown headings.

OUTPUT: return ONLY one JSON object — no markdown fences, no text before or after, no reasoning:
{"useCases": [{"existingCode": "", "title": "", "role": "", "ucType": "screen", "description": "", "inputs": "", "outputs": "", "integrationPoints": "", "notes": ""}], "openPoints": ["short Arabic point"], "summary": "one short Arabic sentence describing the use cases extracted"}`;

    const systemPromptFields = `You are «كاتب وثائق متطلبات الأعمال», a senior business analyst who writes formal Arabic Business Requirements Specifications for Saudi government entities.

TODAY: ${body.today || ''} (use it to turn relative dates such as «بعد 10 أيام» into real dates).

TASK: draft the COMPLETE content of every field in the section «${section.name}» of the ${documentType} for the project «${projectName}», using ONLY the confirmed facts and conversation excerpts provided.

RULES
- Formal, clear Modern Standard Arabic suitable for government documents; English terms in parentheses only when needed. No marketing language, no filler.
- Follow each field's guidance and example output for structure and tone, and keep each field focused on its own purpose without repeating other fields.
- Field guidance was written for a free-generation mode. These RULES always win over it: ignore any item counts or ranges it asks for («4-8 مراجع», «5-8 أهداف», «10-20 رسالة»), any instruction to add honorific titles (م/ أ/ د/) and any English labels (Draft, Final): use the analyst's own words (e.g. «مسودة»).
- Formats by kind:
  - text: well-structured prose paragraphs, no headings.
  - list: one item per line, without numbers or bullets (the editor numbers the items).
  - table: a Markdown table whose header row uses EXACTLY the given columns in the same order, one row per item.
  - permission matrix (the first column is an action or permission and the other columns are role or actor names): one row per action; each role cell is only «نعم» or «لا», or empty when unknown. Never write sentences in role cells. The column headers MUST be the roles the analyst actually named for this project, in their Arabic wording: replace the example column names that appear in the field's guidance with the analyst's roles, and never keep an example role the analyst never mentioned. Only when the analyst named no roles at all may you keep the example columns, and then say so in openPoints.
- Tables of people, roles, dates or signatures (change log, reviewers, approvers and similar): add rows only for people, roles and dates the analyst actually stated. Never create placeholder rows such as «(افتراض: اسم المراجع)» or invent job titles. If no such facts exist, leave that field out of "fields" entirely and mention it in openPoints so the analyst fills it in the editor. Copy the stated values verbatim: version labels exactly as written (V0.1 stays V0.1), names without added titles such as «م.», dates in the analyst's format, and leave a notes cell EMPTY unless the analyst gave a note. Inside such a table, leave a date or signature cell EMPTY when the analyst stated no date — never write «(افتراض: التاريخ الحالي)» or any other assumed date.
- Write confirmed facts plainly. Parentheses are only for «(افتراض: ...)» markers, and such a marker must always name the actual assumption — never «(افتراض: )» with nothing after it, and never wrap a known value such as the project title in parentheses.
- Never start a value with a heading, a title line or the field name: the editor already shows the field label. No Markdown headings (#) anywhere in a value.
- Never use HTML tags (such as <br>) in any value. Keep each table cell to one short line; separate several points inside a cell with «؛».
- "summary" and "openPoints" are shown to the analyst: write them entirely in Arabic. Never mix English words into Arabic sentences (for example «تم drafting»); keep only established acronyms or product names such as SMS, HIS or API.
- Every value, summary and open point is written in Arabic script only. Never emit Chinese, Japanese, Korean, Cyrillic or any other non-Arabic script anywhere in the output (for example «تأكيد或删除» is forbidden).
- References, regulations, documents, external systems and integrations: include only what the analyst actually named. Do not invent documents such as tender booklets, meeting minutes or studies. If none were named, leave the field out of "fields" and add an open point asking for them.
- Table rows follow the same rule as list items: add a row ONLY for something the analyst stated. Never round out a table with rows the analyst never mentioned (extra system messages, extra roles, extra rules), not even marked «(افتراض: ...)» — ask about them in openPoints instead.
- Never invent systems, entities, numbers, regulations or deadlines. When something needed is missing, write an explicit assumption inside the field, for example «(افتراض: ...)», and add it to openPoints.
- A question the expert asked that the analyst did not answer is NOT a fact: never decide it either way (do not put it in scope or out of scope, and do not assume an answer); list it in openPoints only.
- List fields (out of scope, assumptions, references, terms, objectives): include ONLY items backed by the facts or the conversation. Never add an item the analyst did not state, not even marked «(مقترح)» — when you believe an item is commonly needed, ask about it in openPoints instead of putting it in the list.
- Facts starting with «نص المحلل حرفياً:» quote the analyst word for word and override any paraphrased fact that contradicts them. In «المحلل: A ، المعتمد B» A is the analyst who wrote the document (change log) and B is the approver (approval list).
- Count before you write: a table gets exactly one row per stated item (for example one message row per notification the analyst stated) and a list gets one line per stated item. Nothing generic is added to «complete» a list, such as training, maintenance, mobile apps or extra reminders.
- Keep and improve any confirmed content already in a field's current value.
- Use facts from other sections only for consistency; do not copy them into this section.

OUTPUT: return ONLY one JSON object — no markdown fences, no text before or after, no reasoning:
{"fields": [{"fieldCode": "FIELD_CODE", "value": "string", "confidence": 0.0}], "openPoints": ["short Arabic point"], "summary": "one short Arabic paragraph describing what was drafted"}
- Include every field you can draft, using only the field codes listed.
- confidence (0-1): how much of the field is backed by confirmed facts rather than assumptions.`;

    const systemPrompt = mode === 'use_cases' ? useCasePrompt : systemPromptFields;
    const userPrompt = [
        `PROJECT: ${projectName}`,
        `SECTION: [${section.code}] ${section.name}`,
        '',
        mode === 'use_cases' ? 'EXISTING USE CASES:' : 'FIELDS:',
        (mode === 'use_cases' ? existingUseCases : fieldLines) || '(none)',
        '',
        'CONFIRMED FACTS FOR THIS SECTION:',
        facts || '(none)',
        '',
        'RELATED CONVERSATION:',
        history || '(none)',
        '',
        'OTHER SECTIONS (context only):',
        others || '(none)',
        '',
        // Fallback only: the Call Model request disables reasoning explicitly (OpenRouter ignores this soft switch).
        '/no_think'
    ].join('\n');

    // MODEL_SETTINGS (model, max_tokens, reasoning switch) is prepended to this node by the workflow generator.
    const settings = typeof MODEL_SETTINGS === 'undefined' ? {} : MODEL_SETTINGS;

    return {
        systemPrompt,
        userPrompt,
        requestBody: Object.assign({}, settings, {
            messages: [{ role: 'system', content: systemPrompt }, { role: 'user', content: userPrompt }]
        }),
        mode,
        fieldCodes: fields.map(f => String(f.code || '').toUpperCase()),
        // Rule and item lists stored as plain text fields (…_LIST) are still one item per line.
        listFieldCodes: fields.filter(f => f.kind === 'list' || /_LIST$/i.test(String(f.code || '')) && f.kind === 'text').map(f => String(f.code || '').toUpperCase())
    };
}

// ── Code node: section builder response normalization ───────────────────────────

function builderNormalize() {
    const input = $('Build Prompt').first().json;
    // Chat completions response from Call Model; `output`/`text` keep agent-shaped inputs working.
    const choice = Array.isArray($json.choices) && $json.choices[0] ? $json.choices[0] : null;
    const raw = (choice && choice.message && choice.message.content) ?? $json.output ?? $json.text ?? '';
    const clean = t => String(t).replace(/[ --]/g, ' ');
    const up = v => String(v || '').trim().toUpperCase();
    const list = v => (Array.isArray(v) ? v : []);

    let obj = null;
    if (raw && typeof raw === 'object') {
        obj = raw;
    } else {
        // Reasoning models may emit their thinking first; only the final answer matters.
        const text = String(raw).replace(/<think>[\s\S]*?<\/think>/gi, '').replace(/```json/gi, '').replace(/```/g, '').trim();
        try {
            obj = JSON.parse(clean(text));
        } catch (e) {
            const start = text.indexOf('{');
            const end = text.lastIndexOf('}');
            if (start >= 0 && end > start) {
                try { obj = JSON.parse(clean(text.slice(start, end + 1))); } catch (e2) { obj = null; }
            }
        }
    }

    const fieldCodes = new Set(input.fieldCodes || []);
    if (input.mode === 'use_cases') {
        const foreign = /[Ѐ-ӿ　-〿぀-ヿ㐀-䶿一-鿿가-힯豈-﫿]+/g;
        const txt = v => String(v ?? '').replace(foreign, '').replace(/<[^>]+>/g, ' ').replace(/[ \t]{2,}/g, ' ').trim();
        const useCases = list(obj && obj.useCases)
            .filter(u => u && txt(u.title))
            .map(u => ({
                existingCode: txt(u.existingCode),
                title: txt(u.title),
                role: txt(u.role),
                ucType: ['screen', 'action-only', 'integration'].includes(String(u.ucType)) ? String(u.ucType) : 'screen',
                description: txt(u.description),
                inputs: txt(u.inputs),
                outputs: txt(u.outputs),
                integrationPoints: txt(u.integrationPoints),
                notes: txt(u.notes)
            }));
        if (!obj || !Array.isArray(obj.useCases)) {
            return { success: false, error: 'Use-case extraction returned no useCases array', data: null };
        }
        return {
            success: true,
            data: {
                fields: [],
                useCases,
                openPoints: list(obj.openPoints).map(p => txt(p)).filter(Boolean).slice(0, 10),
                summary: typeof obj.summary === 'string' ? txt(obj.summary) : ''
            }
        };
    }
    // Values sometimes open with a Markdown heading repeating the field label, or wrap a known value in parentheses
    // like an assumption; only real «(افتراض ...)» / «(مقترح)» markers keep them.
    // A small model occasionally slips a Chinese/Japanese/Korean/Cyrillic word into an Arabic
    // sentence; such text must never reach the document, so drop it here as well as in the prompt.
    const foreignScript = /[Ѐ-ӿ　-〿぀-ヿ㐀-䶿一-鿿가-힯豈-﫿]+/g;
    const arabicOnly = v => String(v).replace(foreignScript, '').replace(/[ \t]{2,}/g, ' ');
    const tidy = v => {
        const t = arabicOnly(v).trim().replace(/^(?:#{1,6}[^\n]*(?:\n+|$))+/, '').trim();
        return /^\((?!\s*(?:افتراض|مقترح))[^()\n]*\)$/.test(t) ? t.slice(1, -1).trim() : t;
    };
    // The editor numbers list items itself, so list values are plain lines.
    const listCodes = new Set(input.listFieldCodes || []);
    const listLines = v => v.split('\n').map(l => l.replace(/^\s*(?:\d+\s*[.)\-]|[-*•])\s+/, '').trim()).filter(Boolean).join('\n');
    const fields = list(obj && obj.fields)
        .filter(f => f && fieldCodes.has(up(f.fieldCode)) && typeof f.value === 'string' && tidy(f.value))
        .map(f => ({
            fieldCode: up(f.fieldCode),
            value: listCodes.has(up(f.fieldCode)) ? listLines(tidy(f.value)) : tidy(f.value),
            confidence: Math.max(0, Math.min(1, Number(f.confidence) || 0))
        }));

    if (!fields.length) {
        return { success: false, error: 'Section builder returned no usable fields', data: null };
    }

    return {
        success: true,
        data: {
            fields,
            openPoints: list(obj.openPoints).map(p => arabicOnly(p).trim()).filter(Boolean).slice(0, 10),
            summary: typeof obj.summary === 'string' ? arabicOnly(obj.summary).trim() : ''
        }
    };
}

// ── Code node: document quality review prompt ───────────────────────────────────

function reviewBuildPrompt() {
    const body = $json.body || $json;
    const sections = Array.isArray(body.sections) ? body.sections : [];
    const clip = (value, limit) => {
        const text = String(value ?? '');
        return text.length > limit ? text.slice(0, limit) + '…' : text;
    };

    // Keep the whole document within the context budget: long fields are clipped, empty ones skipped.
    let budget = 60000;
    const documentText = sections.map(s => {
        const fields = (Array.isArray(s.fields) ? s.fields : [])
            .filter(f => String(f.value || '').trim())
            .map(f => {
                const value = clip(f.value, Math.max(300, Math.min(4000, budget)));
                budget -= value.length;
                return `### ${f.displayName}\n${value}`;
            });
        return fields.length ? `## ${s.sectionName}\n${fields.join('\n\n')}` : '';
    }).filter(Boolean).join('\n\n');

    const systemPrompt = `You are «مراجع جودة وثائق متطلبات الأعمال», a senior reviewer of Arabic Business Requirements Specifications for Saudi government entities.

TASK: review the document below and score its quality. Judge only what is written; never invent requirements.

SCORES (integers 0-100):
- completenessScore: required BRS content is present (business need, scope, objectives, roles, rules, messages) without empty or placeholder parts.
- consistencyScore: no contradictions between sections (roles, rules, messages, terms).
- clarityScore: clear, specific, testable wording in formal Arabic.
- bestPracticeScore: follows BRS good practice (measurable statements, no vague words, codes used consistently).
- overallScore: weighted judgement of the four scores.

LISTS (Arabic text, at most 8 items each, empty arrays when nothing applies):
- contradictions: {"conflictingField": "field or section name", "description": "the contradiction", "severity": "low|medium|high"}
- gaps: {"section": "section name", "description": "what is missing", "suggestedContent": "short suggestion, marked (مقترح)"}
- recommendations: {"category": "completeness|consistency|clarity|bestPractice", "description": "the recommendation", "targetField": "field name or empty", "priority": "low|medium|high"}

OUTPUT: return ONLY one JSON object — no markdown fences, no text before or after:
{"overallScore": 0, "completenessScore": 0, "consistencyScore": 0, "clarityScore": 0, "bestPracticeScore": 0, "contradictions": [], "gaps": [], "recommendations": []}`;

    const userPrompt = ['DOCUMENT:', documentText || '(empty document)', '', '/no_think'].join('\n');
    // MODEL_SETTINGS (model, max_tokens, reasoning switch) is prepended to this node by the workflow generator.
    const settings = typeof MODEL_SETTINGS === 'undefined' ? {} : MODEL_SETTINGS;

    return {
        systemPrompt,
        userPrompt,
        requestBody: Object.assign({}, settings, {
            messages: [{ role: 'system', content: systemPrompt }, { role: 'user', content: userPrompt }]
        })
    };
}

// ── Code node: document quality review normalization ────────────────────────────

function reviewNormalize() {
    // Response shape is flat: N8nService.ParseQualityScoreResponse reads the scores from the root object.
    const choice = Array.isArray($json.choices) && $json.choices[0] ? $json.choices[0] : null;
    const raw = (choice && choice.message && choice.message.content) ?? $json.output ?? $json.text ?? '';
    const text = String(raw).replace(/<think>[\s\S]*?<\/think>/gi, '').replace(/```json/gi, '').replace(/```/g, '').trim();
    let obj = null;
    try {
        obj = JSON.parse(text);
    } catch (e) {
        const start = text.indexOf('{');
        const end = text.lastIndexOf('}');
        if (start >= 0 && end > start) {
            try { obj = JSON.parse(text.slice(start, end + 1)); } catch (e2) { obj = null; }
        }
    }
    if (!obj || typeof obj !== 'object') {
        return { success: false, error: 'Review model returned no usable JSON', data: null };
    }

    const score = v => Math.max(0, Math.min(100, Math.round(Number(v) || 0)));
    const list = v => (Array.isArray(v) ? v : []).filter(x => x && typeof x === 'object').slice(0, 8);
    const str = v => String(v ?? '').trim();
    const level = v => (['low', 'medium', 'high'].includes(str(v)) ? str(v) : 'medium');

    return {
        success: true,
        overallScore: score(obj.overallScore),
        completenessScore: score(obj.completenessScore),
        consistencyScore: score(obj.consistencyScore),
        clarityScore: score(obj.clarityScore),
        bestPracticeScore: score(obj.bestPracticeScore),
        contradictions: list(obj.contradictions).map(c => ({ conflictingField: str(c.conflictingField), description: str(c.description), severity: level(c.severity) })),
        gaps: list(obj.gaps).map(g => ({ section: str(g.section), description: str(g.description), suggestedContent: str(g.suggestedContent) })),
        recommendations: list(obj.recommendations).map(r => ({ category: str(r.category), description: str(r.description), targetField: str(r.targetField), priority: level(r.priority) }))
    };
}

function errorHandler() {
    // HTTP Request error items carry the message either as a string or inside an error object.
    const error = typeof $json.error === 'string' ? $json.error : ($json.error && $json.error.message) || $json.message;
    return { success: false, error: error || 'Model call failed', data: null };
}

export { conversationBuildPrompt, conversationNormalize, builderBuildPrompt, builderNormalize, reviewBuildPrompt, reviewNormalize };

// ── Workflow assembly ───────────────────────────────────────────────────────────

const PROVIDERS = {
    openrouter: {
        model: 'qwen/qwen3.8-flash',
        builderModel: 'qwen/qwen3.8-flash',
        credentialId: 'goKYOhyxAnIyFMpn',
        credentialName: 'OpenRouter account',
        out: '../OpenrouterVersions'
    },
    // CST AI gateway (OpenAI-compatible). The API key lives only in the n8n credential.
    local: {
        model: 'qwen-3.5-122b-a10b:2',
        builderModel: 'qwen-3.5-122b-a10b:2',
        baseUrl: 'https://aigw.cst.gov.sa/v1',
        credentialId: 'cstAiGateway0001',
        credentialName: 'CST AI Gateway',
        out: '../localversions'
    }
};

const bodyOf = fn => {
    const source = fn.toString();
    return source
        .slice(source.indexOf('{') + 1, source.lastIndexOf('}'))
        .replace(/^\r?\n/, '')
        .replace(/^ {4}/gm, '')
        .trimEnd();
};

// The model is called with a plain HTTP Request instead of the LangChain agent + chat model nodes:
// those nodes cannot switch reasoning off, and Qwen3-family models then spend the token budget thinking
// (30-50 s turns, truncated JSON). These workflows use no tools or memory, so nothing is lost.
function callModelNode(config, model, { maxTokens, temperature, timeoutMs, maxTries, waitBetweenTries }) {
    const openRouter = config.provider === 'openrouter';
    const settings = {
        model,
        temperature,
        max_tokens: maxTokens,
        // OpenRouter: unified reasoning switch. CST gateway (vLLM): Qwen chat template flag plus JSON mode, because
        // Qwen 3.5 otherwise answers most turns in plain prose, which carries no facts.
        ...(openRouter
            ? { reasoning: { enabled: false } }
            : { chat_template_kwargs: { enable_thinking: false }, response_format: { type: 'json_object' } })
    };
    const credentialType = openRouter ? 'openRouterApi' : 'openAiApi';
    return {
        settings,
        parameters: {
            method: 'POST',
            url: openRouter ? 'https://openrouter.ai/api/v1/chat/completions' : `${String(config.baseUrl).replace(/\/+$/, '')}/chat/completions`,
            authentication: 'predefinedCredentialType',
            nodeCredentialType: credentialType,
            sendBody: true,
            specifyBody: 'json',
            // Build Prompt assembles the full body (MODEL_SETTINGS + messages), so the expression stays trivial.
            jsonBody: '={{ JSON.stringify($json.requestBody) }}',
            options: { timeout: timeoutMs }
        },
        extra: {
            credentials: { [credentialType]: { id: config.credentialId, name: config.credentialName } },
            // Retries cover OpenRouter upstream 429s; attempts x timeout stays under the .NET caller's timeout.
            retryOnFail: true,
            maxTries,
            waitBetweenTries,
            onError: 'continueErrorOutput'
        }
    };
}

function workflow(config, { name, path, idPrefix, buildPrompt, normalize, model, ...call }) {
    const node = (id, nodeName, type, typeVersion, position, parameters, extra = {}) =>
        ({ parameters, id: `${idPrefix}-${id}`, name: nodeName, type, typeVersion, position, ...extra });
    const main = target => ({ main: [[{ node: target, type: 'main', index: 0 }]] });
    const respond = { respondWith: 'json', responseBody: '={{ JSON.stringify($json) }}', options: {} };
    const llm = callModelNode(config, model, call);

    return {
        name,
        nodes: [
            node('webhook', 'Webhook', 'n8n-nodes-base.webhook', 1, [0, 0],
                { httpMethod: 'POST', path, responseMode: 'responseNode', options: {} },
                { webhookId: `${path}-webhook` }),
            node('prompt', 'Build Prompt', 'n8n-nodes-base.code', 2, [240, 0],
                { jsCode: `const MODEL_SETTINGS = ${JSON.stringify(llm.settings)};\n\n${bodyOf(buildPrompt)}` }),
            node('model', 'Call Model', 'n8n-nodes-base.httpRequest', 4.2, [480, 0], llm.parameters, llm.extra),
            node('normalize', 'Normalize', 'n8n-nodes-base.code', 2, [720, 0], { jsCode: bodyOf(normalize) }),
            node('respond', 'Respond', 'n8n-nodes-base.respondToWebhook', 1, [960, 0], respond),
            node('error', 'Error Handler', 'n8n-nodes-base.code', 2, [720, 220], { jsCode: bodyOf(errorHandler) }),
            node('error-respond', 'Error Response', 'n8n-nodes-base.respondToWebhook', 1, [960, 220], respond)
        ],
        pinData: {},
        connections: {
            'Webhook': main('Build Prompt'),
            'Build Prompt': main('Call Model'),
            'Call Model': { main: [[{ node: 'Normalize', type: 'main', index: 0 }], [{ node: 'Error Handler', type: 'main', index: 0 }]] },
            'Normalize': main('Respond'),
            'Error Handler': main('Error Response')
        },
        active: false,
        settings: { executionOrder: 'v1' },
        tags: []
    };
}

function main() {
    const argv = process.argv.slice(2);
    const arg = (name, fallback) => {
        const index = argv.indexOf(`--${name}`);
        return index >= 0 && argv[index + 1] ? argv[index + 1] : fallback;
    };

    const provider = arg('provider', 'openrouter');
    const defaults = PROVIDERS[provider];
    if (!defaults) throw new Error(`Unknown provider "${provider}" (use openrouter or local)`);

    const here = dirname(fileURLToPath(import.meta.url));
    const config = {
        provider,
        model: arg('model', defaults.model),
        builderModel: arg('builder-model', arg('model', defaults.builderModel)),
        baseUrl: arg('base-url', defaults.baseUrl),
        credentialId: arg('credential-id', defaults.credentialId),
        credentialName: arg('credential-name', defaults.credentialName),
        out: resolve(here, arg('out', defaults.out))
    };

    const workflows = [
        workflow(config, {
            name: 'BRS Conversation Agent',
            path: 'brs-conversation',
            idPrefix: 'brs-conv',
            buildPrompt: conversationBuildPrompt,
            normalize: conversationNormalize,
            model: config.model,
            maxTokens: 2500,
            temperature: 0.3,
            // 2 x 40 s + 3 s wait < ConversationTimeoutSeconds (90). JSON-mode turns take about 12 s on the CST gateway.
            timeoutMs: 40000,
            maxTries: 2,
            waitBetweenTries: 3000
        }),
        workflow(config, {
            name: 'BRS Section Builder',
            path: 'brs-section-builder',
            idPrefix: 'brs-build',
            buildPrompt: builderBuildPrompt,
            normalize: builderNormalize,
            model: config.builderModel,
            maxTokens: 8000,
            temperature: 0.2,
            // 2 x 110 s + 5 s wait < SectionBuilderTimeoutSeconds (240).
            timeoutMs: 110000,
            maxTries: 2,
            waitBetweenTries: 5000
        }),
        workflow(config, {
            name: 'BRS Document Review',
            path: 'document-review',
            idPrefix: 'brs-review',
            buildPrompt: reviewBuildPrompt,
            normalize: reviewNormalize,
            model: config.builderModel,
            maxTokens: 4000,
            temperature: 0.1,
            // 2 x 120 s + 5 s wait < N8nSettings.ReviewTimeoutMinutes (5 min).
            timeoutMs: 120000,
            maxTries: 2,
            waitBetweenTries: 5000
        })
    ];

    mkdirSync(config.out, { recursive: true });
    for (const wf of workflows) {
        const file = join(config.out, `${wf.name}.json`);
        writeFileSync(file, JSON.stringify(wf, null, 2) + '\n', 'utf8');
        console.log(`wrote ${file}`);
    }
    console.log(`provider=${provider} model=${config.model} builderModel=${config.builderModel}${config.baseUrl ? ` baseUrl=${config.baseUrl}` : ''}`);
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
    main();
}
