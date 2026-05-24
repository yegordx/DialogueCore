import { useState } from 'react';
import { BrainIcon } from '../icons.jsx';
import AgentReasoning from './AgentReasoning.jsx';
import FormalTrace from './FormalTrace.jsx';

export default function ThinkingBlock({ thinking, agents, trace }) {
  const [showAgents, setShowAgents] = useState(false);
  const [showTrace, setShowTrace] = useState(false);

  const agentsCount = agents ? agents.length : 0;
  const traceCount = trace ? trace.length : 0;
  const gaps = thinking?.gaps || [];

  return (
    <>
      <div className="thinking-block">
        <div className="thinking-header">
          <BrainIcon size={14} color="var(--text-tertiary)" />
          Thinking
        </div>
        {thinking?.summary && (
          <div className="thinking-summary">{thinking.summary}</div>
        )}
        {gaps.length > 0 && (
          <div className="thinking-gaps">Gaps: {gaps.join(', ')}</div>
        )}
        <div className="thinking-pills">
          {agentsCount > 0 && (
            <button
              type="button"
              className="pill-toggle"
              onClick={() => setShowAgents((s) => !s)}
            >
              {showAgents ? 'Hide' : 'Show'} agents ({agentsCount})
            </button>
          )}
          {traceCount > 0 && (
            <button
              type="button"
              className="pill-toggle"
              onClick={() => setShowTrace((s) => !s)}
            >
              {showTrace ? 'Hide' : 'Show'} formal trace ({traceCount} ops)
            </button>
          )}
        </div>
      </div>
      {showAgents && agentsCount > 0 && <AgentReasoning agents={agents} />}
      {showTrace && traceCount > 0 && <FormalTrace trace={trace} />}
    </>
  );
}
