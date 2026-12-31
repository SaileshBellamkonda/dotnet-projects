# GoldBull.Lode.Generators

A Roslyn source generator for [GoldBull.Lode](https://www.nuget.org/packages/GoldBull.Lode). It writes the serializer
metadata of your types at compile time, so that typed reading and writing needs no reflection.

```csharp
[LodeSerializable(typeof(Drawing))]
internal sealed partial class DrawingContext : LodeSerializerContext;

LodeDeserializeResult<Drawing> read = LodeSerializer.Deserialize<Drawing>(utf8, new DrawingContext());
```

## Registry file

The registries of a project are recorded in `LodeRegistry.lode` in the folder of the project file. The build fails
when that file differs from the registries. Build once with `-p:LodeUpdateRegistry=true` to write it, and commit it.

The package is in development.

The language is specified in the [Lode guide](https://saileshbellamkonda.github.io/dotnet-projects/lode/index.html).

## Install

```bash
dotnet add package GoldBull.Lode.Generators
```

It is a development dependency: reference it with `PrivateAssets="all"`, next to `GoldBull.Lode`.
