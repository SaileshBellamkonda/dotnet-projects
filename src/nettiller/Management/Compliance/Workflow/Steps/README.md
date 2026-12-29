# GoldBull.NetTiller.Management.Compliance.Workflow.Steps

Workflow steps that run NetTiller compliance scans, and the verb that registers them and the scan workflows.

## Install

```shell
dotnet add package GoldBull.NetTiller.Management.Compliance.Workflow.Steps
```

## Register

Call the verb once for each credential domain. The host registers the domain itself with `AddNetTiller`, with its
drivers, configuration archive, rule packs, sinks and inventory sources.

```csharp
builder.Services.AddWorkflowWorker(worker => worker
    .AddNetTillerManagementComplianceSteps()
    .AddNetTillerManagementComplianceSteps("branch"));
```

- The host does not start when a domain has no archive store.
- A device is scanned only by the domain that its inventory entry names.
- A scan result holds lines of evidence only when the request asks for them and the host allows it:
  `AddNetTillerManagementComplianceSteps(configure: options => options.AllowEvidence = true)`. Evidence is redacted
  configuration text and is kept in the workflow history.

## Native AOT

The package does not claim Native AOT compatibility: the workflow engine it builds on uses reflection.

## Documentation

[Compliance and fleet scans](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/21-archive-and-compliance.html#22-compliance-and-fleet-scans)
