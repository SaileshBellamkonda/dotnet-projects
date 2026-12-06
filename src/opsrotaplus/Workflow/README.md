# GoldBull.OpsRotaPlus.Workflow

The package reserved for the implementations of the OpsRotaPlus workflow steps.

**It contains no types yet.** There is nothing to register or call. It brings in
`GoldBull.OpsRotaPlus.Workflow.Abstractions`, which declares the step interfaces: automation rule selection, resource
assignment, escalation matrix selection, and notifications by email, SMS, phone call, push, Slack and Teams.

## Install

```bash
dotnet add package GoldBull.OpsRotaPlus.Workflow
```

To use the contracts today, implement the interfaces yourself. The abstractions package is enough for that.

## Works with

- `GoldBull.OpsRotaPlus.Workflow.Abstractions`: the step contracts.
- `GoldBull.OpsRotaPlus.Abstractions`: the domain model and the data and notification service contracts.
- `GoldBull.OpsRotaPlus.PostgreSQL` and the `GoldBull.OpsRotaPlus.Notifications.*` packages: implementations your own
  steps can call.

## Documentation

[OpsRotaPlus guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/opsrotaplus.md)
