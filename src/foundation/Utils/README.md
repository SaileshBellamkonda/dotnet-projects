# GoldBull.Utils

Two small things many applications need: pulling valid email addresses out of free text, and showing times in a chosen
time zone, with a short zone name, through an injectable converter.

## Install

```bash
dotnet add package GoldBull.Utils
```

## Usage

```csharp
using GoldBull.Utils;
using Microsoft.Extensions.DependencyInjection;

IEnumerable<string> addresses = MailUtils.ExtractValidEmailAddresses("Ask Ann <ann@example.com> or bob@example.com.");

services.AddDateTimeConverters();

// later, from the service provider
IDateTimeConverter converter = provider.GetRequiredKeyedService<IDateTimeConverter>("India Standard Time");
string text = converter.Format(DateTimeOffset.UtcNow);   // ends in "IST"
```

`AddDateTimeConverters` registers one keyed `IDateTimeConverter` for each time zone of the machine, and an unkeyed one
for UTC. `Convert` changes a `DateTime` or `DateTimeOffset` to the zone; `Format` converts and adds the zone name. Both
overloads of `Format` take an optional format string, which is applied with the invariant culture.

`MailUtils.GetEmailAddressRegularExpression()` returns the expression that the extraction uses.

## What you also need

Nothing beyond this package.
