import MetricCards from './MetricCards.jsx';
import AgentList from './AgentList.jsx';
import StatePanel from './StatePanel.jsx';
import BaselinePanel from './BaselinePanel.jsx';

export default function RightPanel({
  coreOn,
  state,
  selectedAgent,
  onSelectAgent
}) {
  if (!coreOn) {
    return (
      <div className="right-panel">
        <BaselinePanel />
      </div>
    );
  }

  return (
    <div className="right-panel">
      <MetricCards state={state} />
      <AgentList
        state={state}
        selectedAgent={selectedAgent}
        onSelectAgent={onSelectAgent}
      />
      <StatePanel state={state} selectedAgent={selectedAgent} />
    </div>
  );
}
