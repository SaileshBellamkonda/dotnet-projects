# GoldBull.NetTiller.Management.Compliance.DTFx.Abstractions

Contracts of the NetTiller compliance orchestrations. An application can start a scan orchestration with this package,
without the implementation.

## Install

```shell
dotnet add package GoldBull.NetTiller.Management.Compliance.DTFx.Abstractions
```

## Contents

- `ComplianceActivityConstants`: the names and versions of the three orchestrations
  (`ManagementCompliance/DeviceScan`, `FleetScan` and `FleetScheduledScan`) and of the three activities (`ListDevices`,
  `ReadBaseline` and `Scan`).
- `IComplianceActivities`: the interface of the activities.
- The inputs and results of the orchestrations, and the requests and results of the activities, such as
  `ComplianceFleetScanInputV1`.

The records have the names and members of those of the workflow layer. The two packages share no type.

## Native AOT

The package does not claim Native AOT compatibility: Durable Task proxies activity interfaces at run time.

## Documentation

[Compliance and fleet scans](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/21-archive-and-compliance.html#22-compliance-and-fleet-scans)
