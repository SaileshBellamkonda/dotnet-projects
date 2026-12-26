# GoldBull.OpsRotaPlus.Abstractions

The domain model and service contracts of OpsRotaPlus, for on-call rota software. Write your application against these
interfaces and choose the store and notification providers at startup.

It holds, in the namespace `GoldBull.OpsRotaPlus`:

- Records such as `User`, `Group`, `AssignmentGroup`, `ShiftRoster`, `EscalationMatrix` and `AutomationRule`, with
  their create and update requests.
- `IOpsRotaPlusDataOperations`: users, groups, memberships, rosters, escalation matrices and automation rules.
- One interface per notification channel, named `IOpsRotaPlus<Channel>NotificationService`, where the channel is
  `Email`, `Sms`, `PhoneCall`, `Push`, `Slack`, `Teams` or `Webhook`.
- `Alert` and its related records, `IOpsRotaPlusAlertStore`, `IOpsRotaPlusAlertService`,
  `IOpsRotaPlusContactResolver` and `IOpsRotaPlusMessageComposer`: alerts and their escalation.
- `SlaTarget`, `IOpsRotaPlusSlaStore` and `IOpsRotaPlusAlertDeadlineSource`: deadlines of alerts, from your ticket
  system or from a table per assignment group and severity.

## Install

```bash
dotnet add package GoldBull.OpsRotaPlus.Abstractions
```

## Usage

```csharp
using GoldBull.OpsRotaPlus;

public sealed class OnCallAlerter(
    IOpsRotaPlusDataOperations data,
    IOpsRotaPlusEmailNotificationService email)
{
    public async Task AlertCurrentShiftAsync(Guid assignmentGroupId, string message, CancellationToken cancellationToken)
    {
        foreach (ShiftRoster shift in await data.GetCurrentShiftsForGroupAsync(assignmentGroupId, cancellationToken))
        {
            if (await data.GetUserByIdAsync(shift.UserId, cancellationToken) is { } user)
            {
                await email.SendEmailAsync(user.Email, "On-call alert", message, cancellationToken);
            }
        }
    }
}
```

## Works with

This package has no implementations. Add:

- `GoldBull.OpsRotaPlus.PostgreSQL` for `IOpsRotaPlusDataOperations`.
- One or more `GoldBull.OpsRotaPlus.Notifications.*` packages: `Smtp`, `Gmail` or `Outlook` (email); `Twilio`,
  `Vonage`, `Plivo`, `Sinch` or `Telnyx` (SMS and phone); `AzureNotificationHubs` (push); `Slack`, `Teams`, `Webhook`.

## Documentation

[OpsRotaPlus guide](https://saileshbellamkonda.github.io/dotnet-projects/opsrotaplus/index.html)
