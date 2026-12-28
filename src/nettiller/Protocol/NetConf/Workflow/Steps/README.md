# GoldBull.NetTiller.Protocol.NetConf.Workflow.Steps

The workflow steps of the NetTiller NETCONF pack, on top of `GoldBull.NetTiller.Protocol.NetConf` and the step facade of
`GoldBull.NetTiller.Workflow.Steps`. A host that wants the steps adds this package and calls its verb on the workflow
worker builder:

```csharp
services.AddNetTiller(options => { options.Host = "device.example.com"; /* account and secrets */ }).UseNetConfProtocol();
services.AddWorkflowWorker(worker => worker.AddNetTillerNetConfSteps());
```

The verb registers the eight steps of `GoldBull.NetTiller.Protocol.NetConf.Workflow.Abstractions` (`NetConf/GetCapabilities`,
`NetConf/Get`, `NetConf/GetConfig`, `NetConf/ApplyChange`, `NetConf/ApplyConfirmed`, `NetConf/ConfirmCommit`,
`NetConf/CancelCommit` and `NetConf/DiscardChanges`) once for a credential domain (pass the service key of a keyed domain to prefix the names and
select the domain's client). It requires that the domain selected the NETCONF over TLS protocol: a host that did not fails at
start-up with the message of the feature requirement, whatever the order of the calls. A domain needs no session protocol (SSH,
Telnet) for these steps.

A change is a whole transaction in one session, because a lock does not outlive the session that holds it. A step answer
larger than `NetTillerStepOptions.MaxOutputLength` (65,536 characters by default) fails with `OutputLimitExceeded`; narrow the
filter or raise the limit for the domain.

## Dependencies

`GoldBull.NetTiller.Protocol.NetConf.Workflow.Abstractions`, `GoldBull.NetTiller.Protocol.NetConf`,
`GoldBull.NetTiller.Workflow.Steps`, `GoldBull.NetTiller.Workflow.Abstractions`, `GoldBull.NetTiller.Core` and the workflow
engine. It adds no third-party package and references no other protocol package and no Durable Task project.

## Native AOT

The package does not claim Native AOT compatibility: the workflow engine it builds on uses reflection.
