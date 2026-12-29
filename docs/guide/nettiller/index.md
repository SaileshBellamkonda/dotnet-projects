# NetTiller: Network Device Automation

> **Scope**: This guide documents the NetTiller feature family: a library that drives network devices through their
> interactive command line, a standalone dependency-injection surface for ASP.NET Core and the Generic Host, and the
> workflow steps and workflows built on it. Coding standards are not restated here; see
> `docs/dev/code-standards.md`. Layering rules are in
> `docs/dev/architecture.md`. The Durable Task layer over the same client is documented in
> [the DTFx guide](../dtfx/index.md).

NetTiller opens a shell to a device over a wire-protocol package (SSH or Telnet), detects the prompt, disables paging,
walks the platform's mode machine (enable, configuration, commit), sends commands and configuration, reads the output,
and can turn that output into structured records. A platform is described by data (a `PlatformDescriptor`) plus the
smallest `DeviceDriver` subclass; the engine in `NetTiller.Core` contains no wire code, so a wire protocol, a parser, a
credential source, a state source or a governance rule is a feature that the application selects by calling a verb of its package. Everything is
exposed through one facade, `INetTillerClient`, that any dependency-injection container can provide. The workflow layer
is a thin wrapper over that same facade. A device that has no shell is reached over HTTPS with the RESTCONF client of
[chapter 19](19-restconf.md), or over TLS with the NETCONF client of [chapter 22](22a-netconf.md). Neither is part of that
facade.

The packages are published to nuget.org and GitHub Packages; [Getting started](../getting-started.md) shows how to install
them and which ones each use needs.

## Chapters

- [1. Standalone use](01-standalone-use.md)
- [2a. Layering and the feature model](02a-layering-and-feature-model.md)
- [2b. Seams and a host end to end](02b-seams-and-a-host.md)
- [2c. A third-party package, profiles and the standalone guarantee](02c-third-party-package-and-standalone-guarantee.md)
- [3. Options](03-options.md)
- [4.1-4.3 Client API and sessions](04a-client-and-sessions.md)
- [4.4a Parsing templates](04b-parsing-templates.md)
- [4.4b Parsing matching, shipped templates and suggestions](04c-parsing-matching-and-results.md)
- [4.4c-4.5 Structured chain, comparisons and detection](04d-structured-chain-and-detection.md)
- [4.6-4.8 Sessions, leases, retry, pool and filters](04e-sessions-leases-and-filters.md)
- [4.9-4.11 Approval, actor and write gate](04f-approval-actor-and-write-gate.md)
- [4.12-4.14 Connection guard, dry run and fleet runner](04g-connection-guard-dry-run-and-fleet.md)
- [4.15-4.20 Governance packages](04h-governance-packages.md)
- [5. Configuration utilities](05-configuration-utilities.md)
- [6. File transfer](06-file-transfer.md)
- [7. Driver catalogue and vendor packages](07a-driver-catalogue.md)
- [7.1-7.4 Platform notes, secrets, Linux and experimental drivers](07b-platform-notes-and-experimental-drivers.md)
- [8. Commit-model safety](08-commit-model-safety.md)
- [9. Security model](09-security-model.md)
- [10.1-10.3 Instruments and logging](10a-instruments-and-logging.md)
- [10.4-10.5 Tracing and session transcripts](10b-tracing-and-transcripts.md)
- [10.6-10.7 Health checks and audit events](10c-health-and-audit.md)
- [11.1-11.2 Registration and step catalogue](11a-registration-and-step-catalogue.md)
- [11.3-11.9 Conventions, failures, options and hygiene](11b-conventions-failures-and-options.md)
- [12.1-12.3 Catalogue, replay safety and the push flow](12a-catalogue-replay-and-push-flow.md)
- [12.4-12.9 Commit model, fleet push, port-down and planners](12b-commit-model-fleet-port-down-and-planners.md)
- [13. Testing your application](13-testing-your-app.md)
- [14. Adding a platform](14-adding-a-platform.md)
- [15. Known limitations](15-known-limitations.md)
- [16. Troubleshooting](16-troubleshooting.md)
- [17. Design guarantees](17-design-guarantees.md)
- [18. Satellite authoring](18-satellite-authoring.md)
- [19. RESTCONF](19-restconf.md)
- [20. Inventory: NetBox, Nautobot, merging, caching and the lifecycle report](20-inventory.md)
- [21-22. Configuration archive, compliance and fleet scans](21-archive-and-compliance.md)
- [22.1-22.7 NETCONF](22a-netconf.md)
- [22.8-22.14 NETCONF governance, errors and limits](22b-netconf-governance-and-operations.md)

## NetTiller on Durable Task

- [Activities](durable-task/activities.md)
- [Activity conventions, failures and options](durable-task/activities-conventions.md)
- [Governance and telemetry](durable-task/governance-and-telemetry.md)
- [Orchestrations](durable-task/orchestrations.md)
- [Port-down orchestration, planners and limits](durable-task/orchestrations-port-down-and-planners.md)
