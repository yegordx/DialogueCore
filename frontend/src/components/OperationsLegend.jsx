const OPS = [
  'K_a φ',
  'B_a φ',
  'C_G φ',
  'D_G φ',
  'I_G φ',
  'B_a^ψ φ',
  '[φ!]ψ',
  '[G!]φ',
  'K*φ Levi',
  'Modus Ponens',
  'Modus Tollens',
  'Disj. Syll.',
  '∃-Gen',
  '∀-Inst',
  'Axiom T/4/5/D'
];

export default function OperationsLegend() {
  return (
    <div className="ops-legend">
      <div className="ops-header">Formal operations available</div>
      <div className="ops-pills">
        {OPS.map((op) => (
          <span key={op} className="ops-pill">
            {op}
          </span>
        ))}
      </div>
    </div>
  );
}
