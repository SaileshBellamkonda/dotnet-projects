# GoldBull.NetTiller.Protocol.NetConf.DTFx.Abstractions

The contracts of the Durable Task activities of the NetTiller NETCONF pack: the activity interface, the names and versions
of the activities, and their requests and results. Reference it from an application that starts an orchestration that uses
these activities, without referencing their implementation.

## Contents

- `INetConfActivities`: `NetConf/GetCapabilities`, `NetConf/Get`, `NetConf/GetConfig`, `NetConf/ApplyChange`,
  `NetConf/ApplyConfirmed`, `NetConf/ConfirmCommit`, `NetConf/CancelCommit` and `NetConf/DiscardChanges`, all at version
  `V1`.
- `NetConfActivityConstants`: their names, versions and limits.
- A request and a result record for each activity. Their members and JSON form are those of the workflow steps of the pack;
  only the names differ. `CancelCommit` has no step.

## Dependencies

`GoldBull.DTFx.Core` and `GoldBull.NetTiller.DTFx.Abstractions` only. Requests carry no credentials. The persist id of a
confirmed commit is in the results, the requests and the orchestration history; treat it as a secret.

## Native AOT

The package does not claim Native AOT compatibility: Durable Task proxies activity interfaces at run time.
