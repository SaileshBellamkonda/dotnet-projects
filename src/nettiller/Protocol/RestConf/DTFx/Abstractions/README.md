# GoldBull.NetTiller.Protocol.RestConf.DTFx.Abstractions

The contracts of the Durable Task activities of the NetTiller RESTCONF pack: the activity interface, the names and
versions of the activities, and their requests and results. Reference it from an application that starts an
orchestration that uses these activities, without referencing their implementation. The package is under development and
has no public API yet.

## Dependencies

`GoldBull.DTFx.Core` only. It does not reference `GoldBull.NetTiller.Core` or the RESTCONF package, and requests carry no
credentials.

## Native AOT

The package does not claim Native AOT compatibility: Durable Task proxies activity interfaces at run time.
