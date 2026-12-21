# GoldBull.NetTiller.Protocol.RestConf.DTFx.Abstractions

The contracts of the Durable Task activities of the NetTiller RESTCONF pack: the activity interface, the names and
versions of the activities, and their requests and results. Reference it from an application that starts an
orchestration that uses these activities, without referencing their implementation. The package is under development.

## Contents

- `IRestConfActivities`: the six activities `RestConf/Get`, `RestConf/Put`, `RestConf/Patch`, `RestConf/Post`,
  `RestConf/Delete` and `RestConf/GetCapabilities`, all at version `V1`.
- `RestConfActivityConstants`: their names, versions and the largest request body.
- A request and a result record for each activity (`RestConfGetActivityRequestV1`, `RestConfGetActivityResultV1` and so
  on), the `RestConfActivityModuleV1` part of the capabilities result and the `RestConfActivityEncoding` enumeration.

The members and the JSON form of the records are the same as those of the records of the workflow steps of the pack; only
the names of the types differ, so that a host that imports both namespaces has no clash. A released record never changes
shape: a member that is added later is optional, and a change that is not additive ships as a new version beside the old
one.

## Dependencies

`GoldBull.DTFx.Core` and `GoldBull.NetTiller.DTFx.Abstractions` only. It does not reference `GoldBull.NetTiller.Core` or
the RESTCONF package, and requests carry no credentials.

## Native AOT

The package does not claim Native AOT compatibility: Durable Task proxies activity interfaces at run time.
