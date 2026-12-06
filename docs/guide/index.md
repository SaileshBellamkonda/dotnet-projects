# GoldBull .NET libraries

GoldBull is a family of .NET 10 libraries and tools, organized by product. Package ids, assembly names and root
namespaces are the same: `GoldBull.<Product>[.<Component>]`. This guide explains how to use them.

## Products

| Product | What it does | Start here |
|---|---|---|
| Workflow | A first-party workflow engine with durable steps and entities, a PostgreSQL store, a REST API with .NET clients, ready-made step libraries and Blazor screens. | [Workflow overview](workflow/index.md) |
| DTFx | The Durable Task Framework stack beside the workflow engine: a core library and generic activities. | [DTFx overview](dtfx/index.md) |
| NetTiller | Network-device automation over SSH or Telnet: sessions, vendor drivers, structured output, configuration push, workflow steps and workflows. | [NetTiller overview](nettiller/index.md) |
| NetTiller on Durable Task | The same device client as Durable Task activities and orchestrations. | [Activities](nettiller/durable-task/activities.md) |
| TextExtract | A declarative text-to-records engine with its own template language, and a command-line tool. | [TextExtract overview](textextract/index.md) |
| ContainerLab | Multi-node network test labs with containerlab, driven from .NET tests. | [ContainerLab overview](containerlab/index.md) |
| UI shell | A Blazor application shell with sign-in, navigation, permissions, a component kit and theming. | [UI shell](ui/shell.md) |
| ITSM ticket dedup | A workflow that finds duplicate ITSM tickets and closes them, with a ServiceNow adapter. | [ITSM ticket dedup](itsm-ticket-dedup.md) |
| Logging | A source generator for localized, redaction-aware log messages. | [Logging](logging.md) |
| LogMgmt | Central log storage: a gRPC log service, a PostgreSQL store and a Serilog sink, for audit trails. | [LogMgmt](logmgmt.md) |
| OpsRotaPlus | The data and notification layer of an on-call rota: shift rosters, escalation matrices, a PostgreSQL store and notification vendor adapters. | [OpsRotaPlus](opsrotaplus.md) |
| Compliance | A data-classification taxonomy and masking redactors on `Microsoft.Extensions.Compliance`. | [Compliance](compliance.md) |
| JSON | The JMESPath query engine and the JSON Logic rule engine of `GoldBull.Json`, with custom functions and operators. | [JSON](json.md) |

The ServiceNow REST client and the shared libraries (HTTP, PostgreSQL and command-line helpers) are documented in
their package read-me files; [Getting started](getting-started.md#which-package-do-i-need) lists them.

## Shared setup

- [Getting started](getting-started.md): where the packages come from and which ones each product needs.
- [Database setup](database-setup.md): the PostgreSQL schema scripts, their order and the extensions they need.

## Contributing

Standards, internals and the development process are in the repository, not on this site:
[contributor documentation](https://github.com/SaileshBellamkonda/dotnet-projects/tree/main/docs/dev).
