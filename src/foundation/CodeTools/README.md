# GoldBull.CodeTools

A source generator for log methods whose messages can be written in the language of the people who read them. It is
the culture-aware counterpart of `[LoggerMessage]`: translations come from `.resx` files and are compiled into your
assembly, values are formatted with the culture of the call, and classified parameters can be redacted.

## Install

Reference the generator together with `GoldBull.Logging.Abstractions`, at the same version. That package holds the
attribute and the runtime helpers the generated code calls.

```bash
dotnet add package GoldBull.CodeTools
dotnet add package GoldBull.Logging.Abstractions
```

`GoldBull.CodeTools` is a development dependency; keep `PrivateAssets="all"` on its `PackageReference`.

## Usage

```csharp
using GoldBull.Logging;
using Microsoft.Extensions.Logging;

public static partial class OrderLog
{
    [LocalizedLoggerMessage(LogLevel.Information, "Order {OrderId} shipped on {ShippedAt:d}.")]
    public static partial void OrderShipped(ILogger logger, int orderId, DateTimeOffset shippedAt);
}
```

To translate the message, add an embedded `Messages.de.resx` file with an entry named `OrderLog.OrderShipped`:

```xml
<data name="OrderLog.OrderShipped">
  <value>Bestellung {OrderId} wurde am {ShippedAt:d} versendet.</value>
</data>
```

The package hands your embedded `.resx` files to the generator. A translation must use the placeholder names of the
original message; the build reports mistakes as `GBLOG` diagnostics. Changing a text means rebuilding.

## What you also need

- A project that targets .NET 6 or later, built with the .NET 7 SDK or later, in C# 9 or later.
- `Microsoft.Extensions.Compliance.Abstractions` if you want parameters redacted (for example with the
  classifications in `GoldBull.Compliance.Abstractions`).

## Documentation

[Logging guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/logging.md): the attribute,
translations, cultures, redaction and every diagnostic.
