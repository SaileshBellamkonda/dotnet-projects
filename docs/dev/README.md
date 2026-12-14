# Contributor documentation

Standards, process and internals of this repository. How to use the libraries is in the [usage guide](../guide/index.md).

New to the code base? Read [Architecture](architecture.md), then [Code standards](code-standards.md), then the
[Development process](development-process.md).

## Standards

| Page | What it covers |
|---|---|
| [Architecture](architecture.md) | Solution layout, tiers, the machine-checked dependency rules, naming, build and package management |
| [Code standards](code-standards.md) | What this repository adds to the `dotnet` skills: naming, code quality, implementation patterns, testing |
| [SQL standards](sql.md) | What this repository adds to the `database:postgresql` skill: schemas, differences, hot-path tables, lock order, partitioning |
| [Documentation](documentation.md) | How the docs are organized, linked and published |

## Process and CI

| Page | What it covers |
|---|---|
| [Development process](development-process.md) | Before, while and after writing code; build and test commands; Docker-backed tiers; committed-content boundaries |
| [CI](ci.md) | CI build scope, pipeline, releases and publishing, native-AOT smoke host, coverage gate |

## Internals by product

| Page | What it covers |
|---|---|
| [Workflow engine and storage](workflow/engine-and-storage.md) | Dispatch, determinism and replay, entities, the PostgreSQL provider |
| [Workflow REST API](workflow/rest-api-and-clients.md) | The OpenAPI shape golden |
| [Workflow step libraries](workflow/step-libraries.md) | The OpsRotaPlus step contracts and adding a step library |
| [DTFx internals](dtfx/internals.md) | Samples and tests, the isolation rule, engine constraints, testing orchestrations |
| [NetTiller architecture](nettiller/architecture.md) | The `Core*` library, the standalone guarantee, the core boundary |
| [NetTiller testing](nettiller/testing.md) | Test projects, test doubles, the replay harness, coverage |
| [NetTiller integration tiers](nettiller/integration-tiers.md) | The standalone and workflow integration projects and the native-AOT smoke host |
| [Adding a NetTiller driver](nettiller/adding-a-driver.md) | The steps inside the library |
| [NetTiller driver pages](nettiller/drivers/README.md) | Reference URLs and sanitised command scenarios for each vendor package |
| [NetTiller design rules](nettiller/design-rules.md) | Engine invariants, SSH carrier rules, engineering rules |
| [NetTiller on DTFx testing](nettiller/dtfx-testing.md) | The orchestration harness and the integration project |
| [ContainerLab integration tier](containerlab/integration-tier.md) | The NetTiller lab tier: shared labs, lab classes, images, costs |
| [ContainerLab labs](containerlab/labs.md) | Mixed-NOS labs, router nodes and the gated tier |
| [ContainerLab testing](containerlab/testing.md) | Environment variables, skip versus fail, running each tier, Rancher Desktop and WSL2 |
| [TextExtract specification internals](textextract/spec-internals.md) | Purpose, importer, conversion notice, conformance, the bundle and its refresh |
| [TextExtract converter specification](textextract/converter-spec.md) | The importer and the bundle writer |
| [TextExtract conformance coverage](textextract/conformance-appendix-a.md) | Appendix A: the census of the bundled collection |
| [TextExtract design decisions](textextract/design-decisions.md) | Appendix C |
| [TextExtract test vectors](textextract/test-vectors.md) | Appendices D and E |
| [Workflow screens](ui/workflow-screens.md) | Project layout, the approvals demo, testing |
| [WebAssembly render mode](ui/webassembly.md) | Project layout, configuration, hosting, testing |
| [UI shell](ui/shell.md) | Samples and tests |
| [Logging](logging.md) | The in-repository quick start and where log methods live |
| [Compliance](compliance.md) | Rules for contributors |
| [ITSM ticket dedup](itsm-ticket-dedup.md) | Adding another ITSM product, testing, the Durable Task projects |
