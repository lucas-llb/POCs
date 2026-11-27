# Software Architecture POCs

A collection of proof-of-concept projects built for studying software architecture — patterns, trade-offs, boundaries, and the consequences of design decisions in practice.

Each POC is a small, self-contained project that isolates a single architectural idea so it can be implemented, run, and evaluated without the noise of a full production system.

## Purpose

This repository is a learning lab, not a product. The goals are to:

- **Compare architectural styles** — e.g. layered, hexagonal, clean, modular monolith, microservices, event-driven — on the same problem.
- **Validate trade-offs with working code** instead of diagrams alone: coupling, cohesion, testability, operational cost, failure modes.
- **Document findings** so future decisions are informed by experiments rather than intuition.
- **Keep a reference implementation** of recurring patterns that can be revisited or reused.

## Repository Structure

Every top-level folder in this repository is exactly one POC. There is no nesting of POCs and no shared runtime between them:

```
POCs/
├── README.md                  # This file — index and conventions
├── <poc-name>/                # One POC (independent project)
│   ├── README.md              # Problem, hypothesis, design, results
│   └── ...                    # Whatever the stack needs: src, tests, infra, scripts
└── <another-poc>/             # Another POC
    └── ...
```

The internal layout of each folder is free and follows the conventions of its stack — a .NET solution, a Node service, a Python project, or an infrastructure experiment each look different. What matters is that the folder is self-contained and that its `README.md` explains how to build and run it.

POC directories use `kebab-case` and, where useful, a topic prefix to keep the index grouped:

```
ddd-order-management
cqrs-event-store
hexagonal-payments-service
modular-monolith-ecommerce
microservices-vs-monolith
```

## POC Index

Each row in this table maps to one top-level folder:

| Folder | Topic | Stack | Status |
| --- | --- | --- | --- |
| [modularity-validator](modularity-validator/) | Executable module boundaries (intentionally failing proof) | .NET 10, C#, ArchUnitNET, xUnit | done |
| [office-attendant-rag](office-attendant-rag/) | RAG office receptionist chatbot (Gemma via llama.cpp + Qdrant) | .NET 10, ASP.NET Core, Qdrant, llama.cpp, Docker | in progress |

Status values: `planned` · `in progress` · `done` · `archived`

## What Each POC Contains

Every POC has its own `README.md` covering:

1. **Problem statement** — the architectural question being investigated.
2. **Hypothesis** — what is expected to be better, worse, or unchanged, and why.
3. **Design** — diagrams, module boundaries, data flow, and key decisions.
4. **Implementation notes** — non-obvious code, deliberate simplifications.
5. **How to run** — prerequisites, commands, and any infrastructure needed.
6. **Results** — measurements, observations, and failure modes encountered.
7. **Takeaways** — when this approach is a good fit and when it is not.

## Conventions

- **One folder, one POC.** Any top-level directory without a `README.md` is incomplete by definition.
- **One question per POC.** Keep scope narrow; split experiments that grow beyond a single architectural concern.
- **Self-contained.** Each folder must build and run on its own, with its prerequisites documented in its own `README.md`.
- **Independent by design.** No shared code, build tooling, or configuration between POCs — duplication is acceptable and keeps experiments isolated.
- **Document the negatives.** Failed experiments and unexpected costs are as valuable as successes; record them.
- **Pin dependencies** so results remain reproducible.

## Adding a New POC

1. Create a top-level folder using a descriptive `kebab-case` name.
2. Write its `README.md` with the problem, hypothesis, and design **before** implementing.
3. Set up the project inside that folder using whatever structure fits the stack.
4. Implement the smallest system that answers the question.
5. Run it, capture results, and document findings and trade-offs.
6. Add a row to the [POC Index](#poc-index).

## License and Disclaimer

These projects are for educational purposes. They prioritize clarity of the architectural idea over production readiness — expect simplified error handling, security, and operational concerns unless a POC explicitly targets them.
