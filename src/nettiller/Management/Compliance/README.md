# GoldBull.NetTiller.Management.Compliance

Configuration compliance for NetTiller. It checks the archived, redacted configuration of a network device against a
pack of rules and gives a result with evidence for each rule. It reads text only and changes no device.

## Install

```shell
dotnet add package GoldBull.NetTiller.Management.Compliance
```

## Report

`ComplianceEvaluator.Evaluate` checks one archived version and `ComplianceReport.Create` puts the device reports of a run
together. `ToJson`, `ToCsv` and `ToMarkdown` write it. The report holds the hash of the pack and the id of each archive
version, so the same versions, device facts and pack give the same results again.

## Register

```csharp
services.AddNetTiller()
    .AddComplianceRulePack("/etc/nettiller/branch.json")
    .AddComplianceJsonFileSink("/var/lib/nettiller/compliance");
```

- `AddComplianceRulePack` takes the absolute path of a file, or a stream. The pack is read once. It is checked at once, and
  again when the host starts, with the redaction patterns of the `ConfigArchiveOptions` of the host.
- `AddComplianceScanSink<T>` adds your own `IComplianceScanSink`. A sink gets the same idempotency key when a scan step is
  delivered again.
- `AddComplianceJsonFileSink` writes one JSON file for each key and replaces it on a repeat. A file holds redacted
  configuration lines.
- Log events: 13200 to 13299.
