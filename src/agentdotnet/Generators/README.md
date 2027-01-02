# GoldBull.AgentDotNet.Generators

A Roslyn source generator that gives a refinement type its validating constructor. A refinement type is a partial class,
record or struct marked with `[Refinement(nameof(Predicate))]`, where `Predicate` is a static method of the type that
takes the value and returns `bool`.

Reference it as a development dependency, together with `GoldBull.AgentDotNet.Annotations`. Add
`GoldBull.AgentDotNet.Analyzers` to have the ways around the constructor reported.

```csharp
[Refinement(nameof(IsPositive))]
public readonly partial record struct Quantity
{
	private static bool IsPositive(int value) => value > 0;
}
```

The generator adds `Quantity(int value)`, which throws `ArgumentException` for a value the predicate rejects, and a
`Value` property.

The guide: [refinement types](https://saileshbellamkonda.github.io/dotnet-projects/agentdotnet/refinement-types.html).
