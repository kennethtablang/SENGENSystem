import { apiFetch } from '../shell/apiClient';

/* Owlie AI (FR-HELP-01). The conversation lives in this tab only; the server keeps none of it. */

export const owlieStatus = () => apiFetch('/api/owlie/status');

export const askOwlie = (messages, page, signal) =>
    apiFetch('/api/owlie/chat', { method: 'POST', body: { messages, page }, signal });

/* The answer as it is written: onText gets the reply so far after each piece. Resolves with the finished
   answer ({ reply, declined }), which replaces the pieces. A failure before the first word throws the
   usual error (status and message); one after it throws with the message from the last line. */
export async function streamOwlie(messages, page, onText, signal) {
    const response = await apiFetch('/api/owlie/chat/stream', { method: 'POST', body: { messages, page }, signal, raw: true });
    const reader = response.body.getReader();
    const decoder = new TextDecoder();
    let buffer = '';
    let sofar = '';
    for (;;) {
        const { value, done } = await reader.read();
        buffer += decoder.decode(value, { stream: !done });
        const lines = buffer.split('\n');
        buffer = done ? '' : lines.pop();
        for (const line of lines) {
            if (!line.trim()) continue;
            const item = JSON.parse(line);
            if (item.done) return { reply: item.reply, declined: item.declined };
            if (item.error) throw Object.assign(new Error(item.error), { status: 502, partial: sofar });
            if (item.text) {
                sofar += item.text;
                onText(sofar);
            }
        }
        if (done) break;
    }
    throw Object.assign(new Error('Owlie stopped before finishing. Try again.'), { status: 502, partial: sofar });
}

// The Super Admin's check that the server reaches the AI service. Costs nothing.
export const checkOwlie = () => apiFetch('/api/parameters/owlie/check', { method: 'POST' });

// The Super Admin's switch, on the Settings page.
export const owlieSettings = () => apiFetch('/api/parameters/owlie');

export const saveOwlieSettings = enabled =>
    apiFetch('/api/parameters/owlie', { method: 'PUT', body: { enabled } });

/* Tells the Owlie button to look again after the Super Admin flips the switch. */
export const OWLIE_CHANGED = 'sengen:owlie';
