namespace EpistemicCore.Core.Agents;

public enum FactCategory
{
    External,
    Factual,
    Reliability,
    Uncertainty,
    Recommendation,
    Synthesis,
    UserIntent,
    Other
}

public static class AgentAuthority
{
    public static float GetAuthority(AgentRole role, FactCategory category)
        => (role, category) switch
        {
            (AgentRole.Researcher,   FactCategory.External)       => 1.0f,
            (AgentRole.Researcher,   FactCategory.Factual)        => 0.9f,
            (AgentRole.Critic,       FactCategory.Reliability)    => 1.0f,
            (AgentRole.Critic,       FactCategory.Uncertainty)    => 0.9f,
            (AgentRole.Planner,      FactCategory.Recommendation) => 1.0f,
            (AgentRole.Planner,      FactCategory.Synthesis)      => 0.9f,
            (AgentRole.Communicator, FactCategory.UserIntent)     => 1.0f,
            _                                                      => 0.5f
        };
}
