# GoldBull.NetTiller.Protocol.NetConf.DTFx.Activities

The Durable Task activities of the NetTiller NETCONF pack, on top of `GoldBull.NetTiller.Protocol.NetConf` and the activity
facade of `GoldBull.NetTiller.DTFx.Activities`:

```csharp
services.AddNetTiller(options => { options.Host = "device.example.com"; /* account and certificates */ }).UseNetConfProtocol();
services.AddDurableTaskWorker(worker => worker.AddNetTillerNetConfActivities());
```

The verb registers the activities of `GoldBull.NetTiller.Protocol.NetConf.DTFx.Abstractions` once for a credential domain
(pass the service key of a keyed domain to prefix the names and select the domain's client). It requires that the domain
selected the NETCONF protocol, and needs no session protocol.

## Dependencies

The pack's contracts and protocol package, `GoldBull.NetTiller.DTFx.Activities`, `GoldBull.NetTiller.DTFx.Abstractions`,
`GoldBull.NetTiller.Core` and `GoldBull.DTFx.Core`. No third-party package and no workflow project.

## Native AOT

The package does not claim Native AOT compatibility: Durable Task proxies activity interfaces at run time.
