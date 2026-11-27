# Office Attendant RAG

Office receptionist chatbot that answers only from `knowledge/office.md`, using RAG with Qdrant, bge-m3 and Gemma via llama.cpp.

**Stack:** .NET 10, ASP.NET Core, Qdrant, llama.cpp, Docker

## Architecture

```mermaid
flowchart LR
    Nav["Browser"] -->|"HTTP :8000"| App["app<br/>ASP.NET Core"]
    App -->|"/v1/embeddings"| Emb["embeddings<br/>llama.cpp + bge-m3 (CPU)"]
    App -->|"gRPC :6334"| Qd["qdrant<br/>vector database"]
    App -->|"/v1/chat/completions"| Llm["llm<br/>llama.cpp + Gemma 4 12B (GPU)"]
```

| Service | Host port | Role |
| --- | --- | --- |
| `app` | `127.0.0.1:8000` | API (`/api/chat`, `/api/ingest`, `/health`) and the chat page at `/` |
| `qdrant` | `127.0.0.1:6333` (HTTP) and `127.0.0.1:6334` (gRPC) | Stores the knowledge vectors |
| `embeddings` | none | bge-m3 on the CPU |
| `llm` | none | Gemma on the GPU |

## How it works

1. **Ingestion** (at app startup or on `POST /api/ingest`): `office.md` is split into chunks by `## ` section. Each chunk becomes a bge-m3 vector and is stored in Qdrant.
2. **Question** (`POST /api/chat`): the message becomes a vector and Qdrant returns the closest chunks.
3. If no chunk passes the minimum score (`RAG_MIN_SCORE`), the API returns a default answer and **does not call Gemma**.
4. If any chunk passes, Gemma receives the receptionist prompt with those chunks and replies. The reply lists the sections used in `sources`.

To change what the bot knows, edit `knowledge/office.md` and bring the stack up again with `--build`.

## Local requirements

- Docker Desktop (WSL2) with NVIDIA GPU support.
- An NVIDIA GPU with about 8 GB of free VRAM and a CUDA 13 compatible driver. Stop any native `llama-server` before bringing the stack up.
- The GGUF models in one folder (default `C:/Github/llamacpp`, set with `MODELS_DIR` in `.env`):
  - `gemma-4-12b-it-qat-q4_0.gguf`
  - `bge-m3-FP16.gguf`
- .NET 10 SDK, only to run the tests outside Docker.

On Windows, if the build fails with `docker-credential-desktop not found`, add the `%LOCALAPPDATA%\Programs\DockerDesktop\resources\bin` folder to `PATH`.

## How to run locally

Full stack, with Gemma and bge-m3:

```powershell
docker compose up -d --build      # the first start takes a few minutes to load the model
# open http://127.0.0.1:8000
docker compose down -v
```

Without a GPU or models (fixed answers, only to see the flow):

```powershell
docker compose -f docker-compose.yml -f docker-compose.fake.yml up -d --build --no-deps qdrant app
docker compose -f docker-compose.yml -f docker-compose.fake.yml down -v
```

Tests:

```powershell
dotnet test OfficeAttendant.sln -c Release               # local, no Docker
docker compose --profile test run --rm --build tests     # in the container, includes the real Qdrant
# Live Gemma (with the full stack up):
docker compose --profile test run --rm -e RUN_GEMMA_TESTS=1 -e LLM_BASE_URL=http://llm:8080/v1 tests dotnet test OfficeAttendant.sln -c Release --no-build --filter Category=Gemma
```

## Expected result

- `docker compose ps` shows the 4 services as `healthy`, and `GET /health` returns `{"status":"ok","chunks":11}`.
- Questions about the office are answered from the knowledge base. "What are your opening hours?", for example, returns "Monday to Friday, from 8am to 6pm, and Saturdays, from 8am to 12pm", with the source "Opening hours".
- Off-topic questions, such as "chocolate cake recipe", are declined ("I could not find that information").
- Without a GPU, every question about the office returns `Simulated answer (fake mode).` with the right source.
- Tests:
  - local: 29 passed and 2 skipped (live Gemma and real Qdrant, which only run when enabled);
  - in the container: 30 passed and 1 skipped;
  - live Gemma: 1 passed.
- Measured on 2026-11-27 on a 16 GB RTX 5060 Ti: VRAM grows by about 7.5 GB. Gemma takes 2 to 6 s per answer. bge-m3 on the CPU adds more time when the machine is busy.
