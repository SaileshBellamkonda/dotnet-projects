# GoldBull.NetTiller.Governance.PolicyEngine

Decides whether a command may run, by rules over role, device type, site, operation and command text. A command is
allowed, denied, or held until it is approved. The same rules judge client calls and the text that a session writes.

## Install

```shell
dotnet add package GoldBull.NetTiller.Governance.PolicyEngine
```

## Usage

```csharp
builder.Services
    .AddNetTiller("NetTiller")
    .ConfigureGovernance(static governance => governance
        .AddPolicyEngine()
        .UpdatePolicyEngine(static options =>
        {
            options.Rules.Add(new PolicyRule { Effect = PolicyEffect.Deny, ReasonCode = "change.reload", Commands = { "^reload" } });
            options.Rules.Add(new PolicyRule { Effect = PolicyEffect.RequireApproval, ReasonCode = "change.shutdown", Commands = { "^shutdown$" } });
        }));
```

Rules can also come from configuration, in the section `NetTiller:Governance:PolicyEngine`. A command that no rule
matches gets `PolicyEngineOptions.DefaultEffect`, which is `Allow`.

A rule with `RequireApproval` needs an approval hook to approve it, for example from
`GoldBull.NetTiller.Governance.Approval`. A rule judges text, so it is not authorization: keep the authorization of the
device in force.

## You also need

- `GoldBull.NetTiller.Core` (installed as a dependency).

## Documentation

[Governance packages guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/04d-governance-packages.md)
