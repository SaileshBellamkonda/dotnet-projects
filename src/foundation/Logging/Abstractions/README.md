# GoldBull.Logging.Abstractions

The runtime half of localized logging, plus a few helpers for any `ILogger`. It holds the
`[LocalizedLoggerMessage]` attribute, the process-wide log culture, exception and audit helpers that accept a `null`
logger, and checks for event-id ranges.

## Install

```bash
dotnet add package GoldBull.Logging.Abstractions
```

The `[LocalizedLoggerMessage]` methods are implemented by a source generator in a separate package. Add it too if you
use the attribute:

```bash
dotnet add package GoldBull.CodeTools
```

## Usage

```csharp
using System.Globalization;
using GoldBull.Logging;

// Pin every log message to one culture, whatever the request or thread culture is.
LogCulture.Current = CultureInfo.GetCultureInfo("en-GB");

using (logger.AuditScope(new Dictionary<string, object> { ["User"] = userName }))
{
    try
    {
        Run();
    }
    catch (InvalidOperationException ex)
    {
        logger.LogException("Run failed", ex);
    }
}
```

- `AuditScope` begins a logging scope with `Audit = true` and your properties.
- `LogException` logs at `Error` level. Both do nothing when the logger is `null`.
- `LogCulture.Current` can also be set with the AppContext value `GoldBull.Logging.Culture`.
- `LogEventRange` and `LogEventRangeValidator` check, in a unit test, that your event ids are explicit, unique and
  inside the ranges you reserved.

The package adds `Microsoft.Extensions.Logging` and `GoldBull.Logging` as global usings.

## What you also need

Any `Microsoft.Extensions.Logging` provider. `Microsoft.Extensions.Logging.Abstractions` is installed with this
package.

## Documentation

[Logging guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/logging.md)
