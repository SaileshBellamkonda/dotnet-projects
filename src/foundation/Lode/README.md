# GoldBull.Lode

The core library of Lode, a text format for configuration and data with typed values, tagged values and comments. It
reads and writes documents, converts I-JSON to Lode and Lode data back to JSON, and binds documents to .NET types. The
library has no package dependencies and is compatible with trimming and native AOT.

The language is specified in the [Lode guide](https://saileshbellamkonda.github.io/dotnet-projects/lode/index.html).

## Install

```bash
dotnet add package GoldBull.Lode
```

## Use

```csharp
LodeReadResult result = new Utf8LodeReader("listen { port: 8080 }"u8).ReadDocument();
if (result.Document is null)
{
    // result.Diagnostics says what is wrong, with line and column.
}
```

A reader evaluates nothing and applies limits to its input. To bind documents to your own types with `LodeSerializer`,
add [GoldBull.Lode.Generators](https://www.nuget.org/packages/GoldBull.Lode.Generators). The other packages are
`GoldBull.Lode.Expressions` (the full profile), `GoldBull.Lode.Schema` (validation), `GoldBull.Lode.Http` and
`GoldBull.Lode.AspNetCore`.
