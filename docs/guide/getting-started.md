# Getting started

## Getting the packages

Every library is a NuGet package whose id equals its assembly name and root namespace
(`GoldBull.<Product>[.<Component>]`). A GitHub release publishes the packages, with the version of its tag, to
[nuget.org](https://www.nuget.org/) and to the repository owner's GitHub Packages feed:

```bash
dotnet add package GoldBull.Workflow
```

Add `--prerelease` to take the newest pre-release (alpha, beta or release candidate) instead of the newest stable version.

Take every `GoldBull.*` package at the same version. GitHub Packages needs a signed-in feed even for a public repository,
so nuget.org is the simpler source.

To build the packages yourself instead, use a clone of the repository with the .NET SDK that `global.json` pins and
PowerShell 7 (`pwsh`) on the `PATH`, and push them to your own feed:

```bash
dotnet pack dotnet-projects.linux.slnf -c Release -o artifacts/nupkg
```

The `Sap.NCo` project is left out of that solution filter (it needs SAP's own binaries), so it is not published either.

## Verifying the packages

CI records a build-provenance attestation for each package built from `main`, a release branch or a release. Other
builds, pull requests included, record none. The attestation ties the file to the workflow run that built it. To check one, download the `nupkg` artifact of that run and verify a file with the
[GitHub CLI](https://cli.github.com/), signed in to GitHub:

```bash
gh run download <run-id> --repo <owner>/<repository> --name nupkg
gh attestation verify <file>.nupkg --owner <owner>
```

GitHub deletes workflow artifacts after their retention period, so this works only while the artifact exists.

The same run has the artifact `sbom`, an SPDX software bill of materials with the dependencies of the packages:

```bash
gh run download <run-id> --repo <owner>/<repository> --name sbom
```

> [!WARNING]
> The packages of 3.0.0 have no author signature. nuget.org adds its own repository signature to each package, so a file
> downloaded from nuget.org may differ byte for byte from the attested one, and `gh attestation verify` would then fail
> for it. This has not been confirmed yet.

## Which package do I need?

| Product | Main packages | Read |
|---|---|---|
| Workflow | `GoldBull.Workflow`, a store (`GoldBull.Workflow.Store.PostgreSQL` or `GoldBull.Workflow.Store.Http`; `GoldBull.Workflow.Store.InMemory` for demos and tests), `GoldBull.Workflow.Api`, `GoldBull.Workflow.Api.Client` | [Workflow overview](workflow/index.md) |
| Workflow step libraries | `GoldBull.Workflow.Steps.Data`, `GoldBull.Workflow.Steps.Http`, `GoldBull.Workflow.Steps.Mail`, `GoldBull.Workflow.Steps.Mail.MailKit`, `GoldBull.Workflow.Steps.Ssh`, `GoldBull.Workflow.Steps.Ftp`, `GoldBull.Workflow.Steps.Files`, `GoldBull.Workflow.Steps.Script`, `GoldBull.Workflow.Steps.Transform`, `GoldBull.Workflow.Steps.Crypto`, `GoldBull.Workflow.Steps.Webhook`, `GoldBull.Workflow.Steps.Connections`, `GoldBull.Workflow.Steps.Slack`, `GoldBull.Workflow.Steps.Teams`, `GoldBull.Workflow.Steps.GitHub`, `GoldBull.Workflow.Steps.GitLab`, `GoldBull.Workflow.Steps.AzureDevOps`, `GoldBull.Workflow.Steps.Jira`, `GoldBull.Workflow.Steps.Rest`, `GoldBull.Workflow.Steps.RabbitMq`, `GoldBull.Workflow.Steps.ServiceBus`, `GoldBull.Workflow.Steps.Kafka`, `GoldBull.Workflow.Steps.Sqs`, `GoldBull.Workflow.Steps.S3`, `GoldBull.Workflow.Steps.AzureBlob`, `GoldBull.Workflow.Triggers`, `GoldBull.ServiceNow.Workflow` | [Step libraries](workflow/step-libraries.md) |
| DTFx | `GoldBull.DTFx.Core`, `GoldBull.DTFx.Activities.Data`, `GoldBull.DTFx.Activities.Http`, `GoldBull.DTFx.Activities.Mail`, `GoldBull.DTFx.Activities.Ssh` | [DTFx overview](dtfx/index.md) |
| NetTiller | `GoldBull.NetTiller.Core`, `GoldBull.NetTiller.Protocol.Ssh`, `GoldBull.NetTiller.Drivers.<Vendor>` (or `GoldBull.NetTiller.Drivers`), `GoldBull.NetTiller.Templates.TextExtract` | [NetTiller overview](nettiller/index.md) |
| NetTiller workflows | `GoldBull.NetTiller.Workflow.Steps`, `GoldBull.NetTiller.Workflow` | [Workflow steps](nettiller/11a-registration-and-step-catalogue.md) |
| NetTiller on Durable Task | `GoldBull.NetTiller.DTFx.Activities`, `GoldBull.NetTiller.DTFx` | [Activities](nettiller/durable-task/activities.md) |
| TextExtract | `GoldBull.TextExtract`; the command-line tool is `GoldBull.Apps.Cli.TextExtract` | [TextExtract overview](textextract/index.md) |
| Berth | `GoldBull.Berth`, `GoldBull.Berth.Modules.<Name>`; for xunit `GoldBull.Berth.XunitV3` or `GoldBull.Berth.Xunit` | [Berth overview](berth/index.md) |
| ContainerLab | `GoldBull.ContainerLab`, `GoldBull.NetTiller.ContainerLab` | [ContainerLab overview](containerlab/index.md) |
| UI shell | `GoldBull.Ui.Shell`, `GoldBull.Ui.Shell.Server` (see [Publishing the packages](ui/shell-sign-in-modules-and-theming.md#11-publishing-the-packages)) | [UI shell](ui/shell.md) |
| Workflow screens | `GoldBull.Workflow.Ui`, `GoldBull.Workflow.Ui.Approvals` | [Workflow screens](ui/workflow-screens.md) |
| Dashboards | `GoldBull.Dashboards.Ui`, `GoldBull.Dashboards.Ui.Server`, `GoldBull.Dashboards.PostgreSQL`; for workflow data `GoldBull.Workflow.Ui.Dashboards`; to write a data source `GoldBull.DataSources.Abstractions` | [Dashboards](dashboards/index.md) |
| ITSM ticket dedup | `GoldBull.ServiceNow.Workflow`, `GoldBull.ServiceNow.DTFx` | [ITSM ticket dedup](itsm-ticket-dedup/index.md) |
| Logging | `GoldBull.CodeTools` and `GoldBull.Logging.Abstractions` | [Logging](logging.md#outside-this-repository) |
| LogMgmt | `GoldBull.LogMgmt.Grpc` (server), `GoldBull.LogMgmt.PostgreSQL` (store), `GoldBull.LogMgmt.Serilog` (sink); contracts in `GoldBull.LogMgmt.Abstractions` | [LogMgmt](logmgmt/index.md) |
| OpsRotaPlus | `GoldBull.OpsRotaPlus.PostgreSQL` (store), `GoldBull.OpsRotaPlus.Notifications.<Vendor>` (adapters) and `GoldBull.OpsRotaPlus.Workflow` (escalation); contracts in `GoldBull.OpsRotaPlus.Abstractions` | [OpsRotaPlus](opsrotaplus/index.md) |
| Compliance | `GoldBull.Compliance.Abstractions` | [Compliance](compliance/index.md) |
| SAP GUI scripting | `GoldBull.Sap.GuiScripting`; for unit tests `GoldBull.Sap.GuiScripting.Testing` | Package read-mes (`src/sap/GuiScripting/README.md`, `src/sap/Testing/README.md`) |
| SAP RFC and BAPIs (built from source) | `GoldBull.Sap.NCo` | [SAP RFC](sap/index.md) |
| ServiceNow REST client | `GoldBull.ServiceNow.Api.Client` | Package read-me (`src/servicenow/Api/Client/README.md`) |
| SSH (built from source, not published yet) | `GoldBull.Ssh.Client`, `GoldBull.Ssh.Server` and the feature packages | [SSH overview](ssh/index.md) |
| JSON | `GoldBull.Json` | [JSON](json/index.md) |
| Shared libraries | `GoldBull.Http`, `GoldBull.PostgreSQL`, `GoldBull.Utils`, `GoldBull.Cli`, `GoldBull.WinNative` | The read-me of each package (sources, `src/foundation`) |

The database-backed packages need their schema scripts first: see [Database setup](database-setup.md).

## Trimming and native AOT

Every library package claims to be trimmable and AOT-compatible except these:

- every `GoldBull.Workflow*`, `GoldBull.DTFx.*` and `GoldBull.Berth*` package
- the NetTiller, OpsRotaPlus and ServiceNow packages with `Workflow` or `DTFx` in their name
- `GoldBull.Cli`, `GoldBull.CodeTools`, `GoldBull.ContainerLab`, `GoldBull.NetTiller.ContainerLab`, `GoldBull.Json`,
  `GoldBull.Sap.GuiScripting`, `GoldBull.Sap.GuiScripting.Testing`, `GoldBull.Sap.NCo`, `GoldBull.Ui.Shell.Server` and
  `GoldBull.Dashboards.Ui.Server`
- the `GoldBull.OpsRotaPlus.Notifications` adapters `AzureNotificationHubs`, `Gmail`, `Plivo`, `Sinch`, `Telnyx`,
  `Twilio` and `Vonage`
