# GoldBull.Lode.Generators

A Roslyn source generator for [GoldBull.Lode](https://www.nuget.org/packages/GoldBull.Lode). It is meant to write the
serializer metadata of your types at compile time, so that typed reading and writing needs no reflection.

The package is in development. The generator does not produce any code yet.

The language is specified in the [Lode guide](https://saileshbellamkonda.github.io/dotnet-projects/lode/index.html).

## Install

```bash
dotnet add package GoldBull.Lode.Generators
```

It is a development dependency: reference it with `PrivateAssets="all"`, next to `GoldBull.Lode`.
