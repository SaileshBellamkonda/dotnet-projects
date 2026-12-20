# GoldBull.NetTiller.Protocol.RestConf.Workflow.Abstractions

The contracts of the workflow steps of the NetTiller RESTCONF pack: the step interface, the names and versions of the
steps, and their requests and results. Reference it from an application that starts a workflow that uses these steps,
without referencing their implementation. The package is under development.

## Contents

- `IRestConfSteps`: the six steps `RestConf/Get`, `RestConf/Put`, `RestConf/Patch`, `RestConf/Post`, `RestConf/Delete` and
  `RestConf/GetCapabilities`, all at version `V1`.
- `RestConfStepConstants`: their names, versions and the largest request body.
- A request and a result record for each step (`RestConfGetStepRequestV1`, `RestConfGetStepResultV1` and so on), the
  `RestConfStepModuleV1` part of the capabilities result and the `RestConfStepEncoding` enumeration.

A released record never changes shape: a member that is added later is optional, and a change that is not additive ships
as a new version beside the old one.

## Dependencies

`GoldBull.NetTiller.Workflow.Abstractions` only, which brings the workflow engine. It does not reference
`GoldBull.NetTiller.Core` or the RESTCONF package, and requests carry no credentials.

## Native AOT

The package does not claim Native AOT compatibility: the workflow engine it builds on uses reflection.
