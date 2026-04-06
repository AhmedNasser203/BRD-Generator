#!/usr/bin/env python3
"""Patch Document AI Generator n8n workflow to add fieldType/columns support."""
import json, sys, io
sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8', errors='replace')

WORKFLOW_PATH = r"D:\Apps\AiGeneratorApp\_Files\n8n\Document AI Generator.json"

# ── New jsCode for Data Analyzer ──────────────────────────────────────────────
DATA_ANALYZER_CODE = """\
const requestData = $json.body;

const sessionId = requestData.sessionId;
const displayName = requestData.displayName;
const fieldValue = requestData.fieldValue;
const fieldPrompt = requestData.prompt;
const processingType = requestData.dataProcessingTypeId || 2;
const projectName = requestData.projectName || '';
const documentType = requestData.documentType || 'Business Requirements Specification';
const modelHint = requestData.modelHint || 'light';
const fieldType = requestData.fieldType || 1;   // 1=Text,2=Textarea,7=List,8=StructuredList,9=MessageStructure,10=TermsStructure
const columns = requestData.columns || [];

// Context fields from server (cross-field awareness)
const previousFields = requestData.previousFields || [];
const sameSectionFields = previousFields.filter(f => f.isSameSection);
const otherSectionFields = previousFields.filter(f => !f.isSameSection);

return {
  sessionId,
  displayName,
  fieldValue,
  prompt: fieldPrompt,
  processingType,
  projectName,
  documentType,
  modelHint,
  fieldType,
  columns,
  previousFields,
  sameSectionFields,
  otherSectionFields,
  timestamp: new Date().toISOString()
};"""

# ── New jsCode for Context Builder ────────────────────────────────────────────
CONTEXT_BUILDER_CODE = """\
// Build BRD-aware system prompt from session context + per-field expert prompt
const data = $json;

const sameSection = (data.sameSectionFields || [])
  .map(f => `[${f.fieldDisplayName}]: ${(f.aiEnhancedValue || f.fieldValue || '').substring(0, 300)}`)
  .join('\\n');

const otherSections = (data.otherSectionFields || [])
  .map(f => `[${f.sectionName} > ${f.fieldDisplayName}]: ${(f.aiEnhancedValue || f.fieldValue || '').substring(0, 200)}`)
  .join('\\n');

const fieldPrompt = data.prompt || '';
const fieldType = data.fieldType || 1;
const columns = data.columns || [];

// Build field-type-specific format instructions
let formatInstructions = '';
if (fieldType === 7) {
  formatInstructions = `
--- تنسيق الإخراج المطلوب ---
يجب أن تكون قيمة "enhancedValue" مصفوفة JSON من النصوص:
["العنصر الأول", "العنصر الثاني", "العنصر الثالث"]
لا تستخدم قوائم نقطية أو ترقيم أو أي تنسيق آخر — فقط مصفوفة JSON.`;
} else if (fieldType === 8 && columns.length > 0) {
  const sampleObj = columns.reduce((acc, col) => { acc[col] = '...'; return acc; }, {});
  formatInstructions = `
--- تنسيق الإخراج المطلوب ---
يجب أن تكون قيمة "enhancedValue" مصفوفة JSON من الكائنات بالأعمدة التالية بالضبط:
${columns.join(', ')}
مثال: [${JSON.stringify(sampleObj)}]
لا تستخدم جداول Markdown أو أي تنسيق آخر — فقط مصفوفة JSON.`;
} else if (fieldType === 9) {
  const msgCols = columns.length > 0 ? columns : ['الرمز', 'النص', 'النوع', 'القناة'];
  const sampleMsg = msgCols.reduce((acc, col) => { acc[col] = '...'; return acc; }, {});
  formatInstructions = `
--- تنسيق الإخراج المطلوب ---
يجب أن تكون قيمة "enhancedValue" مصفوفة JSON من كائنات الرسائل بالأعمدة:
${msgCols.join(', ')}
مثال: [${JSON.stringify(sampleMsg)}]
لا تستخدم جداول Markdown — فقط مصفوفة JSON.`;
} else if (fieldType === 10) {
  const termCols = columns.length > 0 ? columns : ['المصطلح', 'التعريف'];
  const sampleTerm = termCols.reduce((acc, col) => { acc[col] = '...'; return acc; }, {});
  formatInstructions = `
--- تنسيق الإخراج المطلوب ---
يجب أن تكون قيمة "enhancedValue" مصفوفة JSON من كائنات المصطلحات بالأعمدة:
${termCols.join(', ')}
مثال: [${JSON.stringify(sampleTerm)}]
لا تستخدم جداول Markdown — فقط مصفوفة JSON.`;
}

const systemPrompt = `أنت محلل أعمال خبير متخصص في كتابة وثائق متطلبات الأعمال (BRD/BRS) باللغة العربية.

نوع الوثيقة: ${data.documentType || 'وثيقة متطلبات الأعمال'}
المشروع: ${data.projectName || 'غير محدد'}
الحقل الحالي: ${data.displayName}

${fieldPrompt ? '--- تعليمات خاصة بهذا الحقل ---\\n' + fieldPrompt + '\\n' : ''}
--- الحقول المكتملة في نفس القسم ---
${sameSection || '(لا يوجد بعد)'}

--- الحقول المكتملة في أقسام أخرى (ملخص) ---
${otherSections || '(لا يوجد بعد)'}
${formatInstructions}

مهمتك:
1. حسّن محتوى الحقل ليتوافق مع معايير BRD المهنية
2. تحقق من عدم وجود تناقضات مع الحقول السابقة
3. حوّل المتطلبات الغامضة إلى معايير SMART قابلة للقياس
4. اكتب بالعربية الفصحى المهنية

أرجع JSON بهذا التنسيق:
\`\`\`json
{
  "enhancedValue": <المحتوى المحسّن — نص أو مصفوفة JSON حسب نوع الحقل>,
  "contradictions": [{"conflictingField": "<اسم الحقل>", "description": "<وصف التناقض>", "severity": "low|medium|high"}],
  "suggestions": ["<اقتراح تحسين 1>", "<اقتراح تحسين 2>"]
}
\`\`\``;

return {
  ...data,
  systemPrompt
};"""

# ── New jsCode for Response Merger ────────────────────────────────────────────
RESPONSE_MERGER_CODE = """\
const items = $input.all();
const data = items[0].json;

// Parse AI response: extract enhanced value, contradictions, suggestions
let outputText = data.output || '';
let contradictions = [];
let suggestions = [];

try {
  let jsonStr = outputText;
  const jsonMatch = outputText.match(/```json([\\s\\S]*?)```/);
  if (jsonMatch) jsonStr = jsonMatch[1].trim();

  const braceStart = jsonStr.indexOf('{');
  if (braceStart >= 0) {
    jsonStr = jsonStr.substring(braceStart);
    const parsed = JSON.parse(jsonStr);
    outputText = parsed.enhancedValue ?? parsed.output ?? outputText;
    contradictions = parsed.contradictions || [];
    suggestions = parsed.suggestions || [];
  }
} catch(e) {
  // Output is plain text — keep as-is
}

// For structured field types, validate and normalise to JSON string
const fieldType = data.fieldType || 1;
const columns = data.columns || [];
const STRUCTURED_TYPES = [7, 8, 9, 10];

if (STRUCTURED_TYPES.includes(fieldType)) {
  if (typeof outputText === 'object' && outputText !== null) {
    // Already parsed object/array — stringify
    outputText = JSON.stringify(outputText);
  } else if (typeof outputText === 'string') {
    try {
      let cleaned = outputText.trim();
      // Strip code fences
      const codeMatch = cleaned.match(/```(?:json)?([\\s\\S]*?)```/);
      if (codeMatch) cleaned = codeMatch[1].trim();
      // Find JSON start
      const arrStart = cleaned.indexOf('[');
      const objStart = cleaned.indexOf('{');
      let jsonStart = -1;
      if (arrStart >= 0 && objStart >= 0) jsonStart = Math.min(arrStart, objStart);
      else if (arrStart >= 0) jsonStart = arrStart;
      else if (objStart >= 0) jsonStart = objStart;
      if (jsonStart > 0) cleaned = cleaned.substring(jsonStart);

      const parsed = JSON.parse(cleaned);
      outputText = JSON.stringify(parsed);
    } catch(e) {
      // Try markdown table → JSON conversion
      const lines = outputText.split('\\n').filter(l => l.trim());
      const tableLines = lines.filter(l => l.includes('|'));
      if (tableLines.length >= 3) {
        try {
          const headers = tableLines[0].split('|').map(h => h.trim()).filter(Boolean);
          const dataRows = tableLines.slice(2);
          const result = dataRows.map(row => {
            const cells = row.split('|').map(c => c.trim()).filter(Boolean);
            const obj = {};
            headers.forEach((h, i) => { obj[h] = cells[i] || ''; });
            return obj;
          }).filter(obj => Object.values(obj).some(v => v));
          if (result.length > 0) outputText = JSON.stringify(result);
        } catch(e2) { /* keep as-is */ }
      }
      if (!outputText.startsWith('[') && !outputText.startsWith('{')) {
        suggestions.push('تنبيه: تعذّر تحويل الإخراج إلى JSON — الرجاء مراجعة البيانات يدوياً');
      }
    }
  }
}

return {
  success: true,
  output: outputText,
  contradictions,
  suggestions,
  metadata: {
    modelHint: data.modelHint || 'unknown',
    timestamp: new Date().toISOString()
  }
};"""

# ── Patch the workflow ─────────────────────────────────────────────────────────
with open(WORKFLOW_PATH, 'r', encoding='utf-8') as f:
    workflow = json.load(f)

patched = 0
for node in workflow['nodes']:
    nid = node.get('id', '')
    name = node.get('name', '')
    if nid == 'b9de238b-864f-4f75-953a-ab2449e02b9c' or name == 'Data Analyzer':
        node['parameters']['jsCode'] = DATA_ANALYZER_CODE
        print(f"  Patched: Data Analyzer")
        patched += 1
    elif nid == 'context-builder-001' or name == 'Context Builder':
        node['parameters']['jsCode'] = CONTEXT_BUILDER_CODE
        print(f"  Patched: Context Builder")
        patched += 1
    elif nid == '84c1f897-8ef4-466d-a0e5-571d539a786c' or name == 'Response Merger':
        node['parameters']['jsCode'] = RESPONSE_MERGER_CODE
        print(f"  Patched: Response Merger")
        patched += 1

with open(WORKFLOW_PATH, 'w', encoding='utf-8') as f:
    json.dump(workflow, f, ensure_ascii=False, indent=2)

print(f"\nDone. {patched}/3 nodes patched.")
