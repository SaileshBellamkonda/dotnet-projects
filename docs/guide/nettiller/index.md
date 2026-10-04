# NetTiller: Network Device Automation

> **Scope**: This guide documents the NetTiller feature family: a library that drives network devices through their
> interactive command line, a standalone dependency-injection surface for ASP.NET Core and the Generic Host, and the
> workflow steps and workflows built on it. Coding standards are not restated here; see
> [`code-standards.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/code-standards.md). Layering rules are in
> [`architecture.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/architecture.md). The Durable Task layer over the same client is documented in
> [`dtfx/index.md`](../dtfx/index.md).

NetTiller opens a shell to a device over a wire-protocol package (SSH or Telnet), detects the prompt, disables paging,
walks the platform's mode machine (enable, configuration, commit), sends commands and configuration, reads the output,
and can turn that output into structured records. A platform is described by data (a `PlatformDescriptor`) plus the
smallest `DeviceDriver` subclass; the engine in `NetTiller.Core` contains no wire code, so a wire protocol, a parser, a
credential source, a state source or a governance rule is a feature that the application selects by calling a verb of its package. Everything is
exposed through one facade, `INetTillerClient`, that any dependency-injection container can provide. The workflow layer
is a thin wrapper over that same facade.

The packages are published to nuget.org and GitHub Packages; [Getting started](../getting-started.md) shows how to install
them and which ones each use needs.

## Chapters

- [1. Standalone use](01-standalone-use.md)
- [2. Projects and packages](02-projects-and-packages.md)
- [3. Options](03-options.md)
- [4. Client API and sessions](04a-client-and-sessions.md)
- [4. Parsing and detection](04b-parsing.md)
- [4. Sessions and governance](04c-sessions-and-governance.md)
- [4. Governance packages](04d-governance-packages.md)
- [5. Configuration utilities](05-configuration-utilities.md)
- [6. File transfer](06-file-transfer.md)
- [7. Driver catalogue](07-driver-catalogue.md)
- [8. Commit-model safety](08-commit-model-safety.md)
- [9. Security model](09-security-model.md)
- [10. Telemetry and logging](10-telemetry-and-logging.md)
- [11. Workflow steps](11-workflow-steps.md)
- [12. Workflows](12-workflows.md)
- [13. Testing your application](13-testing-your-app.md)
- [14. Adding a platform](14-adding-a-platform.md)
- [15. Known limitations](15-known-limitations.md)
- [16. Troubleshooting](16-troubleshooting.md)
- [17. Design guarantees](17-design-guarantees.md)
- [18. Satellite authoring](18-satellite-authoring.md)

## NetTiller on Durable Task

- [Activities](durable-task/activities.md)
- [Governance and telemetry](durable-task/governance-and-telemetry.md)
- [Orchestrations](durable-task/orchestrations.md)
