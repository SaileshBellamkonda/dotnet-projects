# GoldBull.NetTiller.Protocol.RestConf.Workflow.Abstractions

The contracts of the workflow steps of the NetTiller RESTCONF pack: the step interface, the names and versions of the
steps, and their requests and results. Reference it from an application that starts a workflow that uses these steps,
without referencing their implementation. The package is under development and has no public API yet.

## Dependencies

`GoldBull.NetTiller.Workflow.Abstractions` only, which brings the workflow engine. It does not reference
`GoldBull.NetTiller.Core` or the RESTCONF package, and requests carry no credentials.

## Native AOT

The package does not claim Native AOT compatibility: the workflow engine it builds on uses reflection.
