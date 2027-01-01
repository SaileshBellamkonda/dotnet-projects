# GoldBull .NET libraries

GoldBull is a family of .NET 10 libraries and tools, organized by product. Package ids, assembly names and root
namespaces are the same: `GoldBull.<Product>[.<Component>]`. This guide explains how to use them.

## Shared setup

- 📦 [Getting started](getting-started.md): where the packages come from and which ones each product needs.
- 🔧 [Database setup](database-setup.md): the PostgreSQL schema scripts, their order and the extensions they need.

## Products

| Product | What it does |
|---|---|
| [Workflow](workflow/index.md) | A first-party workflow engine with durable steps and entities, a PostgreSQL store, a REST API with .NET clients, ready-made step libraries and Blazor screens. |
| [DTFx](dtfx/index.md) | The Durable Task Framework stack beside the workflow engine: a core library and generic activities. |
| [NetTiller](nettiller/index.md) | Network-device automation over SSH, Telnet or RESTCONF: sessions, vendor drivers, structured output, configuration push, workflow steps and workflows. |
| [NetTiller on Durable Task](nettiller/durable-task/activities.md) | The same device client as Durable Task activities and orchestrations. |

### Libraries

| Product | What it does |
|---|---|
| [TextExtract](textextract/index.md) | A declarative text-to-records engine with its own template language, and a command-line tool. |
| [JSON](json/index.md) | The JMESPath query engine (with added functions, expression analysis and cache) and the JSON Logic rule engine (with opt-in extension operators) of `GoldBull.Json`, custom functions and operators, and JSON Pointer, JSON Patch and JSON Merge Patch. |
| [Lode](lode/index.md) | A typed text language for configuration and data, with profiles, schema and constraints and .NET binding. Not released yet. |
| [Logging](logging.md) | A source generator for localized, redaction-aware log messages. |
| [Compliance](compliance/index.md) | A data-classification taxonomy and masking redactors on `Microsoft.Extensions.Compliance`. |
| [SAP RFC](sap/index.md) | A layer over the SAP .NET Connector for RFC function modules and BAPIs. Built from source only. |

### Services and UI

| Product | What it does |
|---|---|
| [UI shell](ui/shell.md) | A Blazor application shell with sign-in, navigation, permissions, a component kit and theming. |
| [LogMgmt](logmgmt/index.md) | Central log storage: a gRPC log service, a PostgreSQL store and a Serilog sink, for audit trails. |
| [OpsRotaPlus](opsrotaplus/index.md) | An on-call rota: shift rosters, escalation matrices, a PostgreSQL store, notification vendor adapters, an escalation workflow and an on-call service. |
| [SSH](ssh/index.md) | SSH-2 client and server libraries with SFTP, forwarding and audit, written from specifications. Under development, built from source only. |
| [ITSM ticket dedup](itsm-ticket-dedup/index.md) | A workflow that finds duplicate ITSM tickets and closes them, with a ServiceNow adapter. |
| [AgentDotNet](agentdotnet/index.md) | Build, test and impact feedback on a C# solution for coding agents: a command-line tool, an MCP server and analyzers. In development. |

### Testing

| Product | What it does |
|---|---|
| [Berth](berth/index.md) | Throwaway containers for tests with `docker`, `nerdctl`, WSL containers, Docker in WSL or Windows containers, with modules for databases, brokers and emulators. |
| [ContainerLab](containerlab/index.md) | Multi-node network test labs with containerlab, driven from .NET tests. |

The ServiceNow REST client and the shared libraries (HTTP, PostgreSQL and command-line helpers) are documented in
their package read-me files; [Getting started](getting-started.md#which-package-do-i-need) lists them.

## Contributing

Standards, internals and the development process are in the repository, not on this site:
contributor documentation (`docs/dev`).
