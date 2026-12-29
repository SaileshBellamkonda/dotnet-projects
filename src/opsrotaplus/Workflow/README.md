# GoldBull.OpsRotaPlus.Workflow

On-call escalation on the Workflow engine: report an alert, and the levels of an assignment group are notified one after
another until somebody acknowledges it. Nobody is paged at once: every level waits its delay, the first included. There
is no phone app and no guarantee that a page arrives.

The package holds:

- the steps of `GoldBull.OpsRotaPlus.Workflow.Abstractions`: rule, person and level selection, and notifications by
  email, SMS, phone call, push, Slack, Teams and webhook;
- the workflow `OpsRotaPlus/Escalate`, with a fallback group and SLA deadline reminders;
- `IOpsRotaPlusAlertService`, which opens, acknowledges and resolves alerts;
- the workflow `OpsRotaPlus/IntakeAlert`, which turns webhook deliveries of Alertmanager, Grafana or a JSON format into
  alerts, and opens an alert about a delivery it cannot apply;
- single use acknowledge links in e-mail, SMS and push pages.

## Install

```bash
dotnet add package GoldBull.OpsRotaPlus.Workflow
```

## Register

```csharp
services.AddWorkflowWorker(worker => worker
    .AddOpsRotaPlusSteps(options =>
    {
        options.FallbackGroupId = fallbackGroupId;
        options.FallbackChannels.Add(NotificationType.Email);
    })
    .AddOpsRotaPlusEscalationWorkflow());
services.AddOpsRotaPlusAlertService();
```

For the intake and the links, add to the same worker builder:

```csharp
    .AddOpsRotaPlusAlertIntake(options =>
    {
        // The assignment group whose levels are paged about a delivery that cannot be applied. Required unless
        // AllowNoFallbackGroup is set.
        options.FailureAssignmentGroupId = operationsGroupId;
        options.Sources["alertmanager"] = new AlertSourceOptions
        {
            Format = AlertFormat.Alertmanager,
            DefaultAssignmentGroup = assignmentGroupId,
        };
    })
    .AddOpsRotaPlusAcknowledgeLinks(options => options.PublicBaseAddress = new Uri("https://oncall.example"))
```

A delivery that cannot be applied opens one alert for each hook, reason and UTC day, with the dedup key
`intake:{hook}:{reason}:{yyyy-MM-dd}`.

The host also registers a store (`GoldBull.OpsRotaPlus.PostgreSQL`), a notification adapter for each channel, a Workflow
store and a workflow client. Every worker on the task hub needs the same registrations. The
[escalation guide](https://saileshbellamkonda.github.io/dotnet-projects/opsrotaplus/escalation.html) has a complete host.

This package is not marked as compatible with trimming or native AOT.

## Documentation

- [OpsRotaPlus escalation](https://saileshbellamkonda.github.io/dotnet-projects/opsrotaplus/escalation.html)
- [OpsRotaPlus guide](https://saileshbellamkonda.github.io/dotnet-projects/opsrotaplus/index.html)
