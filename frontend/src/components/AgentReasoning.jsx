const AGENT_COLOR = {
  communicator: 'var(--agent-communicator)',
  researcher: 'var(--agent-researcher)',
  critic: 'var(--agent-critic)',
  planner: 'var(--agent-planner)',
  user: 'var(--agent-user)'
};

function colorFor(name) {
  if (!name) return 'var(--text-secondary)';
  return AGENT_COLOR[name.toLowerCase()] || 'var(--text-secondary)';
}

export default function AgentReasoning({ agents }) {
  return (
    <div className="agent-reasoning">
      <div className="section-label">Agent reasoning</div>
      {agents.map((a, i) => {
        const color = colorFor(a.name);
        return (
          <div key={`${a.name}-${i}`} className="agent-row">
            <span className="agent-dot" style={{ background: color }} />
            <span className="agent-name" style={{ color }}>{a.name}</span>
            <span className="agent-decision">{a.decision}</span>
          </div>
        );
      })}
    </div>
  );
}
