using EpistemicCore.Api.Mappers;
using EpistemicCore.Api.Models;
using EpistemicCore.Api.Services;
using EpistemicCore.Core.Models;
using EpistemicCore.Core.Storage;
using EpistemicCore.LLM;
using Microsoft.AspNetCore.Mvc;

namespace EpistemicCore.Api.Controllers;

[ApiController]
[Route("api/dialogue")]
public sealed class DialogueController(
    SessionManager sessions,
    PostgresSessionStore sessionStore,
    IEpistemicComponents components,
    OpenAIClient openAiClient) : ControllerBase
{
    private static readonly List<ParticipantId> AgentIds =
    [
        new("user"), new("researcher"), new("critic"), new("planner"), new("communicator")
    ];

    // POST /api/dialogue/session
    [HttpPost("session")]
    public async Task<ActionResult<StartSessionResponse>> StartSession()
    {
        var sessionId      = Guid.NewGuid().ToString()[..8];
        var userId         = new ParticipantId("user");
        var researcherId   = new ParticipantId("researcher");
        var criticId       = new ParticipantId("critic");
        var plannerId      = new ParticipantId("planner");
        var communicatorId = new ParticipantId("communicator");

        var state = await sessionStore.LoadStateAsync(sessionId) ?? CreateFreshState(AgentIds);

        var pipeline = components.BuildPipeline(
            sessionId, userId, researcherId, criticId, plannerId, communicatorId);

        sessions.CreateSession(sessionId, state, pipeline);
        return Ok(new StartSessionResponse(sessionId));
    }

    // POST /api/dialogue/session/{sessionId}/message
    [HttpPost("session/{sessionId}/message")]
    public async Task<ActionResult<MessageResponse>> SendMessage(
        string sessionId, [FromBody] SendMessageRequest request)
    {
        var ctx = sessions.GetSession(sessionId);
        if (ctx is null) return NotFound($"Session '{sessionId}' not found");

        var result = await ctx.Pipeline.ProcessTurnAsync(ctx.State, request.Text);
        ctx.State = result.UpdatedState;
        await sessionStore.SaveStateAsync(sessionId, ctx.State);

        return Ok(ResponseMapper.Map(result, AgentIds));
    }

    // GET /api/dialogue/session/{sessionId}/state
    [HttpGet("session/{sessionId}/state")]
    public ActionResult<EpistemicStateSnapshotDto> GetState(string sessionId)
    {
        var ctx = sessions.GetSession(sessionId);
        if (ctx is null) return NotFound($"Session '{sessionId}' not found");

        var snapshot = ResponseMapper.BuildStateOnly(ctx.State, AgentIds);
        return Ok(snapshot);
    }

    // POST /api/dialogue/baseline/message
    [HttpPost("baseline/message")]
    public async Task<ActionResult<BaselineMessageResponse>> Baseline(
        [FromBody] BaselineMessageRequest request,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Text))
            return BadRequest("Text is required");

        var messages = new List<(string Role, string Content)>
        {
            ("system", "You are a helpful conversational assistant. Respond naturally and concisely.")
        };

        foreach (var h in request.History ?? [])
        {
            var role = h.Role switch
            {
                "user" or "assistant" or "system" => h.Role,
                _ => "user"
            };
            messages.Add((role, h.Content));
        }

        messages.Add(("user", request.Text));

        var reply = await openAiClient.ChatAsync(messages, ct);
        return Ok(new BaselineMessageResponse(reply));
    }

    // DELETE /api/dialogue/session/{sessionId}
    [HttpDelete("session/{sessionId}")]
    public async Task<IActionResult> DeleteSession(string sessionId)
    {
        sessions.DeleteSession(sessionId);
        await sessionStore.DeleteSessionAsync(sessionId);
        return NoContent();
    }

    private static EpistemicState CreateFreshState(IEnumerable<ParticipantId> participants)
    {
        var state = new EpistemicState();
        foreach (var p in participants)
            state.AddParticipant(p);
        return state;
    }
}
