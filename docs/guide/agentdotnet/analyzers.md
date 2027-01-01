# Effect analyzer

You can declare what a member or a type is allowed to touch, such as a database or the clock.
`GoldBull.AgentDotNet.Analyzers` reports code in it that directly uses something the declaration does not list, while you
write it and when you build. The package is in development.

The check is opt-in and covers direct use only. It looks at the code that carries a declaration and does not follow
calls, so a build without findings proves nothing about what the code does.

## Install

Add the analyzer and the attributes to the project whose code you want to check:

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

## Change or suppress a finding

Fix the declaration or the code where you can. To change the severity for a folder or project, use `.editorconfig`:

```ini
[*.cs]
dotnet_diagnostic.GBAG001.severity = suggestion
```

To accept one use, suppress it on the narrowest member and say why:

```csharp
[SuppressMessage("GoldBull.AgentDotNet", "GBAG001", Justification = "The time is only written to a log.")]
```
