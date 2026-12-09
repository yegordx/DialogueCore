const BASE = import.meta.env.VITE_API_BASE || 'http://localhost:5000';
// Optional: must match API_ACCESS_KEY on the backend when that is set.
const ACCESS_KEY = import.meta.env.VITE_API_ACCESS_KEY || '';

export class ApiError extends Error {
  constructor(status, statusText, body) {
    const msg = body
      ? `${status} ${statusText}: ${body}`
      : `${status} ${statusText}`;
    super(msg);
    this.status = status;
    this.statusText = statusText;
    this.body = body;
  }
}

async function request(path, options = {}) {
  let r;
  try {
    r = await fetch(`${BASE}${path}`, {
      ...options,
      headers: {
        'Content-Type': 'application/json',
        ...(ACCESS_KEY ? { 'X-Api-Key': ACCESS_KEY } : {}),
        ...(options.headers || {})
      }
    });
  } catch (e) {
    throw new ApiError(0, 'Network error', e.message);
  }
  if (!r.ok) {
    const text = await r.text().catch(() => '');
    throw new ApiError(r.status, r.statusText, text);
  }
  return r.json();
}

export async function createSession() {
  return request('/api/dialogue/session', {
    method: 'POST',
    body: JSON.stringify({})
  });
}

export async function sendMessage(sessionId, text) {
  return request(`/api/dialogue/session/${sessionId}/message`, {
    method: 'POST',
    body: JSON.stringify({ text })
  });
}

export async function sendBaselineMessage(history, text) {
  return request('/api/dialogue/baseline/message', {
    method: 'POST',
    body: JSON.stringify({ history: history || [], text })
  });
}

export async function getState(sessionId) {
  return request(`/api/dialogue/session/${sessionId}/state`);
}

export { BASE };
