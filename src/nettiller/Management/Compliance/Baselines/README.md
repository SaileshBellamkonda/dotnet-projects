# GoldBull.NetTiller.Management.Compliance.Baselines

Hardening rules for Cisco IOS and IOS XE, Arista EOS and VyOS, as a rule pack for
`GoldBull.NetTiller.Management.Compliance`. The rules are the wording of this project. They follow no published benchmark
and claim no compliance with one.

## Install

```shell
dotnet add package GoldBull.NetTiller.Management.Compliance.Baselines
```

## Register

```csharp
services.AddNetTiller()
    .AddBaselineRules()
    .AddComplianceJsonFileSink("/var/lib/nettiller/compliance");
```
