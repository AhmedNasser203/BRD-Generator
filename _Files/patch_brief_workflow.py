#!/usr/bin/env python3
"""Patch Brief to Document Generator to use systemPrompt from payload."""
import json, sys, io
sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8', errors='replace')

WORKFLOW_PATH = r"D:\Apps\AiGeneratorApp\_Files\n8n\Brief to Document Generator.json"

NEW_PARSE_CODE = """\
// Extract and validate input from webhook body
const body = $json.body || $json;
const brief = body.brief || '';
const instructions = body.instructions || '';
const systemPrompt = body.systemPrompt || '';
const templateStructure = body.templateStructure || {};
const modelHint = body.modelHint || 'heavy';

if (!brief || brief.length < 5) {
  return {
    brief: '',
    instructions: '',
    systemPrompt: '',
    combinedSystemPrompt: '',
    modelHint,
    templateStructure: '{}',
    error: 'Brief text is empty or too short',
    hasError: true
  };
}

// Combine template-level system prompt with instructions
const combinedSystemPrompt = systemPrompt
  ? systemPrompt + '\\n\\n' + instructions
  : instructions;

return {
  brief,
  instructions,
  systemPrompt,
  combinedSystemPrompt,
  modelHint,
  templateStructure: typeof templateStructure === 'string' ? templateStructure : JSON.stringify(templateStructure),
  hasError: false
};"""

with open(WORKFLOW_PATH, 'r', encoding='utf-8') as f:
    workflow = json.load(f)

patched = 0
for node in workflow['nodes']:
    name = node.get('name', '')
    nid = node.get('id', '')
    if name == 'Parse Brief Input' or nid == 'brief-parser-001':
        node['parameters']['jsCode'] = NEW_PARSE_CODE
        print(f"  Patched: Parse Brief Input (jsCode)")
        patched += 1
    # Update the AI agent's systemMessage to use combinedSystemPrompt
    if node.get('type') in ('@n8n/n8n-nodes-langchain.agent',) and 'AI Agent' in name or 'Generate' in name or 'Heavy' in name:
        opts = node.get('parameters', {}).get('options', {})
        if 'systemMessage' in opts:
            old = opts['systemMessage']
            if 'instructions' in old and 'combinedSystemPrompt' not in old:
                opts['systemMessage'] = opts['systemMessage'].replace('$json.instructions', '$json.combinedSystemPrompt')
                print(f"  Patched: {name} (systemMessage → combinedSystemPrompt)")
                patched += 1

with open(WORKFLOW_PATH, 'w', encoding='utf-8') as f:
    json.dump(workflow, f, ensure_ascii=False, indent=2)

print(f"\nDone. {patched} changes made.")
