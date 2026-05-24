import { StackIcon } from '../icons.jsx';

function findAgent(state, name) {
  if (!state || !state.agents) return null;
  return state.agents.find((a) => a.name && a.name.toLowerCase() === name) || null;
}

function pillText(fact) {
  return fact.predicateNotation || fact.content;
}

function Pills({ facts, variant }) {
  if (!facts || facts.length === 0) {
    return <div className="state-empty" style={{ fontSize: 11 }}>—</div>;
  }
  return (
    <div className="state-pills">
      {facts.map((f) => (
        <span
          key={f.id}
          className={`state-pill ${variant} ${f.isRevised ? 'revised' : ''}`}
        >
          {pillText(f)}
        </span>
      ))}
    </div>
  );
}

export default function StatePanel({ state, selectedAgent }) {
  const agent = findAgent(state, selectedAgent);

  return (
    <div className="card">
      <div className="panel-header">
        <StackIcon size={16} color="var(--text-secondary)" />
        State · {selectedAgent}
      </div>
      {!agent ? (
        <div className="state-empty">No data yet. Send a message.</div>
      ) : (
        <div className="state-sections">
          <div className="state-section">
            <div className="state-label">K (SystemKnowledge)</div>
            <Pills facts={agent.systemKnowledge} variant="k" />
          </div>
          <div className="state-section">
            <div className="state-label">C_G (CommonKnowledge)</div>
            <Pills facts={agent.commonKnowledge} variant="cg" />
          </div>
          <div className="state-section">
            <div className="state-label">Derived (∃-generalization)</div>
            <Pills facts={agent.derived} variant="derived" />
          </div>
        </div>
      )}
    </div>
  );
}
