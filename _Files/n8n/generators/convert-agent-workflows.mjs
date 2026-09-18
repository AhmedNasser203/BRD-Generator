#!/usr/bin/env node
// Points the UC and Document AI Generator workflows at a model provider, calling the model with a plain HTTP Request
// the same way the BRS workflows do.
//
// Why: n8n's LangChain chat-model node cannot disable reasoning. On OpenRouter a UC Screen Fields run spent 13,315
// completion tokens (about 3k of them JSON) and took 235 s; UC agents routinely took 80-230 s.
//
// Two kinds of input are handled:
// - a workflow still using a LangChain «AI Agent» + chat model: each agent «X» becomes
//     «X Prompt» (Set: systemPrompt/userPrompt from the agent's own expressions)
//     → «X» (HTTP Request, reasoning disabled, same error output)
//     → «X Output» (Code: { output: <model text> }, the shape the existing parsers already read)
// - a workflow already converted: its model HTTP Request nodes are re-pointed to the chosen provider.
// Node names downstream of the agent stay unchanged, so parsers, error handlers and webhook responses keep working.
//
// Usage: node convert-agent-workflows.mjs <input.json> <output.json> [--provider local|openrouter]
//          [--temperature 0.3] [--timeout-ms 170000]
// Input may be an n8n export (array) or a single workflow object. The workflow id is preserved for re-import.

import { readFileSync, writeFileSync } from 'node:fs';

const AGENT_TYPE = '@n8n/n8n-nodes-langchain.agent';
const MODEL_LINK = 'ai_languageModel';

// API keys live only in the n8n credentials named here.
const PROVIDERS = {
    local: {
        url: 'https://aigw.cst.gov.sa/v1/chat/completions',
        model: 'qwen-3.5-122b-a10b:2',
        credentialType: 'openAiApi',
        credential: { id: 'cstAiGateway0001', name: 'CST AI Gateway' },
        // JSON mode: Qwen 3.5 on the gateway otherwise often answers in prose instead of the requested JSON.
        requestExtras: { chat_template_kwargs: { enable_thinking: false }, response_format: { type: 'json_object' } }
    },
    openrouter: {
        url: 'https://openrouter.ai/api/v1/chat/completions',
        model: 'qwen/qwen3.8-flash',
        credentialType: 'openRouterApi',
        credential: { id: 'goKYOhyxAnIyFMpn', name: 'OpenRouter account' },
        requestExtras: { reasoning: { enabled: false } }
    }
};

const MODEL_URLS = Object.values(PROVIDERS).map(p => p.url);

// A literal «}}» inside the settings object would close the n8n expression early, so braces are spaced.
const jsonBody = settings =>
    `={{ JSON.stringify(Object.assign(${JSON.stringify(settings).replace(/}/g, ' }')}, { messages: [{ role: 'system', content: $json.systemPrompt }, { role: 'user', content: $json.userPrompt }] })) }}`;

function modelCallParameters(provider, { maxTokens, temperature, timeoutMs }) {
    const settings = { model: provider.model, temperature, max_tokens: maxTokens, ...provider.requestExtras };
    return {
        parameters: {
            method: 'POST',
            url: provider.url,
            authentication: 'predefinedCredentialType',
            nodeCredentialType: provider.credentialType,
            sendBody: true,
            specifyBody: 'json',
            jsonBody: jsonBody(settings),
            options: { timeout: timeoutMs }
        },
        credentials: { [provider.credentialType]: provider.credential }
    };
}

function convertAgents(workflow, provider, options) {
    const nodes = [...workflow.nodes];
    const connections = structuredClone(workflow.connections);
    const byName = new Map(nodes.map(n => [n.name, n]));

    for (const agent of nodes.filter(n => n.type === AGENT_TYPE)) {
        const modelName = Object.keys(connections)
            .find(source => (connections[source][MODEL_LINK] || []).flat().some(link => link.node === agent.name));
        const model = modelName && byName.get(modelName);
        if (!model) throw new Error(`No chat model connected to agent «${agent.name}»`);

        const promptName = `${agent.name} Prompt`;
        const outputName = `${agent.name} Output`;
        const [x, y] = agent.position;
        const maxTokens = (model.parameters.options && model.parameters.options.maxTokens) || 8000;
        const call = modelCallParameters(provider, { ...options, maxTokens });

        const promptNode = {
            parameters: {
                assignments: {
                    assignments: [
                        { id: `${agent.id}-system`, name: 'systemPrompt', value: (agent.parameters.options || {}).systemMessage || '', type: 'string' },
                        { id: `${agent.id}-user`, name: 'userPrompt', value: agent.parameters.text || '', type: 'string' }
                    ]
                },
                includeOtherFields: true,
                options: {}
            },
            id: `${agent.id}-prompt`,
            name: promptName,
            type: 'n8n-nodes-base.set',
            typeVersion: 3.4,
            position: [x - 220, y]
        };

        const callNode = {
            parameters: call.parameters,
            id: agent.id,
            name: agent.name,
            type: 'n8n-nodes-base.httpRequest',
            typeVersion: 4.2,
            position: [x, y],
            credentials: call.credentials,
            retryOnFail: true,
            maxTries: 2,
            waitBetweenTries: 3000,
            onError: 'continueErrorOutput'
        };

        const outputNode = {
            parameters: {
                jsCode: [
                    '// Chat completions → the { output } shape the LangChain agent used to return.',
                    'return $input.all().map(item => {',
                    '  const choice = Array.isArray(item.json.choices) ? item.json.choices[0] : null;',
                    "  const content = choice && choice.message ? choice.message.content : '';",
                    "  return { json: { output: typeof content === 'string' ? content : '' } };",
                    '});'
                ].join('\n')
            },
            id: `${agent.id}-output`,
            name: outputName,
            type: 'n8n-nodes-base.code',
            typeVersion: 2,
            position: [x + 220, y]
        };

        // Rewire: sources → Prompt → Call; Call success → Output → former success targets; error output unchanged.
        for (const source of Object.keys(connections)) {
            if (source === modelName) continue;
            for (const outputs of Object.values(connections[source])) {
                for (const output of outputs) {
                    for (const link of output || []) if (link.node === agent.name) link.node = promptName;
                }
            }
        }
        const agentOutputs = (connections[agent.name] && connections[agent.name].main) || [];
        connections[promptName] = { main: [[{ node: agent.name, type: 'main', index: 0 }]] };
        connections[outputName] = { main: [agentOutputs[0] || []] };
        connections[agent.name] = { main: [[{ node: outputName, type: 'main', index: 0 }], agentOutputs[1] || []] };
        delete connections[modelName];

        nodes.splice(nodes.indexOf(agent), 1, promptNode, callNode, outputNode);
        nodes.splice(nodes.indexOf(model), 1);
    }

    return { ...workflow, nodes, connections };
}

function retargetModelCalls(workflow, provider, options) {
    const nodes = workflow.nodes.map(node => {
        if (node.type !== 'n8n-nodes-base.httpRequest' || !MODEL_URLS.includes(node.parameters.url)) return node;
        const body = String(node.parameters.jsonBody || '');
        const number = (key, fallback) => {
            const match = body.match(new RegExp(`"${key}":\\s*([0-9.]+)`));
            return match ? Number(match[1]) : fallback;
        };
        const call = modelCallParameters(provider, {
            maxTokens: number('max_tokens', 8000),
            temperature: number('temperature', options.temperature),
            timeoutMs: options.timeoutMs
        });
        return { ...node, parameters: call.parameters, credentials: call.credentials };
    });
    return { ...workflow, nodes };
}

const argv = process.argv.slice(2);
const option = (name, fallback) => {
    const index = argv.indexOf(`--${name}`);
    return index >= 0 && argv[index + 1] ? argv[index + 1] : fallback;
};
const [input, output] = argv;
const provider = PROVIDERS[option('provider', 'local')];
if (!input || !output || !provider) {
    console.error('Usage: node convert-agent-workflows.mjs <input.json> <output.json> [--provider local|openrouter] [--temperature 0.3] [--timeout-ms 170000]');
    process.exit(1);
}
const options = { temperature: Number(option('temperature', 0.3)), timeoutMs: Number(option('timeout-ms', 170000)) };

const parsed = JSON.parse(readFileSync(input, 'utf8'));
const source = Array.isArray(parsed) ? parsed[0] : parsed;
const converted = retargetModelCalls(convertAgents(source, provider, options), provider, options);
// Keep only what import:workflow needs; runtime metadata (versions, shares) is regenerated by n8n.
const { id, name, nodes, connections, settings, pinData, meta } = converted;
writeFileSync(output, JSON.stringify({ id, name, nodes, connections, settings, pinData: pinData || {}, meta, active: false }, null, 2) + '\n', 'utf8');
console.log(`wrote ${output} (${nodes.length} nodes, provider ${option('provider', 'local')})`);
