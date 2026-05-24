import { UsersIcon } from '../icons.jsx';

const AGENTS = ['communicator', 'researcher', 'critic', 'planner', 'user'];

const AGENT_COLOR = {
  communicator: 'var(--agent-communicator)',
  researcher: 'var(--agent-researcher)',
  critic: 'var(--agent-critic)',
  planner: 'var(--agent-planner)',
  user: 'var(--agent-user)'
};

function findAgent(state, name) {
  if (!state || !state.agents) return null;
  return state.agents.find((a) => a.name && a.name.toLowerCase() === name) || null;
}

export default function AgentList({ state, selectedAgent, onSelectAgent }) {
  return (
    <div className="card">
      <div className="panel-header">
        <UsersIcon size={16} color="var(--text-secondary)" />
        Agents
      </div>
      <div className="agent-list">
        {AGENTS.map((name) => {
          const agent = findAgent(state, name);
          const isSelected = selectedAgent === name;
          const countText = agent ? `${agent.factCount} facts` : 'no data';
          return (
            <div
              key={name}
              className={`agent-item ${isSelected ? 'selected' : ''}`}
              onClick={() => onSelectAgent(name)}
              role="button"
              tabIndex={0}
              onKeyDown={(e) => {
                if (e.key === 'Enter' || e.key === ' ') {
                  e.preventDefault();
                  onSelectAgent(name);
                }
              }}
            >
              <div className="agent-item-left">
                <span
                  className="agent-dot"
                  style={{ background: AGENT_COLOR[name], marginTop: 0 }}
                />
                <span className="agent-item-name">{name}</span>
              </div>
              <span className="agent-item-count">{countText}</span>
            </div>
          );
        })}
      </div>
    </div>
  );
}
