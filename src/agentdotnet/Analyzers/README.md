# GoldBull.AgentDotNet.Analyzers

A Roslyn analyzer for the effects that C# code declares. Put `[Effects]` on a member or a type, and it reports code there
that directly uses something the declaration does not list: a database, the network, the file system, a process, the
clock, randomness, or external state such as the console, the environment and mutable static members.

It also reports a use of a member that declares such an effect, in source or in a referenced assembly, and of an API that
your `EffectCatalog.txt` additional file lists (GBAG002 reports a line it cannot read). A code fix adds the missing kind
to the declaration.

The effect check is opt-in and is not proof. Code without a declaration is not checked, a member that neither declares nor
is listed counts as having no effect, and delegate calls are not followed, so a build without findings proves nothing about
what the code does. The package is in development.

It also reports a `Task` or `ValueTask` that is neither awaited nor handed on (GBAG101), in all code: a discard, a
statement the compiler does not already report with CS4014, or a local that is never read. A task that `TaskScope.Start`
returns belongs to its scope and is not reported.

Two more rules cover `TaskScope` itself: a scope that is stored or returned, also inside a delegate (GBAG102), and a
lambda given to `TaskScope.Start` that ignores its cancellation token (GBAG104).

GBAG103 reports dropped ownership: a `[TakesOwnership]` parameter, or a `[return: TransfersOwnership]` result, that is
not disposed, stored, returned or handed on. It adds to CA2000, CA2213 and CA2016 and does not replace them.

GBAG202 to GBAG205 report a value of a [refinement type](https://saileshbellamkonda.github.io/dotnet-projects/agentdotnet/refinement-types.html) that its predicate never
checked.

## Install

```bash
dotnet add package GoldBull.AgentDotNet.Analyzers
dotnet add package GoldBull.AgentDotNet.Annotations
```

The analyzer is a development dependency; keep `PrivateAssets="all"` on its `PackageReference`.

The guide page, with the rules and how to suppress a finding:
[Analyzers](https://saileshbellamkonda.github.io/dotnet-projects/agentdotnet/analyzers.html).
