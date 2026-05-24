using System.Text.Json;
using EpistemicCore.Api.Services;
using EpistemicCore.Core.Storage;
using EpistemicCore.LLM;

var connectionString = Environment.GetEnvironmentVariable("POSTGRES_CONNECTION")
    ?? "Host=localhost;Port=5432;Database=epistemic_core;Username=epistemic;Password=epistemic_pass";

var apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY")
    ?? throw new InvalidOperationException("OPENAI_API_KEY not set");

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
builder.Services.AddSingleton<IEpistemicComponents>(_ => new EpistemicComponents(apiKey));
builder.Services.AddSingleton<SessionManager>();

var app = builder.Build();

app.UseCors();
app.MapControllers();
app.Run("http://0.0.0.0:5000");
