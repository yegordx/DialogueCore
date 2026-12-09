# Epistemic Core for Dialogue Systems

A proof-of-concept **neuro-symbolic dialogue system**: a formal epistemic core (belief revision, epistemic logic, multi-agent knowledge) sits on top of a large language model.

The LLM is used only at the edges — to turn the user's words into structured predicates and to turn the formal state back into a reply. Everything in between — what the system believes, how a belief is revised when the user contradicts it, what all agents know in common — is computed by symbolic operations that can be inspected step by step.

The repository has a C# backend (core, REST API, console client) and a React UI that shows the epistemic state, AGM revisions, the formal trace and each agent's reasoning next to the chat. A switch in the UI turns the core off and answers with the same plain LLM, for comparison.

Bachelor's thesis, Faculty of Computer Science and Cybernetics, Taras Shevchenko National University of Kyiv, 2026.

## How a turn works

```mermaid
flowchart LR
    U(["User message"]) --> P["EventParser<br/>LLM → predicates"]
    P --> C["Conflict detection<br/>predicate ontology"]
    C --> R["AGM revision<br/>K * φ = (K − ¬φ) + φ"]
    R --> V["Postulate check<br/>8 AGM + 4 Darwiche–Pearl"]
    V --> A["DEL announcement [φ!]<br/>→ common knowledge"]
    A --> I["Inference<br/>MP, MT, ∃-gen, S5"]
    I --> G["Agents<br/>Researcher · Critic · Planner"]
    G --> M["Communicator<br/>formal state → LLM reply"]
    M --> O(["Reply + trace"])
    R -. "state" .-> DB[("PostgreSQL")]
```

1. **Parse.** `EventParser` asks the LLM to turn the message into predicates (facts, conditional beliefs, uncertainty, confirmations).
2. **Detect conflicts.** The predicate ontology knows which predicates are functional (a person has one age, one city), so a new value contradicts the old one.
3. **Revise.** AGM revision through the Levi identity `K * φ = (K − ¬φ) + φ`; the selection function keeps the more reliable source.
4. **Verify.** After each revision the 8 AGM postulates and 4 Darwiche–Pearl postulates are checked and the result is logged.
5. **Announce.** The DEL public-announcement operator `[φ!]` updates every agent; common knowledge `C_G` is computed as a least fixed point.
6. **Infer.** Modus ponens, modus tollens, existential generalisation and S5 axioms derive new facts.
7. **Coordinate agents.** Four agents share the state (see below).
8. **Reply.** The Communicator writes the answer from the updated state and adds a "thinking" block that explains it.

## Formal operators

| Operator | Meaning |
|---|---|
| `K_a φ` | agent *a* knows φ (S5) |
| `B_a φ` | agent *a* believes φ (KD45) |
| `B_a^ψ φ` | conditional belief |
| `C_G φ` | common knowledge of group *G* (fixed point) |
| `D_G φ` | distributed knowledge |
| `I_G φ` | implicit knowledge |
| `[φ!]ψ` | public announcement (DEL) |
| `[G!]φ` | group announcement (DEL) |
| `K * φ` | AGM revision via the Levi identity |

## Agents

| Agent | Role |
|---|---|
| **Researcher** | finds knowledge gaps; can call a web-search tool (Tavily) |
| **Critic** | checks consistency, AGM postulates and source reliability |
| **Planner** | turns goals into sub-goals and an action plan |
| **Communicator** | writes the reply and the explanation from the formal state |

## Quick start

You need Docker, Node.js 20+, an OpenAI API key and, for the console client, the .NET 8 SDK.

**Backend** (API + PostgreSQL in Docker):

```bash
cd backend
cp .env.example .env        # put your OPENAI_API_KEY (and optionally TAVILY_API_KEY) in .env
docker compose up -d        # API on http://localhost:5000
```

**Frontend:**

```bash
cd frontend
cp .env.example .env        # VITE_API_BASE=http://localhost:5000
npm install
npm run dev                 # UI on http://localhost:5173
```

**Console client** — prints the thinking block, active goals, common knowledge and, with `--verbose`, the full formal trace. It uses the same database (start it with `docker compose up -d postgres`):

```bash
cd backend
export OPENAI_API_KEY=...  TAVILY_API_KEY=...   # Tavily is optional
export POSTGRES_CONNECTION="Host=localhost;Port=5432;Database=epistemic_core;Username=epistemic;Password=change_me"
dotnet run --project EpistemicCore.Cli -- [session-id] [--verbose]
```

Pass the same `session-id` again to continue a saved session. Type `exit` to quit.

## Configuration

`backend/.env`

| Variable | Used by | Notes |
|---|---|---|
| `OPENAI_API_KEY` | API, CLI | required; model `gpt-4o-mini` |
| `TAVILY_API_KEY` | API, CLI | optional; web search for the Researcher — without it the Researcher skips search |
| `API_ACCESS_KEY` | API | optional; when set, every request must send the header `X-Api-Key` with this value |
| `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD` | Docker | database created by `docker compose` |
| `POSTGRES_CONNECTION` | API, CLI | only when running outside Docker; inside Docker it is set by `docker-compose.yml` |

`frontend/.env` — `VITE_API_BASE`, the backend URL (default `http://localhost:5000`), and `VITE_API_ACCESS_KEY`, the same value as `API_ACCESS_KEY`.

Sessions are stored in PostgreSQL after every turn; after an API restart a session is loaded back on its next request. The table is created on start (`init.sql` holds the same schema).

## API

| Method | Path | What it does |
|---|---|---|
| `POST` | `/api/dialogue/session` | start a session, returns its id |
| `POST` | `/api/dialogue/session/{id}/message` | send a message through the epistemic core |
| `GET` | `/api/dialogue/session/{id}/state` | current epistemic state |
| `DELETE` | `/api/dialogue/session/{id}` | delete a session |
| `POST` | `/api/dialogue/baseline/message` | plain LLM answer, no formal layer (the OFF mode) |

## Project layout

```
backend/
  EpistemicCore.Core/    formal core: logic, AGM engine, DEL operators, planning, storage
  EpistemicCore.LLM/     LLM boundary: parser, response generator, agents, tools
  EpistemicCore.Api/     ASP.NET Core REST API
  EpistemicCore.Cli/     console client
  EpistemicCore.Tests/   test project (placeholder)
  docker-compose.yml     API + PostgreSQL
frontend/
  src/components/        chat, state panel, AGM revision blocks, formal trace, agent reasoning
```

## Tech stack

C# / .NET 8, ASP.NET Core, PostgreSQL 16, Docker Compose, OpenAI API (`gpt-4o-mini`), Tavily; React 19 + Vite, plain CSS, inline SVG icons.

## Status

A research prototype meant to run locally. If you put it on a server, set `API_ACCESS_KEY`: every message spends your OpenAI key. The value also ends up in the frontend bundle, so it keeps out strangers, not users of your UI. There are no automated tests yet.
