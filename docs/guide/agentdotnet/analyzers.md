# Analyzers

`GoldBull.AgentDotNet.Analyzers` reports problems while you write code and when you build. The package is in development.

| Rule | Reports | Applies to |
|---|---|---|
| [GBAG001](#gbag001-undeclared-effect) | an effect that a declaration does not list | code that declares effects |
| [GBAG002](#list-the-effects-of-other-apis) | a line of an effect catalogue that cannot be read | projects with a catalogue |
| [GBAG101](#gbag101-fire-and-forget-task) | a task that is neither awaited nor handed on | all code |
| [GBAG102](#gbag102-escaping-task-scope) | a `TaskScope` that can be used after its block | code that uses `TaskScope` |
| [GBAG103](#gbag103-dropped-ownership) | a disposable whose declared ownership is dropped | code that declares ownership |
| [GBAG104](#gbag104-ignored-scope-token) | a task of a scope that ignores cancellation | code that uses `TaskScope` |
| [GBAG202 to GBAG205](refinement-types.md#what-the-analyzer-reports) | a way around the constructor of a refinement type | code with refinement types |

A build without findings does not prove that code is free of these problems: each rule looks for the cases described
below.

You can declare what a member or a type is allowed to touch, such as a database or the clock. The analyzer reports code
in it that uses something the declaration does not list, directly or through a member that declares it.

The effect check is opt-in. It looks at the code that carries a declaration and trusts what other members declare, so a
build without findings proves nothing about what the code does. See [what it cannot see](#what-the-effect-check-cannot-see).

## Install

[`agentdotnet init`](getting-started.md#set-up-a-repository) adds these references for you. By hand, add the analyzer and
the attributes to the project whose code you want to check:

```bash
dotnet add package GoldBull.AgentDotNet.Analyzers
dotnet add package GoldBull.AgentDotNet.Annotations
```

The analyzer is a development dependency. Keep `PrivateAssets="all"` on its `PackageReference`, so your own packages do
not pass it on. The attributes are an ordinary reference, for `net10.0` and `netstandard2.0`.

## Declare effects

```csharp
using GoldBull.AgentDotNet.Annotations;

[Effects(EffectKinds.Database)]
public sealed class Orders(DbConnection connection)
{
    public void Open() => connection.Open();

    // GBAG001: 'DateTime.UtcNow' has the effect Clock, which the declaration on 'Orders' does not list
    public DateTime Stamp() => DateTime.UtcNow;

    [Effects(EffectKinds.Clock)]
    public DateTime Now() => DateTime.UtcNow;
}
```

Which declaration applies:

- A declaration on a member replaces the one of its type. An accessor uses the one of its property.
- A member without one uses that of its containing type, then of the types around it.
- Lambdas and local functions use the declaration of their member.
- An override or an interface implementation does not inherit a declaration.
- Code with no declaration on it or around it is not checked.

`EffectKinds.None` allows no effect. `EffectKinds.Unknown` allows every effect.

## GBAG001: undeclared effect

A warning. Combine the kinds a member needs with `|`.

| Kind | Reported uses |
|---|---|
| `Database` | creating or calling a `DbConnection`, `DbCommand`, `IDbConnection` or `IDbCommand` |
| `Network` | creating or calling an `HttpClient`, `Socket`, `TcpClient` or `UdpClient`, and `Dns` |
| `FileSystem` | `File`, `Directory`, `FileStream`, a reader or writer over a path, `Path.GetTempFileName` |
| `Clock` | the current time, `TimeProvider`, `Stopwatch`, `Environment.TickCount` |
| `Randomness` | new GUIDs, `Random`, `RandomNumberGenerator`, `Enumerable.Shuffle`, random file names |
| `Process` | `Process` |
| `ExternalState` | `Console`, `Environment`, and static state |

- `FileSystem` also covers the members of `FileInfo` and `DirectoryInfo` that ask the disk. Reading the parts of their
  path does not count.
- Static state is writing a static member, and reading one that can change. Constants, read-only values that cannot
  change, and writes in static initialization do not count.
- `Environment.NewLine` is not reported, and the tick count is `Clock` only.
- `nameof` mentions a member without using it.
- The list is what is recognised, not every way to reach outside.

### Calls

Using a member that declares effects has those effects: calling it, constructing with it, naming it as a method group,
reading or writing its property. The declaration is found as above, in source or in a referenced assembly.

```csharp
[Effects(EffectKinds.Network)]
public void Send() { }

[Effects(EffectKinds.None)]
public void Run() => Send();    // GBAG001: 'Orders.Send' has the effect Network
```

- A property counts the accessor that runs: writing it does not count what only the getter declares.
- A virtual or interface call uses the declaration of the member the compiler binds. Overrides and implementations are
  not consulted.
- A member that declares `EffectKinds.Unknown` needs `Unknown` in the caller too.
- A member with no declaration, and not in a catalogue, counts as having no effect.

### List the effects of other APIs

For a library without declarations, add an additional file named `EffectCatalog.txt`, or `EffectCatalog.<name>.txt`:

```xml
<ItemGroup>
    <AdditionalFiles Include="EffectCatalog.txt" />
</ItemGroup>
```

Each line is the documentation comment id of a type, method or property, a semicolon and the kinds:

```text
# The mail vendor
M:Vendor.Mail.Client.Send(System.String);Network
T:Vendor.Storage.Store;Database,FileSystem
```

A type entry covers the members it declares and those of its nested types. Entries add to what is declared or
recognised; they cannot take an effect away. A line that cannot be read is reported as GBAG002 and adds nothing.

### Add the missing kind

The code fix for GBAG001 adds the missing kinds to the declaration that applies, on the member or on the type, and keeps
the kinds already there. Fixing all occurrences merges the kinds of each declaration.

### What the effect check cannot see

- Code without a declaration, and members that neither declare effects nor are listed or recognised.
- What a delegate, event or lambda passed in from elsewhere does when called. A lambda written in a member is checked as
  part of that member.
- Overrides and implementations behind a virtual or interface call.
- Reflection, `dynamic` and native code.
- Calls the compiler writes for you: operators, conversions, `foreach`, `using` and interpolation.

## TaskScope

`TaskScope`, in the `GoldBull.AgentDotNet.Concurrency` package, runs several tasks as one block: `RunAsync` returns only
when every task the scope started has ended.

```bash
dotnet add package GoldBull.AgentDotNet.Concurrency
```

```csharp
await TaskScope.RunAsync(
    scope =>
    {
        _ = scope.Start(token => LoadOrdersAsync(token));
        _ = scope.Start(token => LoadPricesAsync(token));
        return Task.CompletedTask;
    },
    new TaskScopeOptions { Deadline = TimeSpan.FromSeconds(30) },
    cancellationToken);
```

- The first failure cancels the token of the other tasks. One failure is rethrown; several become an
  `AggregateException`.
- A caller that cancels gets an `OperationCanceledException`, and a passed deadline a `TimeoutException`.
- Cancellation is cooperative. A task that ignores the token is still awaited, also past the deadline.

## GBAG101: fire-and-forget task

A warning. A `Task` or `ValueTask` that nothing awaits loses its failure.

```csharp
_ = SendAsync();               // GBAG101
Task pending = SendAsync();    // GBAG101 when 'pending' is never read
await SendAsync();             // fine
```

A statement that the compiler already reports with CS4014 is not reported again. A task that `TaskScope.Start` returns
belongs to its scope. A local that is read anywhere counts as handed on.

## GBAG102: escaping task scope

A warning. A scope that is stored or returned, by itself or inside a delegate, can be used after the block that awaits
its tasks. So can one captured by a delegate given to `Task.Run`.

```csharp
_scope = scope;                          // GBAG102
_retry = () => scope.Start(SendAsync);   // GBAG102
Prepare(scope);                          // fine
```

A scope passed to a method is not followed, and neither is a delegate that is kept in a local first.

## GBAG103: dropped ownership

A warning. Two attributes of `GoldBull.AgentDotNet.Annotations` say who disposes a value:

```csharp
public static void Save([TakesOwnership] Stream content)   // GBAG103 unless 'content' is disposed or handed on
{
    // ...
}

[return: TransfersOwnership]
public static MemoryStream Buffer() => new();              // a caller that drops the result gets GBAG103
```

Handed on means stored, returned or passed to another `[TakesOwnership]` parameter. A value given to a constructor or
added to a collection counts as stored. One such use anywhere is enough: paths through the code are not followed.

The rule adds to three .NET rules and does not repeat them. CA2000 reports many disposables that are never disposed,
CA2213 disposable fields, and CA2016 a cancellation token that is not passed on. By default CA2000 and CA2213 are off and
CA2016 is only a suggestion, so turn them on:

```ini
[*.cs]
dotnet_diagnostic.CA2000.severity = warning
dotnet_diagnostic.CA2213.severity = warning
dotnet_diagnostic.CA2016.severity = warning
```

Without CA2000, a dropped result of a method whose name contains `Create` or `Open` can go unreported, because GBAG103
leaves it to that rule.

## GBAG104: ignored scope token

A warning. A lambda given to `TaskScope.Start` that never uses its token cannot be cancelled by the scope.

```csharp
_ = scope.Start(_ => Task.Delay(1000));              // GBAG104
_ = scope.Start(token => Task.Delay(1000, token));   // fine
```

A lambda that reads `CancellationToken` of the same scope is fine too. A method given by name is not checked.

## Change or suppress a finding

Fix the declaration or the code where you can. The settings below work for every `GBAG` rule. To change the severity for a folder or project, use `.editorconfig`:

```ini
[*.cs]
dotnet_diagnostic.GBAG001.severity = suggestion
```

To accept one use, suppress it on the narrowest member and say why:

```csharp
[SuppressMessage("GoldBull.AgentDotNet", "GBAG001", Justification = "The time is only written to a log.")]
```
