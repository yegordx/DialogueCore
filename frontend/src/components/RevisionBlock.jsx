import { AlertTriangleIcon, RefreshIcon, CheckIcon } from '../icons.jsx';

const CONFLICT_TITLE = {
  FunctionalConflict: 'Functional conflict detected',
  DirectNegation: 'Direct negation detected'
};

export default function RevisionBlock({ revision }) {
  const hasDp = revision.dpSatisfied != null && revision.dpTotal != null;
  const title = CONFLICT_TITLE[revision.type] || 'Conflict detected';

  return (
    <div className="revision-block">
      <div className="revision-header">
        <AlertTriangleIcon size={16} color="var(--revision-text-strong)" />
        {title}
      </div>
      <div className="revision-text">{revision.conflictDescription}</div>

      <div className="revision-divider">
        <div className="revision-header">
          <RefreshIcon size={14} color="var(--revision-text-strong)" />
          AGM revision · Levi identity
        </div>
        <div className="revision-text" style={{ marginTop: 4 }}>
          {revision.leviIdentity}
        </div>
        <div className="revision-text revision-faded" style={{ marginTop: 4 }}>
          Contract: removed <code>{revision.contracted}</code>
        </div>
        <div className="revision-text revision-faded">
          Expand: added <code>{revision.expanded}</code>
        </div>
      </div>

      <div className="revision-badges">
        <span className="badge badge-success">
          <CheckIcon size={11} color="var(--success-text)" />
          AGM {revision.postulatesSatisfied}/{revision.postulatesTotal}
        </span>
        {hasDp && (
          <span className="badge badge-success">
            <CheckIcon size={11} color="var(--success-text)" />
            DP {revision.dpSatisfied}/{revision.dpTotal}
          </span>
        )}
        <span className="badge badge-neutral">
          Selection: {revision.selectionReason}
        </span>
      </div>
    </div>
  );
}
