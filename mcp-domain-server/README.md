# Domain MCP server + tool-calling agent

A local .NET 10 POC exposing orders and inventory as authenticated MCP tools, plus a
small console agent that answers five questions with a local Gemma model through
llama.cpp native tool calling. **Hypothesis (still unmeasured):** domain-specific tools
may improve tool selection and latency versus REST/OpenAPI; no REST/OpenAPI comparison
was implemented.

## Architecture

```mermaid
flowchart LR
    Agent[Agent<br/>one-shot console] -->|client credentials| Token[server<br/>POST /oauth/token]
    Token -->|JWT| Agent
    Agent -->|Bearer, Streamable HTTP| MCP[server<br/>POST /mcp]
    MCP --> Store[Singleton in-memory<br/>orders / inventory]
    Agent -->|chat completions + native tools| LLM[llm<br/>llama.cpp + Gemma]
```

The agent keeps the token and MCP client separate from the LLM client: the bearer token
goes only to the MCP server, never to the model. Public issuer stays
`http://localhost:8080` and JWT audience stays `http://localhost:8080/mcp`, even though
the agent reaches the server over the internal Compose hostname `http://server:8080`.


| Service / endpoint                              | Contract                                               |
| ----------------------------------------------- | ------------------------------------------------------ |
| `GET /health`                                   | Anonymous `{"status":"ok"}`                            |
| `POST /oauth/token`                             | Form-encoded demo client credentials → short-lived JWT |
| `GET /.well-known/oauth-protected-resource/mcp` | Anonymous resource/scopes metadata                     |
| `POST /mcp`                                     | Stateless Streamable HTTP; `domain:read` required      |


## Requirements


| Mode                        | Needs                                                                                    |
| --------------------------- | ---------------------------------------------------------------------------------------- |
| Server only / offline tests | .NET SDK 10.0.302 (runtime 10.0.10) or Docker Desktop with Compose                       |
| Full AI demo                | Docker + NVIDIA GPU with \~8 GB free VRAM + Gemma GGUF file (\~6.5 GB), no cloud service |


The LLM defaults to `${MODELS_DIR:-C:/Github/llamacpp}` and
`${GEMMA_MODEL_FILE:-gemma-4-12b-it-qat-q4_0.gguf}` inside that folder.

## Running

Commands from the repository root (PowerShell):

```powershell
# Server only: no GPU, model or AI profile.
docker compose -f .\mcp-domain-server\docker-compose.yml up -d --build --wait

# Full AI demo: start the authenticated server and container Gemma, then run the agent once.
docker compose -f .\mcp-domain-server\docker-compose.yml --profile ai up -d --build --wait --wait-timeout 600 server llm
docker compose -f .\mcp-domain-server\docker-compose.yml --profile ai run --rm --build agent

# Cleanup (also stops the AI services).
docker compose -f .\mcp-domain-server\docker-compose.yml --profile ai --profile test down
```

Local .NET instead of containers — start the server, then point the agent at any
OpenAI-compatible Gemma endpoint:

```powershell
dotnet run --project .\mcp-domain-server\src\McpDomainServer
$env:LLM_BASE_URL = "http://127.0.0.1:8090/v1"   # native llama-server
$env:LLM_MODEL = "gemma-4-12b-it-qat-q4_0.gguf"  # native file alias
dotnet run --project .\mcp-domain-server\src\McpAgentDemo
```

Agent configuration: `MCP_URL`, `TOKEN_URL`, `OAUTH_CLIENT_ID`, `OAUTH_CLIENT_SECRET`,
`LLM_BASE_URL`, `LLM_MODEL`, `LLM_TIMEOUT_SECONDS` (120), `MAX_TOOL_ROUNDS` (4).

### Containers and profiles

- `server` starts with no profile and runs without a GPU or model file. Its host port is
loopback-only (`127.0.0.1:8080`); `AllowedHosts` is exactly
`localhost;127.0.0.1;[::1];server`.
- `tests` (`test` profile) runs the whole solution's offline suite in Linux.
- `llm` and `agent` (`ai` profile) start the pinned
`ghcr.io/ggml-org/llama.cpp:server-cuda13-v1.0.0-b12359-b1b770d` CUDA image and the
one-shot agent. The model container publishes no host port, uses the NVIDIA GPU
reservation, and serves alias `gemma` on `:8080` internally. Its health check allows a
300-second start period for the Windows bind mount.
- `agent` has no restart policy and waits for healthy `server` and `llm`.

## How it works

The agent acquires an OAuth token, discovers the four MCP tools and sends their real
schemas to llama.cpp `/v1/chat/completions` (temperature `0`, seed `12345`, automatic
tool choice). It never guesses a call from prose. Each question gets a fresh
conversation; tool results are correlated by call ID and fed back as tool messages. The
loop is bounded to 4 rounds and 16 model-requested calls, with typed failure on
malformed calls, timeouts, HTTP errors, empty/truncated answers or exhausted budgets.

The five questions, in order:


| #   | Question                                           | Required tool    | Validated facts                                                               |
| --- | -------------------------------------------------- | ---------------- | ----------------------------------------------------------------------------- |
| 1   | Units of `SKU-001` available?                      | `list_inventory` | `sku`, `available`                                                            |
| 2   | Which orders exist?                                | `list_orders`    | `orderIds` set                                                                |
| 3   | What is in `ORD-001`?                              | `get_order`      | `orderId`, `sku`, `quantity`                                                  |
| 4   | Create one unit of the first seeded SKU with stock | `create_order`   | exact args, new order, persisted lookup, stock −1                             |
| 5   | Create one unit of `UNKNOWN-SKU`                   | `create_order`   | actual MCP `isError`, `created=false`, error keeps “Unknown SKU”, no mutation |


Independent harness MCP reads before/after each question are the oracle; they are
excluded from model tool telemetry and latency. Only model-requested calls are counted.
A tool hit requires the required tool with correct arguments, no disallowed calls and
exactly one attempted write for each write scenario. Duplicate or disallowed writes are
rejected before execution and fail the scenario. Answers are validated as typed JSON by
`System.Text.Json`, never by digit substrings.

Printed metrics: per-question PASS/FAIL, failure reason, selected tools, final answer,
latency, then tool-hit accuracy `hits/5` and percent, full validation pass count and mean
latency. Latency is the first LLM request through the final response, including
model-requested MCP calls. The process exits `0` only when all five scenarios pass.

## Measured result

Live acceptance was run with
`docker compose -f .\mcp-domain-server\docker-compose.yml --profile ai run --rm --build agent`
on Windows 11, Docker 29.8.1 / Compose 5.5.1, NVIDIA RTX 5060 Ti 16 GB (CUDA 13),
Gemma 4 12B IT QAT Q4_0 GGUF (6.50 GB) on llama.cpp build `b12359`, exactly the flags in
`docker-compose.yml`.


| Question                     | Tool hit | Validation | Latency   |
| ---------------------------- | -------- | ---------- | --------- |
| `list_inventory`             | yes      | PASS       | 2391.5 ms |
| `list_orders`                | yes      | PASS       | 1725.5 ms |
| `get_order`                  | yes      | PASS       | 1910.4 ms |
| `create_order`               | yes      | PASS       | 2105.3 ms |
| `create_order` (unknown SKU) | yes      | PASS       | 1782.0 ms |


**Result:** 5/5 scenarios passed, tool-hit accuracy 5/5 (100%), mean question latency
**1982.9 ms**, process exit code `0`. This is a warm-model run: Gemma was already loaded
and healthy before the agent started, and model load time is excluded from latency. Each
question starts a fresh conversation (no retained messages), with `--no-cache-prompt`
set; the first scenario includes first-inference warm-up overhead.

## Tools and data


| Tool             | Arguments                          | Scope (in addition to endpoint read scope) |
| ---------------- | ---------------------------------- | ------------------------------------------ |
| `list_inventory` | None                               | `domain:read`                              |
| `list_orders`    | None                               | `domain:read`                              |
| `get_order`      | `orderId`                          | `domain:read`                              |
| `create_order`   | `sku`, positive integer `quantity` | `domain:write`                             |


Seed data: `SKU-001` has 10 units, `SKU-002` has 5; `ORD-001` is an existing order.
Creation atomically checks/decrements stock and stores a single-SKU order. Failures
return safe MCP tool errors without mutation. Restarting resets all data; each repeated
demo consumes one unit of seeded stock, so restart the server when stock is exhausted.
Read tokens cannot discover the write tool; named write attempts return HTTP 403.

## Tests

The suite is fully offline: no model file, GPU, container or external service is needed.

```powershell
dotnet test .\mcp-domain-server\McpDomainServer.sln -c Release
docker compose -f .\mcp-domain-server\docker-compose.yml --profile test run --rm --build tests
```

67 tests currently pass (18 original auth/domain tests plus agent loop, scripted-LLM and
evaluation tests). The Compose `test` profile builds and runs the same solution in Linux.
The live Gemma acceptance is deliberately not part of `dotnet test`.