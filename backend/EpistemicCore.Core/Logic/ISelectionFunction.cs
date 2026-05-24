using EpistemicCore.Core.Explainability;
using EpistemicCore.Core.Models;

namespace EpistemicCore.Core.Logic;

public interface ISelectionFunction
{
    Fact Select(Fact a, Fact b);
}

public sealed class ConfidenceBasedSelection(IExplainabilityTracer tracer) : ISelectionFunction
{
    public Fact Select(Fact a, Fact b)
    {
        var aConf = (int)a.Confidence;
        var bConf = (int)b.Confidence;
        var diff  = Math.Abs(aConf - bConf);

        // Non-prioritized revision: a gap of 2+ steps is decisive regardless of recency
        if (diff >= 2)
        {
            var winner = aConf > bConf ? a : b;
            var loser  = ReferenceEquals(winner, a) ? b : a;
            tracer.LogEvent("SelectionFunction",
                $"Non-prioritized: selected '{winner.Proposition.Id}' (conf={winner.Confidence}) " +
                $"over '{loser.Proposition.Id}' (conf={loser.Confidence}) — significant confidence gap ({diff})");
            return winner;
        }

        // Confidence close (0 or 1 step apart) — prefer higher
        if (aConf > bConf)
        {
            tracer.LogEvent("SelectionFunction",
                $"Selected '{a.Proposition.Id}' over '{b.Proposition.Id}' (higher confidence: {a.Confidence} > {b.Confidence})");
            return a;
        }
        if (bConf > aConf)
        {
            tracer.LogEvent("SelectionFunction",
                $"Selected '{b.Proposition.Id}' over '{a.Proposition.Id}' (higher confidence: {b.Confidence} > {a.Confidence})");
            return b;
        }

        // Equal confidence — prefer more recent
        var recent = a.Timestamp > b.Timestamp ? a : b;
        var older  = ReferenceEquals(recent, a) ? b : a;
        tracer.LogEvent("SelectionFunction",
            $"Selected '{recent.Proposition.Id}' over '{older.Proposition.Id}' (more recent: {recent.Timestamp:O})");
        return recent;
    }
}
