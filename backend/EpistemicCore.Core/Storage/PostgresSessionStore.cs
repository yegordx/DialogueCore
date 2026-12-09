using System.Text.Json;
using System.Text.Json.Serialization;
using EpistemicCore.Core.Models;
using Npgsql;

namespace EpistemicCore.Core.Storage;

public sealed class PostgresSessionStore(string connectionString) : ISessionStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private const string Schema = """
        CREATE TABLE IF NOT EXISTS sessions (
            session_id TEXT PRIMARY KEY,
            state_json JSONB NOT NULL,
            created_at TIMESTAMP WITH TIME ZONE DEFAULT NOW(),
            updated_at TIMESTAMP WITH TIME ZONE DEFAULT NOW()
        )
        """;

    /// <summary>Creates the sessions table if it is missing (same schema as init.sql).</summary>
    public async Task EnsureSchemaAsync()
    {
        await using var conn = await OpenAsync();
        await using var cmd = new NpgsqlCommand(Schema, conn);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task SaveStateAsync(string sessionId, EpistemicState state)
    {
        var dto = StateToDto(state);
        var json = JsonSerializer.Serialize(dto, JsonOptions);

        await using var conn = await OpenAsync();
        await using var cmd = new NpgsqlCommand("""
            INSERT INTO sessions (session_id, state_json, updated_at)
            VALUES ($1, $2::jsonb, NOW())
            ON CONFLICT (session_id) DO UPDATE
                SET state_json = EXCLUDED.state_json,
                    updated_at = NOW()
            """, conn);

        cmd.Parameters.AddWithValue(sessionId);
        cmd.Parameters.AddWithValue(json);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<EpistemicState?> LoadStateAsync(string sessionId)
    {
        await using var conn = await OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT state_json::text FROM sessions WHERE session_id = $1", conn);
        cmd.Parameters.AddWithValue(sessionId);

        var result = await cmd.ExecuteScalarAsync();
        if (result is not string json) return null;

        var dto = JsonSerializer.Deserialize<EpistemicStateDto>(json, JsonOptions);
        return dto is null ? null : DtoToState(dto);
    }

    public async Task<List<string>> ListSessionsAsync()
    {
        await using var conn = await OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "SELECT session_id FROM sessions ORDER BY updated_at DESC", conn);

        var sessions = new List<string>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            sessions.Add(reader.GetString(0));

        return sessions;
    }

    public async Task DeleteSessionAsync(string sessionId)
    {
        await using var conn = await OpenAsync();
        await using var cmd = new NpgsqlCommand(
            "DELETE FROM sessions WHERE session_id = $1", conn);
        cmd.Parameters.AddWithValue(sessionId);
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task<NpgsqlConnection> OpenAsync()
    {
        var conn = new NpgsqlConnection(connectionString);
        await conn.OpenAsync();
        return conn;
    }

    private static EpistemicStateDto StateToDto(EpistemicState state) =>
        new(state.Participants.ToDictionary(
            kv => kv.Key.Value,
            kv => kv.Value.AllLayers.ToDictionary(
                lkv => lkv.Key.ToString(),
                lkv => lkv.Value.Select(FactToDto).ToList())));

    private static EpistemicState DtoToState(EpistemicStateDto dto)
    {
        var state = new EpistemicState();
        foreach (var (participantValue, layers) in dto.Participants)
        {
            var pid = new ParticipantId(participantValue);
            state.AddParticipant(pid);
            var ps = state.GetParticipant(pid);
            foreach (var (layerName, facts) in layers)
            {
                if (!Enum.TryParse<EpistemicLayer>(layerName, out var layer)) continue;
                foreach (var f in facts)
                    ps.AddFact(layer, DtoToFact(f));
            }
        }
        return state;
    }

    private static FactDto FactToDto(Fact f) => new(
        f.Proposition.Id, f.Proposition.Content,
        f.Source.ToString(), f.Timestamp,
        f.Confidence.ToString(), f.Status.ToString(),
        f.ModalDepth.Select(p => p.Value).ToList());

    private static Fact DtoToFact(FactDto d) => new(
        new Proposition(d.PropId, d.PropContent),
        Enum.Parse<FactSource>(d.Source),
        d.Timestamp,
        Enum.Parse<ConfidenceLevel>(d.Confidence),
        Enum.Parse<FactStatus>(d.Status),
        d.ModalDepth.Select(v => new ParticipantId(v)).ToList());

    private sealed record EpistemicStateDto(
        Dictionary<string, Dictionary<string, List<FactDto>>> Participants);

    private sealed record FactDto(
        string PropId, string PropContent, string Source, DateTime Timestamp,
        string Confidence, string Status, List<string> ModalDepth);
}
