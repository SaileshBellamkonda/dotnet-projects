# GoldBull.NetTiller.Governance.PolicyEngine

Decides whether a command may run, by rules over role, device type, site, operation, access and command text. A command is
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

To hold devices read-only, deny on the access and not on the operation:

```csharp
options.Rules.Add(new PolicyRule { Effect = PolicyEffect.Deny, ReasonCode = "change.read-only", Access = { DeviceOperationAccess.Write, DeviceOperationAccess.Control } });
```

A call of the command line says nothing about its access, so it counts as a write unless it is a configuration read, a
connection test or a device type detection. Such a rule refuses a `show` command too. A configuration read with a
command of your own counts as a read, so guard that command with a rule on `Commands`. A typed operation of an endpoint
protocol can also be matched by its protocol and by a glob over its name, with a `TypedOperationRule` (experimental).
In configuration those rules go under `TypedRules`.

A rule with `RequireApproval` needs an approval hook to approve it, for example from
`GoldBull.NetTiller.Governance.Approval`. A rule judges text, so it is not authorization: keep the authorization of the
device in force.

## You also need

- `GoldBull.NetTiller.Core` (installed as a dependency).

## Documentation

[Governance packages guide](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/04h-governance-packages.html)
