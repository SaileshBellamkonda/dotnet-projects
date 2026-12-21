# GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities

The Durable Task activities of the NetTiller RESTCONF pack, on top of `GoldBull.NetTiller.Protocol.RestConf` and the
activity facade of `GoldBull.NetTiller.DTFx.Activities`. A host that wants the activities adds this package and calls its
verb on the Durable Task worker builder:

```csharp
services.AddNetTiller(options => { options.Host = "device.example.com"; /* account and secrets */ }).UseRestConfProtocol();
services.AddDurableTaskWorker(worker => worker.AddNetTillerRestConfActivities());
```

The verb registers the six activities of `GoldBull.NetTiller.Protocol.RestConf.DTFx.Abstractions` (`RestConf/Get`,
`RestConf/Put`, `RestConf/Patch`, `RestConf/Post`, `RestConf/Delete` and `RestConf/GetCapabilities`) once for a credential
domain (pass the service key of a keyed domain to prefix the names and select the domain's client). It requires that the
domain selected the RESTCONF protocol: a host that did not fails at start-up with the message of the feature requirement,
whatever the order of the calls. A domain needs no session protocol (SSH, Telnet) for these activities. An activity answer
larger than `NetTillerActivityOptions.MaxOutputLength` (65,536 characters by default) fails with `OutputLimitExceeded`; raise
the limit for the domain to read larger subtrees.

## Dependencies

`GoldBull.NetTiller.Protocol.RestConf.DTFx.Abstractions`, `GoldBull.NetTiller.Protocol.RestConf`,
`GoldBull.NetTiller.DTFx.Activities`, `GoldBull.NetTiller.DTFx.Abstractions`, `GoldBull.NetTiller.Core` and
`GoldBull.DTFx.Core`. It adds no third-party package and references no other protocol package and no workflow project.

## Native AOT

The package does not claim Native AOT compatibility: Durable Task proxies activity interfaces at run time.
