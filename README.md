# Epistemic Core for Dialogue Systems

A proof-of-concept neuro-symbolic architecture with a formal epistemic core on top of a large language model.

Implements AGM belief revision, Dynamic Epistemic Logic (DEL), group epistemic operators, and multi-agent coordination — all as formal symbolic operations. The LLM is used only at the boundaries of the system: parsing natural language into structured predicates and generating natural language responses from the formal state.

## Repository structure

- `backend/` — C# .NET 8 epistemic core, AGM revision engine, REST API, PostgreSQL persistence
- `frontend/` — React UI for visualizing epistemic state, AGM revision blocks, formal trace, and agent reasoning

## Quick start

### 1. Backend

```bash
cd backend
cp .env.example .env
# Fill in your API keys in .env
docker-compose up -d
```

API available at `http://localhost:5000`

### 2. Frontend

```bash
cd frontend
cp .env.example .env
npm install
npm run dev
```

UI available at `http://localhost:5173`

The frontend connects to the backend via `VITE_API_BASE` in `.env` (default: `http://localhost:5000`).

## What the system does

When a user sends a message the system:

1. Parses natural language into structured predicates via LLM (`EventParser`)
2. Detects functional conflicts using predicate ontology
3. Performs AGM belief revision via Levi identity: `K * φ = (K − ¬φ) + φ`
4. Verifies all 8 AGM postulates and 4 Darwiche-Pearl postulates after each revision
5. Applies DEL public announcement operator `[φ!]` — establishing common knowledge
6. Runs formal inference rules: modus ponens, modus tollens, existential generalization, S5 axioms
7. Computes common knowledge `C_G` via least fixed point algorithm
8. Generates a natural language response from the updated epistemic state

## Formal operations

| Operator | Description |
|---|---|
| `K_a φ` | Agent a knows φ (S5) |
| `B_a φ` | Agent a believes φ (KD45) |
| `B_a^ψ φ` | Conditional belief |
| `C_G φ` | Common knowledge (fixed point) |
| `D_G φ` | Distributed knowledge |
| `I_G φ` | Implicit knowledge |
| `[φ!]ψ` | Public announcement (DEL) |
| `[G!]φ` | Group announcement (DEL) |
| `K * φ` | AGM revision via Levi identity |

## Multi-agent architecture

Four agents with specialized roles coordinate through shared epistemic state and group epistemic operators:

- **Researcher** — analyzes knowledge gaps, integrates external data via tool use (Tavily web search)
- **Critic** — checks consistency, verifies AGM postulates, evaluates source reliability
- **Planner** — synthesizes action plans, decomposes goals into subgoals
- **Communicator** — generates final response from epistemic state, produces thinking blocks

## Dialogue Core ON / OFF

The UI includes a toggle switch (`Dialogue Core ON/OFF`) that switches between:

- **ON** — full epistemic core with formal reasoning, AGM revision, multi-agent coordination, persistent state
- **OFF** — plain `gpt-4o-mini` without any formal layer, for comparison

## Tech stack

**Backend**
- C# / .NET 8
- ASP.NET Core (REST API)
- PostgreSQL (epistemic state persistence)
- Docker / Docker Compose
- OpenAI API (GPT-4o-mini)
- Tavily API (web search for Researcher agent)

**Frontend**
- React + Vite
- Plain CSS (no UI libraries)
- Inline SVG icons

## Environment variables

**backend/.env**
OPENAI_API_KEY=your_openai_api_key_here
TAVILY_API_KEY=your_tavily_api_key_here
POSTGRES_CONNECTION=Host=localhost;Port=5432;Database=epistemic_core;Username=epistemic;Password=your_password_here

**frontend/.env**
VITE_API_BASE=http://localhost:5000

## API endpoints

| Method | Path | Description |
|---|---|---|
| `POST` | `/api/dialogue/session` | Create new session |
| `POST` | `/api/dialogue/session/{id}/message` | Send message (epistemic core) |
| `GET` | `/api/dialogue/session/{id}/state` | Get current epistemic state |
| `POST` | `/api/dialogue/baseline/message` | Send message (baseline LLM, no formal layer) |

## Author

Yehor Avetysian — Bachelor's thesis, Faculty of Computer Science and Cybernetics, Taras Shevchenko National University of Kyiv, 2026