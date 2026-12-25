# GoldBull.NetTiller.Management.Compliance.DTFx.Activities

Durable Task activities that run NetTiller compliance scans, and the verb that registers them and the scan
orchestrations.

## Install

```shell
dotnet add package GoldBull.NetTiller.Management.Compliance.DTFx.Activities
```

## Register

Call the verb once for each credential domain. The domain needs a client, a configuration archive and inventory sources.

```csharp
builder.Services.AddDurableTaskWorker(worker => worker
    .AddNetTillerManagementComplianceActivities()
    .AddNetTillerManagementComplianceActivities("branch"));
```

- The host does not start when a domain has no archive store.
- **Every credential domain that your inventory names needs a registered worker.** A device whose domain has no
  registered activities leaves the orchestration running, and the scan does not finish.
- A scan result holds lines of evidence only when the request asks for them and the host allows it:
  `AddNetTillerManagementComplianceActivities(configure: options => options.AllowEvidence = true)`. Evidence is
  redacted configuration text and is kept in the history of the orchestration.

## Native AOT

The package does not claim Native AOT compatibility: Durable Task proxies activity interfaces at run time.

## Documentation

[Compliance and fleet scans](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/21-archive-and-compliance.html#22-compliance-and-fleet-scans)
