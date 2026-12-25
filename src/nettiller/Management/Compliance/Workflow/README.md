# GoldBull.NetTiller.Management.Compliance.Workflow

Workflows that scan network devices for configuration compliance and drift. A scan reads the configuration of a device
into the archive, checks it against rule packs, compares it and hands the result to your sinks. It never sends a
configuration command.

## Install

```shell
dotnet add package GoldBull.NetTiller.Management.Compliance.Workflow
```

## Workflows

| Name | What it does |
|---|---|
| `ManagementCompliance/DeviceScan` | Scans one device of an inventory source. |
| `ManagementCompliance/FleetScan` | Lists the devices of a source and scans each, a bounded number at a time. |
| `ManagementCompliance/FleetScheduledScan` | Runs a fleet scan at an interval (1 day by default) until `MaxIterations`, or until you end it. |

You do not register them yourself: the verb of `GoldBull.NetTiller.Management.Compliance.Workflow.Steps` registers them with the steps
they call.

## Inventory changes

The steps keep the listing of an inventory source for up to a minute, each worker its own. A change in the source is
seen after that. A device that moved to another credential domain can until then still be reached by the steps of its
old domain, with that domain's credentials, and be refused by the steps of its new one.

## Native AOT

The package does not claim Native AOT compatibility: the workflow engine it builds on uses reflection.

## Documentation

[Compliance and fleet scans](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/21-archive-and-compliance.html#22-compliance-and-fleet-scans)
