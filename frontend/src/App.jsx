import { useEffect, useState } from 'react';
import Header from './components/Header.jsx';
import Chat from './components/Chat.jsx';
import RightPanel from './components/RightPanel.jsx';
import OperationsLegend from './components/OperationsLegend.jsx';
import {
  createSession,
  sendMessage,
  sendBaselineMessage,
  ApiError,
  BASE
} from './api.js';

function friendlyError(err) {
  if (err instanceof ApiError) {
    if (err.status === 0) return `Network error: ${err.body}`;
    if (err.status === 400) return 'Empty or invalid message.';
    if (err.status === 500) return 'Server error. Try again.';
    return err.message;
  }
  return err?.message || 'Unknown error.';
}

export default function App() {
  const [coreOn, setCoreOn] = useState(true);
  const [sessionId, setSessionId] = useState(null);
  const [messages, setMessages] = useState([]);
  const [baselineHistory, setBaselineHistory] = useState([]);
  const [loading, setLoading] = useState(false);
  const [selectedAgent, setSelectedAgent] = useState('communicator');
  const [currentState, setCurrentState] = useState(null);
  const [backendError, setBackendError] = useState(null);

  useEffect(() => {
    let cancelled = false;
    createSession()
      .then((data) => {
        if (cancelled) return;
        setSessionId(data.sessionId);
        setBackendError(null);
      })
      .catch((err) => {
        if (cancelled) return;
        setBackendError(err.message);
      });
    return () => {
      cancelled = true;
    };
  }, []);

  async function sendCoreWithRetry(text, currentId) {
    let id = currentId;
    if (!id) {
      const fresh = await createSession();
      id = fresh.sessionId;
      setSessionId(id);
    }
    try {
      return { response: await sendMessage(id, text), sessionId: id };
    } catch (err) {
      if (err instanceof ApiError && err.status === 404) {
        const fresh = await createSession();
        setSessionId(fresh.sessionId);
        setCurrentState(null);
        const response = await sendMessage(fresh.sessionId, text);
        return { response, sessionId: fresh.sessionId };
      }
      throw err;
    }
  }

  async function handleSend(text) {
    setMessages((m) => [...m, { role: 'user', text }]);
    setLoading(true);

    try {
      if (coreOn) {
        const { response } = await sendCoreWithRetry(text, sessionId);
        setMessages((m) => [
          ...m,
          { role: 'system', text: response.reply, response }
        ]);
        if (response.state) setCurrentState(response.state);
      } else {
        const historyForRequest = baselineHistory;
        const response = await sendBaselineMessage(historyForRequest, text);
        setBaselineHistory([
          ...historyForRequest,
          { role: 'user', content: text },
          { role: 'assistant', content: response.reply }
        ]);
        setMessages((m) => [...m, { role: 'system', text: response.reply }]);
      }
    } catch (err) {
      setMessages((m) => [
        ...m,
        { role: 'system', text: '', error: friendlyError(err) }
      ]);
    } finally {
      setLoading(false);
    }
  }

  return (
    <div className="app">
      {backendError && (
        <div className="error-banner">
          Backend unavailable at <code>{BASE}</code>. Make sure the Docker
          container is running: <code>docker-compose up -d</code>
          <div style={{ marginTop: 4, fontSize: 11, opacity: 0.8 }}>
            {backendError}
          </div>
        </div>
      )}

      <Header
        coreOn={coreOn}
        onToggle={() => setCoreOn((v) => !v)}
        sessionId={sessionId}
      />

      <div className="main-grid">
        <Chat
          messages={messages}
          loading={loading}
          coreOn={coreOn}
          onSend={handleSend}
          disabled={!!backendError}
        />
        <RightPanel
          coreOn={coreOn}
          state={currentState}
          selectedAgent={selectedAgent}
          onSelectAgent={setSelectedAgent}
        />
      </div>

      {coreOn && <OperationsLegend />}
    </div>
  );
}
