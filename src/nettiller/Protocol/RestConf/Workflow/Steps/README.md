# GoldBull.NetTiller.Protocol.RestConf.Workflow.Steps

The workflow steps of the NetTiller RESTCONF pack, on top of `GoldBull.NetTiller.Protocol.RestConf` and the step facade
of `GoldBull.NetTiller.Workflow.Steps`. A host that wants the steps adds this package and calls its verb on the workflow
worker builder. The package is under development and has no public API yet.

## Dependencies

`GoldBull.NetTiller.Protocol.RestConf.Workflow.Abstractions`, `GoldBull.NetTiller.Protocol.RestConf`,
`GoldBull.NetTiller.Workflow.Steps`, `GoldBull.NetTiller.Workflow.Abstractions`, `GoldBull.NetTiller.Core` and the
workflow engine. It adds no third-party package and references no other protocol package and no Durable Task project.

## Native AOT

The package does not claim Native AOT compatibility: the workflow engine it builds on uses reflection.
