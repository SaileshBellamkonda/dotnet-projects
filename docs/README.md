# GoldBull .NET Projects documentation

The index of every documentation page. The usage guide is for people who use the libraries and tools, and is also
published to [GitHub Pages](https://saileshbellamkonda.github.io/dotnet-projects/). The contributor documentation is for work on this
repository. How the two trees are organized and published: [Documentation](dev/documentation.md).

## Usage guide

### Start here

| Page | What it covers |
|---|---|
| [Overview](guide/index.md) | The products and where each starts |
| [Getting started](guide/getting-started.md) | Where the packages come from and which ones each product needs |
| [Database setup](guide/database-setup.md) | PostgreSQL schema scripts, their order, versions, upgrading and grants |

### Products

| Page | What it covers |
|---|---|
| [Workflow](guide/workflow/index.md) | Engine, storage, REST API and client, step libraries, the demo |
| [DTFx](guide/dtfx/index.md) | The Durable Task Framework stack: when to use it, authoring activities and orchestrations |
| [NetTiller](guide/nettiller/index.md) | Network-device automation: core engine, drivers, transports, workflow steps, third-party packages |
| [NetTiller on Durable Task](guide/nettiller/durable-task/activities.md) | Activities, governance and telemetry, orchestrations |
| [TextExtract](guide/textextract/index.md) | Declarative text-to-records engine: template language, diagnostics, public API |
| [TextExtract converter](guide/textextract/cli.md) | The `textextract` tool and the converted ntc-templates |
| [ContainerLab](guide/containerlab/index.md) | Multi-node network test labs with containerlab |
| [ITSM ticket dedup](guide/itsm-ticket-dedup/index.md) | Comparison rules, resolution, the ServiceNow adapter |
| [LogMgmt](guide/logmgmt/index.md) | gRPC log service, PostgreSQL store, Serilog sink |
| [OpsRotaPlus](guide/opsrotaplus/index.md) | On-call rota store and notification vendor adapters |

### Libraries

| Page | What it covers |
|---|---|
| [JSON](guide/json/index.md) | The JMESPath and JSON Logic engines |
| [Logging](guide/logging.md) | The localized log-message generator, translations, `GBLOG` diagnostics |
| [Compliance](guide/compliance/index.md) | Data-classification taxonomy and redactors |
| [SAP RFC](guide/sap/index.md) | Destinations, typed calls, table reads, BAPI transactions, health and telemetry over SAP NCo |

### User interface

| Page | What it covers |
|---|---|
| [UI shell](guide/ui/shell.md) | A Blazor application on `Ui.Shell`: sign-in, modules, components, theming |
| [Design tokens](guide/ui/design-tokens.md) | Colour, typography and spacing tokens |
| [Workflow screens](guide/ui/workflow-screens.md) | The workflow Blazor screens of the Server host |
| [WebAssembly render mode](guide/ui/webassembly.md) | How the WebAssembly host differs from Server |

## Contributor documentation

New to the code base? Read [Architecture](dev/architecture.md), then [Code standards](dev/code-standards.md), then the
[Development process](dev/development-process.md).

### Standards

| Page | What it covers |
|---|---|
| [Architecture](dev/architecture.md) | Solution layout, tiers, dependency rules, naming, build and package management |
| [Code standards](dev/code-standards.md) | Additions to the `dotnet` skills: naming, code quality, patterns, testing |
| [SQL standards](dev/sql.md) | Additions to the `database:postgresql` skill: schemas, lock order, partitioning, adding a script |
| [Documentation](dev/documentation.md) | How the docs are organized, linked and published |
| [Experimental diagnostic ids](dev/experimental-ids.md) | The id of each experimental feature of the SSH libraries, and the marking rules |

### Process and CI

| Page | What it covers |
|---|---|
| [Development process](dev/development-process.md) | Writing code, build and test commands, Docker-backed tiers, committed-content boundaries |
| [CI](dev/ci.md) | Build scope, pipeline, releases (version numbers, release notes and the changelog), native-AOT smoke host, coverage gate |

### Workflow and DTFx internals

| Page | What it covers |
|---|---|
| [Workflow engine and storage](dev/workflow/engine-and-storage.md) | Dispatch, replay, entities, the PostgreSQL provider |
| [Workflow REST API](dev/workflow/rest-api-and-clients.md) | The OpenAPI shape golden |
| [Workflow step libraries](dev/workflow/step-libraries.md) | The OpsRotaPlus step contracts, adding a step library |
| [DTFx internals](dev/dtfx/internals.md) | Isolation rule, engine constraints, testing orchestrations |

### NetTiller and ContainerLab internals

| Page | What it covers |
|---|---|
| [NetTiller architecture](dev/nettiller/architecture.md) | The `Core*` library, the standalone guarantee, the core boundary |
| [NetTiller design rules](dev/nettiller/design-rules.md) | Engine invariants, SSH carrier rules, engineering rules |
| [NetTiller testing](dev/nettiller/testing.md) | Test projects and doubles, the replay harness, coverage |
| [NetTiller integration tiers](dev/nettiller/integration-tiers.md) | Standalone and workflow integration projects, native-AOT smoke host |
| [NetTiller on DTFx testing](dev/nettiller/dtfx-testing.md) | The orchestration harness and the integration project |
| [Adding a NetTiller driver](dev/nettiller/adding-a-driver.md) | The steps inside the library |
| [NetTiller driver pages](dev/nettiller/drivers/README.md) | Reference URLs and command scenarios per vendor: [Arista](dev/nettiller/drivers/arista.md), [Cisco](dev/nettiller/drivers/cisco.md), [Fortinet](dev/nettiller/drivers/fortinet.md), [FRR](dev/nettiller/drivers/frr.md), [Huawei](dev/nettiller/drivers/huawei.md), [Juniper](dev/nettiller/drivers/juniper.md), [Linux](dev/nettiller/drivers/linux.md), [MikroTik](dev/nettiller/drivers/mikrotik.md), [Nokia](dev/nettiller/drivers/nokia.md), [Palo Alto](dev/nettiller/drivers/paloalto.md), [VyOS](dev/nettiller/drivers/vyos.md) |
| [ContainerLab testing](dev/containerlab/testing.md) | Environment variables, skip versus fail, running each tier, Rancher Desktop and WSL2 |
| [ContainerLab labs](dev/containerlab/labs.md) | Mixed-NOS labs, router nodes, the gated tier |
| [ContainerLab integration tier](dev/containerlab/integration-tier.md) | The NetTiller lab tier: shared labs, lab classes, images, costs |

### TextExtract internals

| Page | What it covers |
|---|---|
| [Specification internals](dev/textextract/spec-internals.md) | Purpose, importer, conversion notice, conformance, the bundle |
| [Converter specification](dev/textextract/converter-spec.md) | The importer and the bundle writer |
| [Conformance coverage](dev/textextract/conformance-appendix-a.md) | Appendix A: the census of the bundled collection |
| [Design decisions](dev/textextract/design-decisions.md) | Appendix C |
| [Test vectors](dev/textextract/test-vectors.md) | Appendices D and E |

### Other internals

| Page | What it covers |
|---|---|
| [UI shell](dev/ui/shell.md) | Samples and tests |
| [Workflow screens](dev/ui/workflow-screens.md) | Project layout, the approvals demo, testing |
| [WebAssembly render mode](dev/ui/webassembly.md) | Project layout, configuration, hosting, testing |
| [Logging](dev/logging.md) | The in-repository quick start and where log methods live |
| [Compliance](dev/compliance.md) | Rules for contributors |
| [ITSM ticket dedup](dev/itsm-ticket-dedup.md) | Adding another ITSM product, testing, the Durable Task projects |

### SSH libraries

[SSH libraries](dev/ssh/README.md) covers the scope, the algorithms, the specification-only rule and the architecture
checks.

### SSH specification digest

The numbered requirements the SSH libraries are built and tested against, each with its source and the recorded spec
gaps.

| Page | What it covers |
|---|---|
| [Transport](dev/ssh/spec/transport.md) | Packets, negotiation, rekeying, extensions, strict key exchange |
| [Algorithms](dev/ssh/spec/algorithms.md) | Key exchange, signatures, ciphers, MACs, compression, what a plug-in contract must express |
| [Authentication](dev/ssh/spec/authentication.md) | User authentication methods and GSS-API key exchange |
| [Connection](dev/ssh/spec/connection.md) | Channels, sessions, terminals, signals |
| [Keys](dev/ssh/spec/keys.md) | Host key verification, key files, certificates, the agent |
| [Forwarding](dev/ssh/spec/forwarding.md) | TCP and X11 forwarding, SOCKS, HTTP CONNECT, PROXY protocol, call home |
| [SFTP](dev/ssh/spec/sftp.md) | Protocol versions 3 to 6 and extensions |
| [Operations](dev/ssh/spec/operations.md) | Audit, recording, policy, defences, administration, resume, carriers |
| [Experimental drafts](dev/ssh/spec/experimental.md) | Features built from Internet-Drafts |

## AI assistant instructions

AI assistants share one set of instruction files, all deferring to these docs. [The agent guide](../CLAUDE.md) is the
canonical repository-wide guide, and [`.claude/rules/`](../.claude/rules/) holds the path-scoped rules. General C#,
Razor, MSBuild and planning guidance comes from plugin skills.
