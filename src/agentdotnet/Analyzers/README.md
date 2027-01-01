# GoldBull.AgentDotNet.Analyzers

A Roslyn analyzer for the effects that C# code declares. Put `[Effects]` on a member or a type, and it reports code there
that directly uses something the declaration does not list: a database, the network, the file system, a process, the
clock, randomness, or external state such as the console, the environment and mutable static members.

The check is opt-in and covers direct use only. Code without a declaration is not checked and calls are not followed, so
a build without findings proves nothing about what the code does. The package is in development.

## Install

```bash
dotnet add package GoldBull.AgentDotNet.Analyzers
dotnet add package GoldBull.AgentDotNet.Annotations
```

The analyzer is a development dependency; keep `PrivateAssets="all"` on its `PackageReference`.

The guide page, with the rules and how to suppress a finding:
[Effect analyzer](https://saileshbellamkonda.github.io/dotnet-projects/agentdotnet/analyzers.html).
