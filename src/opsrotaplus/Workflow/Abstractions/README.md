# GoldBull.OpsRotaPlus.Workflow.Abstractions

The step contracts of an on-call workflow: which automation rule applies to a ticket, who is available next, which
escalation level applies, how to notify on each channel, and the steps of the escalation and alert intake workflows.
`GoldBull.OpsRotaPlus.Workflow` implements them.

In the namespace `GoldBull.OpsRotaPlus.Workflow`:

- `IOpsRotaPlusCoreSteps`: rule, resource and escalation matrix selection.
- `IOpsRotaPlusEmailNotificationSteps`, `IOpsRotaPlusSmsNotificationSteps`, `IOpsRotaPlusPhoneCallNotificationSteps`,
  `IOpsRotaPlusPushNotificationSteps`, `IOpsRotaPlusSlackNotificationSteps`, `IOpsRotaPlusTeamsNotificationSteps`,
  `IOpsRotaPlusWebhookNotificationSteps`.
- `IOpsRotaPlusSmsStatusSteps`: the SMS status lookup, apart from the send steps, because not every SMS vendor can report
  a status.
- `IOpsRotaPlusEscalationSteps`: the steps of the escalation workflow.
- `IOpsRotaPlusIntakeSteps`: the steps of the alert intake workflow.

Every method is a `V1` step of the Workflow engine, named `OpsRotaPlus/` and the method name without `Async`, so this
package depends on `GoldBull.Workflow`.

A send step never takes an address, phone number or URL. It takes a user id, a group id, a target name or a connection
name and looks the rest up itself. A `false` or `null` answer means that nothing was sent. Host text is recorded in
workflow history, so keep contact details and URLs out of it.

`MaskedText` and `MaskedJson` hold host-written text and JSON with e-mail addresses and phone numbers replaced by
`[email]` and `[phone]`. A `string` or a `JsonNode` converts to them implicitly, so the value is masked before it is
recorded. Names, URLs and more are not masked; the guide lists the gaps.

## Install

```bash
dotnet add package GoldBull.OpsRotaPlus.Workflow.Abstractions
```

## Calling a step from a workflow

```csharp
IOpsRotaPlusSmsNotificationSteps sms = context.CreateClient<IOpsRotaPlusSmsNotificationSteps>();
string? messageId = await sms.SendSmsAsync(userId, "The nightly job failed.");
```

This package is not marked as compatible with trimming or native AOT.

## Documentation

- [Workflow step contracts](https://saileshbellamkonda.github.io/dotnet-projects/opsrotaplus/index.html#workflow-step-contracts)
- [What workflow history records](https://saileshbellamkonda.github.io/dotnet-projects/opsrotaplus/escalation.html#what-workflow-history-records)
