# GoldBull.NetTiller.Management.Compliance.Workflow

Workflows that scan network devices for configuration compliance and drift.

The package is under construction.

## Install

```shell
dotnet add package GoldBull.NetTiller.Management.Compliance.Workflow
```

## Inventory changes

The steps keep the listing of an inventory source for up to a minute, each worker its own. A change in the source is
seen after that. A device that moved to another credential domain can until then still be reached by the steps of its
old domain, with that domain's credentials, and be refused by the steps of its new one.

## Native AOT

The package does not claim Native AOT compatibility: the workflow engine it builds on uses reflection.
