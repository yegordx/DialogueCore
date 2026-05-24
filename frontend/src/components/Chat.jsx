import { useState, useEffect, useRef } from 'react';
import { MessagesIcon } from '../icons.jsx';
import Message from './Message.jsx';

export default function Chat({ messages, loading, coreOn, onSend, disabled }) {
  const [input, setInput] = useState('');
  const scrollRef = useRef(null);

  useEffect(() => {
    const el = scrollRef.current;
    if (el) el.scrollTop = el.scrollHeight;
  }, [messages, loading]);

  function handleSubmit(e) {
    e.preventDefault();
    const text = input.trim();
    if (!text || loading || disabled) return;
    onSend(text);
    setInput('');
  }

  const badge = coreOn ? 'gpt-4o-mini · epistemic core' : 'gpt-4o-mini · baseline';
  const isDisabled = disabled || loading;

  return (
    <div className="card chat">
      <div className="chat-header">
        <div className="chat-title">
          <MessagesIcon size={16} color="var(--text-secondary)" />
          Dialogue
        </div>
        <span className="chat-badge">{badge}</span>
      </div>

      <div className="chat-messages" ref={scrollRef}>
        {messages.length === 0 && !loading && (
          <div className="chat-empty">Send a message to begin.</div>
        )}
        {messages.map((m, i) => (
          <Message
            key={i}
            role={m.role}
            text={m.text}
            response={m.response}
            error={m.error}
            coreOn={coreOn}
          />
        ))}
        {loading && (
          <div className="msg-row system">
            <div className="msg-bubble system thinking-bubble">Thinking...</div>
          </div>
        )}
      </div>

      <form className="chat-input-row" onSubmit={handleSubmit}>
        <input
          className="chat-input"
          type="text"
          value={input}
          onChange={(e) => setInput(e.target.value)}
          placeholder={disabled ? 'Backend unavailable' : 'Type a message...'}
          disabled={isDisabled}
        />
        <button
          type="submit"
          className="send-button"
          disabled={isDisabled || !input.trim()}
        >
          Send
        </button>
      </form>
    </div>
  );
}
