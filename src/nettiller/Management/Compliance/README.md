# GoldBull.NetTiller.Management.Compliance

Configuration compliance for NetTiller. It checks the archived, redacted configuration of a network device against a
pack of rules and gives a result with evidence for each rule. It reads text only and changes no device.

## Install

```shell
dotnet add package GoldBull.NetTiller.Management.Compliance
```

## What is checked

- `requireSection` of a `section` check is `false` when the pack does not set it: a configuration without any matching
  block then passes the check. Set it to `true` where the block has to be there.
- A `section` check can name a line in `when`, such as `{ "literal": "no shutdown" }`. It then asks only the blocks that
  hold that line, anywhere inside them. A block without it still counts for `requireSection`. Where a mask leaves it open
  whether a block holds the line, the rule gives `Error` instead of `Failed`.
- An `absent` check names one `literal` or `regex`, or several patterns in `lines`, none of which may be found.
- Comments (lines that start with `!` or `#`, and `/* */`), banner texts, the lines of a quoted value after its first
  one, and what the device does not run are not checked. No rule can ask for a comment: a pack with a literal that
  starts with `!`, `#` or `/*` is refused. A `regex` is not tested for this, so write none that asks for a comment.
- A banner without a text keeps its end beside its command, such as `banner login ^C^C`, `banner login EOF` on EOS and
  `pre-login ""`, so that a rule can tell it from a banner with a text.
- A rule gives `Error`, never `Passed`, when the text cannot be read for certain, such as a banner, comment or quoted
  value without a clear end, a delimiter of a banner outside a banner header, or more than 200,000 lines.
- A check also gives `Error` when a masked line could hold what it asks for. A mask never stands for an empty quoted
  value: redaction leaves `""` and `''` as they are.
- The text is redacted again before it is read, so the evidence of a report shows no secret that the built-in rules
  know.

## Report

`ComplianceEvaluator.Evaluate` checks one archived version and `ComplianceReport.Create` puts the device reports of a run
together. `ToJson`, `ToCsv` and `ToMarkdown` write it. The report holds the hash of the pack and the id of each archive
version, so the same versions, device facts and pack give the same results again. The hash of a configuration is in the
report only when the archive made it with a key.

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

## Scans

Steps and workflows for the workflow engine are in `GoldBull.NetTiller.Management.Compliance.Workflow.Steps`, and
activities and orchestrations for Durable Task in `.DTFx.Activities`. On Durable Task, every credential domain that the
inventory names needs a registered worker, or a fleet scan stays running.

The `.Baselines` package has hardening rules. None of them has been checked on a real device, and no compliance with a
published benchmark is claimed.

## Documentation

[Compliance and fleet scans](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/21-archive-and-compliance.html)
