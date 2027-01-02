# Refinement types

A refinement type is a type whose values satisfy a predicate, such as a quantity above zero. `GoldBull.AgentDotNet`
generates the validating constructor, and an analyzer reports the ways around it. It is a run-time check with a few
compile-time warnings, not a proof.

## Declare one

Reference `GoldBull.AgentDotNet.Annotations`, and `GoldBull.AgentDotNet.Generators` and
`GoldBull.AgentDotNet.Analyzers` as development dependencies. Mark a partial class, record or struct, and name the
predicate with `nameof`:

```csharp
[Refinement(nameof(IsPositive))]
public readonly partial record struct Quantity
{
	private static bool IsPositive(int value) => value > 0;
}
```

The predicate is a static method of the type that returns `bool` and takes one parameter by value. The parameter's type
is the type of the value. The generator adds:

- `public Quantity(int value)`, which throws `ArgumentException` for a value the predicate rejects.
- `public int Value { get; }`.
- `public static CsCheck.Gen<Quantity> Generator`, only where the project references
  [CsCheck](https://github.com/AnthonyLloyd/CsCheck) and CsCheck has a generator for the value's type. It filters random
  values through the predicate, so CsCheck gives up on a predicate that accepts very few.

A class or a record compares and prints as you declare it; the generator adds no equality.

The generator reports `GBAG201` for a type it cannot complete: one that is not partial, is static, abstract, file-local
or a ref struct, has a primary constructor, already has a member named `Value`, or lacks a single matching predicate.

## Class or struct

A class is the safer choice: its default value is `null`, which nullable reference types already track. A struct costs
no allocation, but C# can create one without calling any constructor, and its `Value` is then the default of its type.

## What the analyzer reports

| Rule | Reports |
|------|---------|
| `GBAG202` | `default`, `new Quantity()` and `Activator.CreateInstance` of a refinement struct |
| `GBAG203` | an array of a refinement struct whose elements are not given, including `Array.Resize` and `GC.AllocateArray` |
| `GBAG204` | `RuntimeHelpers.GetUninitializedObject`, `FormatterServices`, `Unsafe.SkipInit` and `Unsafe.As` |
| `GBAG205` | a constructor of your own that does not chain to `this(value)`, or that assigns `Value` |

## What it does not see

- A field or array element of a refinement struct inside another type that is never assigned.
- `default(T)` and `new T()` in generic code, reflection and `with` on a value you already misbuilt.
- Serializers that create objects without calling a constructor.

## Deserialization

`System.Text.Json` with reflection calls the generated constructor, so an invalid or missing value throws. The
`System.Text.Json` source generator cannot see code that another generator wrote: do not use a `JsonSerializerContext`
for a refinement type. Write a converter that calls the constructor instead.
