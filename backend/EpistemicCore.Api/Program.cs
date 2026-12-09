using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EpistemicCore.Api.Services;
using EpistemicCore.Core.Storage;
using EpistemicCore.LLM;

var connectionString = Environment.GetEnvironmentVariable("POSTGRES_CONNECTION")
    ?? throw new InvalidOperationException("POSTGRES_CONNECTION not set");

var apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY")
    ?? throw new InvalidOperationException("OPENAI_API_KEY not set");

// Optional: web search for the Researcher agent.
var tavilyKey = Environment.GetEnvironmentVariable("TAVILY_API_KEY");

// Optional: when set, every request must carry the header X-Api-Key with this value.
var accessKey = Environment.GetEnvironmentVariable("API_ACCESS_KEY");

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        o.JsonSerializerOptions.WriteIndented = false;
    });

builder.Services.AddCors(options =>
    options.AddDefaultPolicy(p =>
        p.WithOrigins("http://localhost:5173", "http://localhost:5174", "http://localhost:3000")
         .AllowAnyMethod()
         .AllowAnyHeader()));

builder.Services.AddSingleton(_ => new OpenAIClient(apiKey));
builder.Services.AddSingleton(_ => new PostgresSessionStore(connectionString));
builder.Services.AddSingleton<IEpistemicComponents>(_ => new EpistemicComponents(apiKey, tavilyKey));
builder.Services.AddSingleton<SessionManager>();

var app = builder.Build();

await app.Services.GetRequiredService<PostgresSessionStore>().EnsureSchemaAsync();

app.UseCors();

if (!string.IsNullOrEmpty(accessKey))
{
    var expected = Encoding.UTF8.GetBytes(accessKey);
    app.Use(async (ctx, next) =>
    {
        var given = Encoding.UTF8.GetBytes(ctx.Request.Headers["X-Api-Key"].ToString());
        if (HttpMethods.IsOptions(ctx.Request.Method) || CryptographicOperations.FixedTimeEquals(given, expected))
        {
            await next();
            return;
        }
        ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await ctx.Response.WriteAsync("Missing or wrong X-Api-Key");
    });
}

app.MapControllers();
app.Run("http://0.0.0.0:5000");
