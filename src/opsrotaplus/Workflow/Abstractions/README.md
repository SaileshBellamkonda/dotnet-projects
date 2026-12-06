# GoldBull.OpsRotaPlus.Workflow.Abstractions

The step contracts of an on-call workflow: which automation rule applies to a ticket, who is available next, which
escalation level applies, and how to notify on each channel. Write your process against these interfaces and supply the
implementations yourself. No GoldBull package implements them yet.

In the namespace `GoldBull.OpsRotaPlus.Workflow`:

- `IOpsRotaPlusCoreSteps`: rule, resource and escalation matrix selection.
- `IOpsRotaPlusEmailNotificationSteps`, `IOpsRotaPlusSmsNotificationSteps`, `IOpsRotaPlusPhoneCallNotificationSteps`,
  `IOpsRotaPlusPushNotificationSteps`, `IOpsRotaPlusSlackNotificationSteps`, `IOpsRotaPlusTeamsNotificationSteps`.

The interfaces are plain C# and carry no workflow engine attributes.

## Install

```bash
dotnet add package GoldBull.OpsRotaPlus.Workflow.Abstractions
```

## Implementing a contract

```csharp
using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Workflow;

public sealed class SmsSteps(IOpsRotaPlusDataOperations data, IOpsRotaPlusSmsNotificationService sms)
    : IOpsRotaPlusSmsNotificationSteps
{
    public async Task<string?> SendSmsAsync(Guid userId, string message, CancellationToken cancellationToken = default)
    {
        User? user = await data.GetUserByIdAsync(userId, cancellationToken);
        return user?.Phone is { } phone ? await sms.SendSmsAsync(phone, message, cancellationToken) : null;
    }

    public Task<SmsStatus> GetSmsStatusAsync(string smsId, CancellationToken cancellationToken = default)
        => sms.GetSmsStatusAsync(smsId, cancellationToken);
}
```

## Works with

- `GoldBull.OpsRotaPlus.Abstractions`: the domain model and service contracts (installed with this package).
- `GoldBull.OpsRotaPlus.PostgreSQL` and the `GoldBull.OpsRotaPlus.Notifications.*` packages for your implementations.

## Documentation

[OpsRotaPlus guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/opsrotaplus.md)
