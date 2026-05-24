function val(v) {
  if (v == null) return '—';
  return v;
}

export default function MetricCards({ state }) {
  const metrics = [
    { label: 'Common knowledge', value: state ? state.commonKnowledgeCount : 0 },
    { label: 'Distributed', value: state ? state.distributedKnowledgeCount : 0 },
    { label: 'Implicit (I_G)', value: state ? state.implicitKnowledgeCount : 0 },
    { label: 'Revisions', value: state ? state.totalRevisions : 0 }
  ];

  return (
    <div className="card">
      <div className="metric-grid">
        {metrics.map((m) => (
          <div key={m.label} className="metric-card">
            <div className="metric-label">{m.label}</div>
            <div className="metric-value">{val(m.value)}</div>
          </div>
        ))}
      </div>
    </div>
  );
}
