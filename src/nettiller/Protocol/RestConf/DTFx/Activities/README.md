# GoldBull.NetTiller.Protocol.RestConf.DTFx.Activities

The Durable Task activities of the NetTiller RESTCONF pack, on top of `GoldBull.NetTiller.Protocol.RestConf` and the
activity facade of `GoldBull.NetTiller.DTFx.Activities`. A host that wants the activities adds this package and calls its
verb on the Durable Task worker builder. The package is under development and has no public API yet.

## Dependencies

`GoldBull.NetTiller.Protocol.RestConf.DTFx.Abstractions`, `GoldBull.NetTiller.Protocol.RestConf`,
`GoldBull.NetTiller.DTFx.Activities`, `GoldBull.NetTiller.DTFx.Abstractions`, `GoldBull.NetTiller.Core` and
`GoldBull.DTFx.Core`. It adds no third-party package and references no other protocol package and no workflow project.

## Native AOT

The package does not claim Native AOT compatibility: Durable Task proxies activity interfaces at run time.
