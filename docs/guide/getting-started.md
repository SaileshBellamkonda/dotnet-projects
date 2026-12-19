# Getting started

## Getting the packages

Every library is a NuGet package whose id equals its assembly name and root namespace
(`GoldBull.<Product>[.<Component>]`). A GitHub release publishes the packages, with the version of its tag, to
[nuget.org](https://www.nuget.org/) and to the repository owner's GitHub Packages feed:

```bash
dotnet add package GoldBull.Workflow
dotnet add package GoldBull.Workflow --prerelease   # includes alpha, beta and rc versions
```

Take every `GoldBull.*` package at the same version. GitHub Packages needs a signed-in feed even for a public repository,
so nuget.org is the simpler source.

To build the packages yourself instead, use a clone of the repository with the .NET SDK that `global.json` pins and
PowerShell 7 (`pwsh`) on the `PATH`, and push them to your own feed:

```bash
dotnet pack dotnet-projects.linux.slnf -c Release -o artifacts/nupkg
```

The `Sap.NCo` project is left out of that solution filter (it needs SAP's own binaries), so it is not published either.

## Which package do I need?

| Product | Main packages | Read |
|---|---|---|
| Workflow | `GoldBull.Workflow`, a store (`GoldBull.Workflow.Store.PostgreSQL` or `GoldBull.Workflow.Store.Http`), `GoldBull.Workflow.Api`, `GoldBull.Workflow.Api.Client` | [Workflow overview](workflow/index.md) |
| Workflow step libraries | `GoldBull.Workflow.Steps.Data`, `GoldBull.Workflow.Steps.Http`, `GoldBull.Workflow.Steps.Mail`, `GoldBull.Workflow.Steps.Ssh`, `GoldBull.ServiceNow.Workflow` | [Step libraries](workflow/step-libraries.md) |
| DTFx | `GoldBull.DTFx.Core`, `GoldBull.DTFx.Activities.Data`, `GoldBull.DTFx.Activities.Http`, `GoldBull.DTFx.Activities.Mail`, `GoldBull.DTFx.Activities.Ssh` | [DTFx overview](dtfx/index.md) |
| NetTiller | `GoldBull.NetTiller.Core`, `GoldBull.NetTiller.Protocol.Ssh`, `GoldBull.NetTiller.Drivers.<Vendor>` (or `GoldBull.NetTiller.Drivers`), `GoldBull.NetTiller.Templates.TextExtract` | [NetTiller overview](nettiller/index.md) |
| NetTiller workflows | `GoldBull.NetTiller.Workflow.Steps`, `GoldBull.NetTiller.Workflow` | [Workflow steps](nettiller/11a-registration-and-step-catalogue.md) |
| NetTiller on Durable Task | `GoldBull.NetTiller.DTFx.Activities`, `GoldBull.NetTiller.DTFx` | [Activities](nettiller/durable-task/activities.md) |
| TextExtract | `GoldBull.TextExtract`; the command-line tool is `GoldBull.Apps.Cli.TextExtract` | [TextExtract overview](textextract/index.md) |
| ContainerLab | `GoldBull.ContainerLab`, `GoldBull.NetTiller.ContainerLab` | [ContainerLab overview](containerlab/index.md) |
| UI shell | `GoldBull.Ui.Shell`, `GoldBull.Ui.Shell.Server` (see [Publishing the packages](ui/shell-sign-in-modules-and-theming.md#11-publishing-the-packages)) | [UI shell](ui/shell.md) |
| Workflow screens | `GoldBull.Workflow.Ui`, `GoldBull.Workflow.Ui.Approvals` | [Workflow screens](ui/workflow-screens.md) |
| ITSM ticket dedup | `GoldBull.ServiceNow.Workflow`, `GoldBull.ServiceNow.DTFx` | [ITSM ticket dedup](itsm-ticket-dedup/index.md) |
| Logging | `GoldBull.CodeTools` and `GoldBull.Logging.Abstractions` | [Logging](logging.md#outside-this-repository) |
| LogMgmt | `GoldBull.LogMgmt.Grpc` (server), `GoldBull.LogMgmt.PostgreSQL` (store), `GoldBull.LogMgmt.Serilog` (sink); contracts in `GoldBull.LogMgmt.Abstractions` | [LogMgmt](logmgmt/index.md) |
| OpsRotaPlus | `GoldBull.OpsRotaPlus.PostgreSQL` (store) and `GoldBull.OpsRotaPlus.Notifications.<Vendor>` (adapters); contracts in `GoldBull.OpsRotaPlus.Abstractions` | [OpsRotaPlus](opsrotaplus/index.md) |
| Compliance | `GoldBull.Compliance.Abstractions` | [Compliance](compliance/index.md) |
| SAP GUI scripting | `GoldBull.Sap.GuiScripting`; for unit tests `GoldBull.Sap.GuiScripting.Testing` | Package read-mes (`src/sap/GuiScripting/README.md`, `src/sap/Testing/README.md`) |
| ServiceNow REST client | `GoldBull.ServiceNow.Api.Client` | Package read-me (`src/servicenow/Api/Client/README.md`) |
| JSON | `GoldBull.Json` | [JSON](json/index.md) |
| Shared libraries | `GoldBull.Http`, `GoldBull.PostgreSQL`, `GoldBull.Utils`, `GoldBull.Cli`, `GoldBull.WinNative` | The read-me of each package (sources, `src/foundation`) |

The database-backed packages need their schema scripts first: see [Database setup](database-setup.md).

## Trimming and native AOT

Every library package claims to be trimmable and AOT-compatible except these:

- every `GoldBull.Workflow*` and `GoldBull.DTFx.*` package
- the NetTiller and ServiceNow packages with `Workflow` or `DTFx` in their name
- `GoldBull.Cli`, `GoldBull.CodeTools`, `GoldBull.ContainerLab`, `GoldBull.NetTiller.ContainerLab`, `GoldBull.Json`,
  `GoldBull.Sap.GuiScripting`, `GoldBull.Sap.GuiScripting.Testing`, `GoldBull.Sap.NCo` and `GoldBull.Ui.Shell.Server`
- the `GoldBull.OpsRotaPlus.Notifications` adapters `AzureNotificationHubs`, `Gmail`, `Plivo`, `Sinch`, `Telnyx`,
  `Twilio` and `Vonage`
