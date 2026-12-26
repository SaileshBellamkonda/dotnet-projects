# GoldBull.OpsRotaPlus.Workflow.Abstractions

The step contracts of an on-call workflow: which automation rule applies to a ticket, who is available next, which
escalation level applies, and how to notify on each channel. Write your process against these interfaces and supply the
implementations yourself. No GoldBull package implements them yet.

In the namespace `GoldBull.OpsRotaPlus.Workflow`:

- `IOpsRotaPlusCoreSteps`: rule, resource and escalation matrix selection.
- `IOpsRotaPlusEmailNotificationSteps`, `IOpsRotaPlusSmsNotificationSteps`, `IOpsRotaPlusPhoneCallNotificationSteps`,
  `IOpsRotaPlusPushNotificationSteps`, `IOpsRotaPlusSlackNotificationSteps`, `IOpsRotaPlusTeamsNotificationSteps`.
- `IOpsRotaPlusSmsStatusSteps`: the SMS status lookup, apart from the send steps, because not every SMS vendor can report
  a status.

The interfaces are plain C# and carry no workflow engine attributes.

`MaskedText` and `MaskedJson` hold host-written text and JSON with e-mail addresses and phone numbers replaced by
`[email]` and `[phone]`. A `string` or a `JsonNode` converts to them implicitly, so the value is masked before it is
recorded in workflow history. Their documentation lists what is not masked, which includes names and URLs.

## Install

```bash
dotnet add package GoldBull.OpsRotaPlus.Workflow.Abstractions
```

## Implementing a contract

```csharp
using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Workflow;

public sealed class SmsSteps(
    IOpsRotaPlusDataOperations data,
    IOpsRotaPlusSmsNotificationService sms,
    IOpsRotaPlusSmsStatusService smsStatus)
    : IOpsRotaPlusSmsNotificationSteps, IOpsRotaPlusSmsStatusSteps
{
    public async Task<string?> SendSmsAsync(Guid userId, string message, CancellationToken cancellationToken = default)
    {
        User? user = await data.GetUserByIdAsync(userId, cancellationToken);
        return user?.Phone is { } phone ? await sms.SendSmsAsync(phone, message, cancellationToken) : null;
    }

    public Task<SmsStatus> GetSmsStatusAsync(string smsId, CancellationToken cancellationToken = default)
        => smsStatus.GetSmsStatusAsync(smsId, cancellationToken);
}
```

## Works with

- `GoldBull.OpsRotaPlus.Abstractions`: the domain model and service contracts (installed with this package).
- `GoldBull.OpsRotaPlus.PostgreSQL` and the `GoldBull.OpsRotaPlus.Notifications.*` packages for your implementations.

## Documentation

[OpsRotaPlus guide](https://saileshbellamkonda.github.io/dotnet-projects/opsrotaplus/index.html)
