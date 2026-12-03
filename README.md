# Software Architecture POCs

A collection of small, self-contained proof-of-concept projects for studying software architecture and trade-offs in practice. Each folder isolates one question and has its own README with the design, requirements, and how to run it.

## POC map

| Folder | What it demonstrates | Main stack |
| --- | --- | --- |
| [mcp-domain-server](mcp-domain-server/) | Orders and inventory exposed as authenticated MCP tools, plus a Gemma agent using native tool calling and validating answers | .NET 10, ASP.NET Core, MCP C# SDK, OAuth/JWT, llama.cpp + Gemma, Docker |
| [modularity-validator](modularity-validator/) | Module boundaries enforced as executable architecture tests, with an intentionally failing proof | .NET 10, C#, ArchUnitNET, xUnit |
| [office-attendant-rag](office-attendant-rag/) | RAG office receptionist answering from a local knowledge base | .NET 10, ASP.NET Core, Qdrant, llama.cpp, Docker |

## Main tech stacks

- **.NET 10 / C#** with ASP.NET Core
- **Testing:** xUnit, ArchUnitNET, `Microsoft.AspNetCore.Mvc.Testing`
- **AI and data:** MCP C# SDK, OAuth/JWT, llama.cpp + Gemma, Qdrant
- **Infrastructure:** Docker Compose
