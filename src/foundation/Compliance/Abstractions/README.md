# GoldBull.Compliance.Abstractions

Marks sensitive text (phone numbers, email addresses, identifiers, webhook URLs) with a data classification and masks
it before it reaches a log, a metric tag or any other sink. It builds on `Microsoft.Extensions.Compliance`, so the same
classifications work with your own redactors.

## Install

```bash
dotnet add package GoldBull.Compliance.Abstractions
```

## Usage

Without dependency injection:

```csharp
using GoldBull.Compliance;
using Microsoft.Extensions.Compliance.Redaction;

string? masked = RedactorProvider.Default.Redact(Taxonomy.EmailAddress, "jane.doe@example.com");
// j*******@example.com
```

In a host, with the `Microsoft.Extensions.Compliance.Redaction` package added:

```csharp
services.AddRedaction(builder => builder.AddRedactors());
```

## What is masked how

| Classification | Attribute | Result |
|---|---|---|
| `Taxonomy.PhoneNumber` | `[PhoneNumberData]` | all but the last four characters |
| `Taxonomy.EmailAddress` | `[EmailAddressData]` | first character and domain kept |
| `Taxonomy.Identifier` | `[IdentifierData]` | all but a short tail (a quarter of the length, at most four) |
| `Taxonomy.WebhookUrl` | `[WebhookUrlData]` | erased |

`RedactorProvider.Default` also erases any classification it does not know. The redactors are `TailMaskRedactor`,
`IdentifierMaskRedactor` and `EmailMaskRedactor`.

## What you also need

`Microsoft.Extensions.Compliance.Abstractions` is installed with this package. To redact log arguments automatically,
add `GoldBull.Logging.Abstractions` and `GoldBull.CodeTools` and put the attribute on a parameter of a
`[LocalizedLoggerMessage]` method.

## Documentation

- [Compliance guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/compliance.md)
- [Logging guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/logging.md)
