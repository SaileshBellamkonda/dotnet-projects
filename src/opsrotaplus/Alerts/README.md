# GoldBull.OpsRotaPlus.Alerts

Reads the webhook payloads of monitoring systems and turns them into OpsRotaPlus alerts. It parses, routes and groups;
it opens nothing itself and needs no workflow engine.

It holds, in the namespace `GoldBull.OpsRotaPlus.Alerts`:

- `AlertParser`, with `AlertmanagerParser` (webhook payload version 4), `GrafanaParser` (version 1) and
  `GenericAlertParser` (any JSON body, read through JMESPath expressions). Each gives an `AlertSignalV1`.
- `AlertRouter`, which gives each alert of a signal its deduplication key, assignment group, severity and ticket
  reference from an `AlertSourceOptions`.
- `AlertDataV1`, the data of an alert, which level conditions and automation rules read.

A delivery is untrusted input: texts are capped and lose their control characters, and a group of any size is cut to
fit and marked as truncated instead of being refused.

## Install

```bash
dotnet add package GoldBull.OpsRotaPlus.Alerts
```

## Usage

```csharp
using GoldBull.OpsRotaPlus.Alerts;

AlertSourceOptions source = new() { Format = AlertFormat.Alertmanager, DefaultAssignmentGroup = operations };
source.Rules.Add(new AlertRoutingRule
{
    Condition = """{"==":[{"var":"labels.team"},"db"]}""",
    AssignmentGroupId = databaseTeam
});

AlertSignalV1 signal = AlertParser.Parse(body, "alertmanager", source);

foreach (AlertRouteV1 route in AlertRouter.Route(signal, source).Routes)
{
    JsonObject data = AlertDataV1.FromSignal(route.Signal).ToJson(maxBytes: 64 * 1024);
}
```

## Documentation

[Alert sources](https://saileshbellamkonda.github.io/dotnet-projects/opsrotaplus/alert-sources.html)
