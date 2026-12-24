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
