# GoldBull.NetTiller.Management.Compliance.DTFx

Durable Task orchestrations that scan network devices for configuration compliance and drift. A scan reads the
configuration of a device into the archive, checks it against rule packs, compares it and hands the result to your
sinks. It never sends a configuration command.

## Install

```shell
dotnet add package GoldBull.NetTiller.Management.Compliance.DTFx
```

## Orchestrations

| Name | What it does |
|---|---|
| `ManagementCompliance/DeviceScan` | Scans one device of an inventory source. |
| `ManagementCompliance/FleetScan` | Lists the devices of a source and scans each, a bounded number at a time. |
| `ManagementCompliance/FleetScheduledScan` | Runs a fleet scan at an interval (1 day by default) until `MaxIterations`, or until you end it. |

You do not register them yourself: the verb of `GoldBull.NetTiller.Management.Compliance.DTFx.Activities` registers them with the
activities they call.

## Native AOT

The package does not claim Native AOT compatibility: Durable Task proxies activity interfaces at run time.

## Documentation

[Compliance and fleet scans](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/21-archive-and-compliance.html#22-compliance-and-fleet-scans)
