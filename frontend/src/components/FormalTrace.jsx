export default function FormalTrace({ trace }) {
  return (
    <div className="formal-trace">
      <div className="section-label">Formal trace</div>
      {trace.map((op, i) => (
        <div key={i} className="trace-row">
          <span className="trace-main">
            {op.category} → {op.description}
          </span>
          {op.formula && <span className="trace-formula">{op.formula}</span>}
        </div>
      ))}
    </div>
  );
}
