# GoldBull.NetTiller.Protocol.RestConf.Workflow.Steps

The workflow steps of the NetTiller RESTCONF pack, on top of `GoldBull.NetTiller.Protocol.RestConf` and the step facade
of `GoldBull.NetTiller.Workflow.Steps`. A host that wants the steps adds this package and calls its verb on the workflow
worker builder:

```csharp
services.AddNetTiller(options => { options.Host = "device.example.com"; /* account and secrets */ }).UseRestConfProtocol();
services.AddWorkflowWorker(worker => worker.AddNetTillerRestConfSteps());
```

The verb registers the six steps of `GoldBull.NetTiller.Protocol.RestConf.Workflow.Abstractions` (`RestConf/Get`,
`RestConf/Put`, `RestConf/Patch`, `RestConf/Post`, `RestConf/Delete` and `RestConf/GetCapabilities`) once for a credential
domain (pass the service key of a keyed domain to prefix the names and select the domain's client). It requires that the
domain selected the RESTCONF protocol: a host that did not fails at start-up with the message of the feature requirement,
whatever the order of the calls. A domain needs no session protocol (SSH, Telnet) for these steps. A step answer larger than
`NetTillerStepOptions.MaxOutputLength` (65,536 characters by default) fails with `OutputLimitExceeded`; raise the limit for
the domain to read larger subtrees.

## Dependencies

`GoldBull.NetTiller.Protocol.RestConf.Workflow.Abstractions`, `GoldBull.NetTiller.Protocol.RestConf`,
`GoldBull.NetTiller.Workflow.Steps`, `GoldBull.NetTiller.Workflow.Abstractions`, `GoldBull.NetTiller.Core` and the
workflow engine. It adds no third-party package and references no other protocol package and no Durable Task project.

## Native AOT

The package does not claim Native AOT compatibility: the workflow engine it builds on uses reflection.
