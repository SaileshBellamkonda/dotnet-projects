# GoldBull.NetTiller.Protocol.NetConf.DTFx

The Durable Task orchestration of the NetTiller NETCONF pack: `NetConf/ApplyWithVerification` applies a confirmed change,
reads the running configuration back, and confirms the commit when the change is there or cancels it when it is not.

```csharp
services.AddDurableTaskWorker(worker => worker
	.AddNetTillerNetConfActivities()
	.AddNetTillerNetConfOrchestrations());
```

The orchestration reaches the device only through the activities, so a worker that runs it needs no protocol package of its
own. Its input is kept in the orchestration history: never put a secret in the configuration.

## Dependencies

`GoldBull.NetTiller.Protocol.NetConf.DTFx.Abstractions` and `GoldBull.DTFx.Core`.

## Native AOT

The package does not claim Native AOT compatibility: Durable Task proxies activity interfaces at run time.
