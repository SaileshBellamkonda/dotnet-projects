# GoldBull.AgentDotNet.Annotations

Attributes with which C# code declares effects, ownership and refinement types. The package is in development.

- `[Effects]` with `EffectKinds` states what a member or type may use. `GoldBull.AgentDotNet.Analyzers` checks it.
- `[TakesOwnership]`, `[TransfersOwnership]` and `[Refinement]` are declared here and nothing reads them yet.

The attributes do nothing by themselves.

## Install

```bash
dotnet add package GoldBull.AgentDotNet.Annotations
```

It targets `net10.0` and `netstandard2.0` and depends on no package.

The guide page for the effect check:
[Effect analyzer](https://saileshbellamkonda.github.io/dotnet-projects/agentdotnet/analyzers.html).
