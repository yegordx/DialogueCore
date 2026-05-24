import ThinkingBlock from './ThinkingBlock.jsx';
import RevisionBlock from './RevisionBlock.jsx';

export default function Message({ role, text, response, error, coreOn }) {
  if (role === 'user') {
    return (
      <div className="msg-row user">
        <div className="msg-bubble user">{text}</div>
      </div>
    );
  }

  if (error) {
    return (
      <div className="msg-row system">
        <div className="msg-bubble error">Error: {error}</div>
      </div>
    );
  }

  const showThinking = coreOn && response && response.thinking;
  const showRevision = coreOn && response && response.revision;
  const showMeta = coreOn && response;
  const bodyText = response?.reply ?? text;

  return (
    <div className="msg-row system">
      {showThinking && (
        <ThinkingBlock
          thinking={response.thinking}
          agents={response.agents}
          trace={response.trace}
        />
      )}
      {showRevision && <RevisionBlock revision={response.revision} />}
      <div className="msg-bubble system">{bodyText}</div>
      {showMeta && (
        <div className="msg-meta">
          System · {response.inferenceOpsCount} inference ops · C_G ={' '}
          {response.commonKnowledgeCount}
        </div>
      )}
    </div>
  );
}
