import { BrainIcon } from '../icons.jsx';

export default function Header({ coreOn, onToggle, sessionId }) {
  const modeText = coreOn
    ? 'Formal epistemic reasoning · 4 agents · AGM revision'
    : 'Baseline · pure gpt-4o-mini · no formal layer';

  const sessionLabel = sessionId ? sessionId.slice(0, 8) : '...';

  return (
    <div className="card card-tight header">
      <div className="header-left">
        <span className="header-label">
          <BrainIcon size={14} color="var(--text-secondary)" />
          Dialogue Core
        </span>
        <button
          type="button"
          className={`toggle-pill ${coreOn ? 'on' : 'off'}`}
          onClick={onToggle}
          aria-pressed={coreOn}
          aria-label="Toggle epistemic core"
        >
          <span className="toggle-dot" aria-hidden="true" />
          <span className="toggle-label">{coreOn ? 'ON' : 'OFF'}</span>
        </button>
        <span className="header-mode">{modeText}</span>
      </div>
      <span className="header-session">Session: {sessionLabel}</span>
    </div>
  );
}
