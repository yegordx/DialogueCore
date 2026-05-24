import { InfoIcon, XIcon, AlertCircleIcon } from '../icons.jsx';

const MISSING = [
  'Formal contradiction detection',
  'AGM belief revision',
  'Common knowledge tracking',
  'Multi-agent reasoning',
  'Persistent epistemic state',
  'Postulate verification'
];

export default function BaselinePanel() {
  return (
    <div className="baseline-stack">
      <div className="card">
        <div className="baseline-title">
          <InfoIcon size={18} color="var(--text-secondary)" />
          Baseline mode
        </div>
        <div className="baseline-text">
          Pure gpt-4o-mini. No formal reasoning, no AGM revision, no multi-agent
          coordination, no persistent state.
        </div>
        <div className="baseline-sub">Missing</div>
        <div className="baseline-list">
          {MISSING.map((m) => (
            <div key={m} className="baseline-item">
              <XIcon size={13} color="var(--danger-text)" />
              {m}
            </div>
          ))}
        </div>
      </div>

      <div className="baseline-risk">
        <div className="baseline-risk-header">
          <AlertCircleIcon size={14} color="var(--danger-text)" />
          Behavioral risk
        </div>
        <div className="baseline-risk-text">
          LLM may produce contradictory answers across turns, fail to detect when
          user updates beliefs, and lacks formal guarantees on belief revision.
        </div>
      </div>
    </div>
  );
}
