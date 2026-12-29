# GoldBull.NetTiller.Protocol.NetConf.Workflow.Abstractions

The contracts of the workflow steps of the NetTiller NETCONF pack: the step interface, the names and versions of the steps,
and their requests and results. Reference it from an application that starts a workflow that uses these steps, without
referencing their implementation.

## Contents

- `INetConfSteps`: the eight steps `NetConf/GetCapabilities`, `NetConf/Get`, `NetConf/GetConfig`, `NetConf/ApplyChange`,
  `NetConf/ApplyConfirmed`, `NetConf/ConfirmCommit`, `NetConf/CancelCommit` and `NetConf/DiscardChanges`, all at version `V1`.
- `NetConfStepConstants`: their names, versions and limits.
- A request and a result record for each step (`NetConfGetStepRequestV1`, `NetConfGetStepResultV1` and so on), the
  `NetConfStepModuleV1` and `NetConfStepWarningV1` parts of the results, and the `NetConfStepDatastore` and
  `NetConfStepDefaultOperation` enumerations.

A released record never changes shape: a member that is added later is optional, and a change that is not additive ships as a
new version beside the old one.

## Dependencies

`GoldBull.NetTiller.Workflow.Abstractions` only, which brings the workflow engine. It does not reference
`GoldBull.NetTiller.Core` or the NETCONF package, and requests carry no credentials. The persist id of a confirmed commit is in
the results and in the workflow history; treat it as a secret.

## Native AOT

The package does not claim Native AOT compatibility: the workflow engine it builds on uses reflection.
