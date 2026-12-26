# GoldBull.OpsRotaPlus.Workflow.Abstractions

The step contracts of an on-call workflow: which automation rule applies to a ticket, who is available next, which
escalation level applies, and how to notify on each channel. Write your process against these interfaces and supply the
implementations yourself. No GoldBull package implements them yet.

In the namespace `GoldBull.OpsRotaPlus.Workflow`:

- `IOpsRotaPlusCoreSteps`: rule, resource and escalation matrix selection.
- `IOpsRotaPlusEmailNotificationSteps`, `IOpsRotaPlusSmsNotificationSteps`, `IOpsRotaPlusPhoneCallNotificationSteps`,
  `IOpsRotaPlusPushNotificationSteps`, `IOpsRotaPlusSlackNotificationSteps`, `IOpsRotaPlusTeamsNotificationSteps`,
  `IOpsRotaPlusWebhookNotificationSteps`.
- `IOpsRotaPlusSmsStatusSteps`: the SMS status lookup, apart from the send steps, because not every SMS vendor can report
  a status.

Every method is a `V1` step of the Workflow engine, named `OpsRotaPlus/` and the method name without `Async`, so
this package depends on `GoldBull.Workflow`.

A send step never takes an address, phone number or URL. It takes a user id, a group id, a target name or a connection
name and looks the rest up itself. Slack and Teams have one step for a user, one for a group and one for a named target.
A webhook step posts through a workflow connection of type `opsrotaplus-webhook`. A `false` or `null` answer means that
nothing was sent. Host text is recorded in workflow history, so keep contact details and URLs out of it.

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
    public async Task<string?> SendSmsAsync(Guid userId, MaskedText message, CancellationToken cancellationToken = default)
    {
        User? user = await data.GetUserByIdAsync(userId, cancellationToken);
        return user is { IsActive: true, Phone: { } phone }
            ? await sms.SendSmsAsync(phone, message.Value, cancellationToken)
            : null;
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
