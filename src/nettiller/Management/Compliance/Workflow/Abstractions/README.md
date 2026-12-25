# GoldBull.NetTiller.Management.Compliance.Workflow.Abstractions

Contracts of the NetTiller compliance workflows. A client can start a scan workflow with this package, without the
implementation.

## Install

```shell
dotnet add package GoldBull.NetTiller.Management.Compliance.Workflow.Abstractions
```

## Contents

- `ComplianceWorkflowConstants`: the names and versions of the three workflows (`ManagementCompliance/DeviceScan`,
  `FleetScan` and `FleetScheduledScan`) and of the three steps (`ListDevices`, `ReadBaseline` and `Scan`).
- `IComplianceSteps`: the interface of the steps.
- The inputs and results of the workflows, and the requests and results of the steps, such as
  `ComplianceFleetScanInputV1`.

```csharp
ComplianceFleetScanInputV1 input = new("netbox") { Roles = ["edge"], MaxParallel = 5 };

_ = await client.StartWorkflowAsync(
    $"compliance-{Guid.NewGuid():N}",
    ComplianceWorkflowConstants.WORKFLOW_FLEET_SCAN_NAME,
    ComplianceWorkflowConstants.WORKFLOW_FLEET_SCAN_VERSION,
    input,
    cancellationToken);
```

## Native AOT

The package does not claim Native AOT compatibility: the workflow engine it builds on uses reflection.

## Documentation

[Compliance and fleet scans](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/21-archive-and-compliance.html#22-compliance-and-fleet-scans)
