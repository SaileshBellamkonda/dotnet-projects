# Compliance and redaction

`Compliance.Abstractions` (`src/foundation/Compliance/Abstractions/`, namespace `GoldBull.Compliance`) classifies sensitive text
and masks it before it reaches a log, a metric tag or any other sink. It is built on `Microsoft.Extensions.Compliance`
(`DataClassification`, `Redactor`, `IRedactorProvider`) and replaces the hand-written masking classes the OpsRotaPlus
notification adapters used to carry.

- [1. Why a separate project](#1-why-a-separate-project)
- [2. The taxonomy](#2-the-taxonomy)
- [3. The redactors](#3-the-redactors)
- [4. Getting a redactor](#4-getting-a-redactor)
- [5. Redacting log arguments](#5-redacting-log-arguments)
- [6. Registering the redactors](#6-registering-the-redactors)
- [7. Rules](#7-rules)

## 1. Why a separate project

Everything the library needs (`Redactor`, `IRedactorProvider`, `IRedactionBuilder`, `DataClassificationAttribute`) lives in the one
package `Microsoft.Extensions.Compliance.Abstractions`, so the project declares exactly that `PackageReference` and no
`ProjectReference` (enforced by `ProductArchitectureRuleTests`). Redaction is not a logging concern: exception messages, metric
tags and HTTP traces need it too. And `Logging.Abstractions` stays free of compliance weight, because the generated log methods
use only Microsoft's types ([`logging.md`](logging.md), §10). Only a composition root adds `Microsoft.Extensions.Compliance.Redaction`,
which supplies `AddRedaction` and the built-in provider.

## 2. The taxonomy

`Taxonomy` names the kinds of sensitive text the solution masks. A classification says *what* a value is; the redactor
registered for it decides *how* it is protected.

| Classification | Attribute | Typical values |
|---|---|---|
| `Taxonomy.PhoneNumber` | `[PhoneNumberData]` | E.164 phone numbers |
| `Taxonomy.EmailAddress` | `[EmailAddressData]` | recipient email addresses |
| `Taxonomy.Identifier` | `[IdentifierData]` | chat channel, user and push-recipient ids, which can single out a person |
| `Taxonomy.WebhookUrl` | `[WebhookUrlData]` | webhook URLs, whose path or query carries a secret token |

The attributes derive from `DataClassificationAttribute`, apply to parameters, properties and fields, and carry a `Data` suffix
because `System.ComponentModel.DataAnnotations` (a global using in this repository) already has `EmailAddressAttribute` and
`PhoneAttribute`.

## 3. The redactors

| Redactor | Output | Example |
|---|---|---|
| `TailMaskRedactor` | `*` for every character but the last four; a value of four characters or fewer is masked entirely | `+14155550123` → `********0123` |
| `IdentifierMaskRedactor` | `*` for every character but a tail of a quarter of the length, at most four; a value of fewer than four characters is masked entirely | `C1234567890` → `*********90` |
| `EmailMaskRedactor` | the first character of the local part, `*` for the rest of it, the domain unchanged; a value with no `@`, or starting with `@`, is masked entirely | `jane.doe@example.com` → `j*******@example.com` |

The three masks produce output exactly as long as the input, count UTF-16 code units, and implement `GetRedactedLength` and the span-based
`Redact`, so they allocate nothing when called through spans. They reproduce the masks the adapters had, and the test vectors of
the old classes pin that.

## 4. Getting a redactor

- **`RedactorProvider.Default`** maps the taxonomy to the redactors above without dependency injection: phone numbers to the
  tail mask, identifiers to the identifier mask, email addresses to the email mask. A **webhook URL is erased** (`""`), because
  its path or query ends in the secret token and a visible tail would disclose it; so is a classification the provider does not
  know, and so is a set of several classifications.
- **`services.AddRedaction(builder => builder.AddRedactors())`** registers the same mapping in a container, so an
  application can swap it (for example to a keyed hash for production) without touching the code that logs the values. The
  fallback redactor for classifications outside the taxonomy stays the application's choice.

Components that redact take an `IRedactorProvider? redactorProvider = null` and fall back to `RedactorProvider.Default`,
so they mask correctly in a process that never configured redaction.

## 5. Redacting log arguments

Mark a parameter of a `[LocalizedLoggerMessage]` method with its classification attribute and the generator redacts it;
text outside such a method, an exception message for example, goes through `redactors.Redact(...)`. The rules and
examples are in [redacting classified parameters](logging.md#10-redacting-classified-parameters).

## 6. Registering the redactors

An application references the package (`dotnet add package GoldBull.Compliance.Abstractions`), which adds global usings
for `GoldBull.Compliance` and for the `Classification` and `Redaction` namespaces of `Microsoft.Extensions.Compliance`.

A project inside this repository opts in with `<UseCompliance>true</UseCompliance>` instead (the `UseLogging` / `UseOptions`
pattern; a family can set it once in its `Directory.Build.props`, as `src/opsrotaplus/Notifications` does). That adds the
`Compliance.Abstractions` `ProjectReference` and, through its `build/Project.props`, the same usings.

A host that builds its own container adds the Microsoft package and the line below once:

```csharp
services.AddRedaction(builder => builder.AddRedactors());
```

The notification adapters resolve an optional `IRedactorProvider` from the container and use `RedactorProvider.Default`
when none is registered.

## 7. Rules

Contributor material, moved to [docs/dev/compliance.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/compliance.md#7-rules).
