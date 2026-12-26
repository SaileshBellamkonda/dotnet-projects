# OpsRotaPlus

OpsRotaPlus is the data and notification layer of an on-call rota: users and groups, assignment groups with their shift
rosters, escalation matrices, automation rules, a PostgreSQL store for them, and adapters that alert people by email,
SMS, phone call, push, Slack, Teams or webhook.

It is not a running service. There is no REST API, no screens, no scheduler and no escalation engine: your application
decides who to alert and when, and uses these packages to look that up and to send it.

## Packages

[Getting started](../getting-started.md) says where the packages come from. Take them all at the same version.

| Package | What it is for |
|---|---|
| `GoldBull.OpsRotaPlus.Abstractions` | The records, their create and update requests, the data-operations contract and one notification contract per channel. No implementation. Namespace `GoldBull.OpsRotaPlus`. |
| `GoldBull.OpsRotaPlus.PostgreSQL` | `IOpsRotaPlusDataOperations` over PostgreSQL. Carries the schema scripts. Namespace `GoldBull.OpsRotaPlus.Store`. |
| `GoldBull.OpsRotaPlus.Workflow.Abstractions` | The [workflow step contracts](#workflow-step-contracts). Namespace `GoldBull.OpsRotaPlus.Workflow`. |
| `GoldBull.OpsRotaPlus.Workflow` | Reserved for the implementations of those contracts. It contains no types yet. |
| `GoldBull.OpsRotaPlus.Notifications.Smtp` | Email through an SMTP server. |
| `GoldBull.OpsRotaPlus.Notifications.Gmail` | Email from a Google Workspace mailbox through the Gmail API. |
| `GoldBull.OpsRotaPlus.Notifications.Outlook` | Email from a Microsoft 365 mailbox through Microsoft Graph. |
| `GoldBull.OpsRotaPlus.Notifications.Twilio` | SMS and phone calls through Twilio. |
| `GoldBull.OpsRotaPlus.Notifications.Vonage` | SMS and phone calls through Vonage. |
| `GoldBull.OpsRotaPlus.Notifications.Plivo` | SMS and phone calls through Plivo. |
| `GoldBull.OpsRotaPlus.Notifications.Sinch` | SMS and phone calls through Sinch. |
| `GoldBull.OpsRotaPlus.Notifications.Telnyx` | SMS and phone calls through Telnyx. |
| `GoldBull.OpsRotaPlus.Notifications.AzureNotificationHubs` | Push notifications through Azure Notification Hubs. |
| `GoldBull.OpsRotaPlus.Notifications.Slack` | Slack messages. |
| `GoldBull.OpsRotaPlus.Notifications.Teams` | Microsoft Teams messages through "Workflows" webhooks. |
| `GoldBull.OpsRotaPlus.Notifications.Webhook` | An HTTP POST of your own payload to any endpoint. |

All adapters are in the namespace `GoldBull.OpsRotaPlus.Notifications`.

## Setup

Run the [database script](#database), then register the store and the adapters you need. This example uses SMTP for
email and Twilio for SMS and calls:

```bash
dotnet add package GoldBull.OpsRotaPlus.PostgreSQL
dotnet add package GoldBull.OpsRotaPlus.Notifications.Smtp
dotnet add package GoldBull.OpsRotaPlus.Notifications.Twilio
```

```csharp
using System.Net;
using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Notifications;
using GoldBull.OpsRotaPlus.Store;
using Npgsql;

builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(builder.Configuration.GetConnectionString("OpsRotaPlus")!));
builder.Services.AddOpsRotaPlusPostgreSQL();

builder.Services.Configure<OpsRotaPlusSmtpOptions>(options =>
{
    options.Host = "smtp.example.com";
    options.FromAddress = "oncall@example.com";
    options.Credential = new NetworkCredential("oncall@example.com", builder.Configuration["Smtp:Password"]);
});
builder.Services.AddOpsRotaPlusSmtp();

builder.Services.Configure<OpsRotaPlusTwilioOptions>(options =>
{
    options.AccountSid = builder.Configuration["Twilio:AccountSid"];
    options.AuthToken = builder.Configuration["Twilio:AuthToken"];
    options.FromPhoneNumber = "+14155550100";
});
builder.Services.AddOpsRotaPlusTwilio();
```

`AddOpsRotaPlusPostgreSQL(serviceKey, npgsqlDataSourceServiceKey, configure)` has three optional arguments. `serviceKey`
registers the store as a keyed singleton, `npgsqlDataSourceServiceKey` makes it use a keyed `NpgsqlDataSource` instead of
the unkeyed one, and `configure` sets the `OpsRotaPlusPostgreSqlOptions` of that registration. The store also needs logging, which a generic or web host already registers.

A service then asks for the contracts, not the implementations:

```csharp
using GoldBull.OpsRotaPlus;

public sealed class OnCallAlerter(
    IOpsRotaPlusDataOperations data,
    IOpsRotaPlusEmailNotificationService email,
    IOpsRotaPlusSmsNotificationService sms)
{
    public async Task AlertCurrentShiftAsync(Guid assignmentGroupId, string message, CancellationToken cancellationToken)
    {
        foreach (ShiftRoster shift in await data.GetCurrentShiftsForGroupAsync(assignmentGroupId, cancellationToken))
        {
            if (await data.GetUserByIdAsync(shift.UserId, cancellationToken) is not { IsActive: true } user)
            {
                continue;
            }

            await email.SendEmailAsync(user.Email, "On-call alert", message, cancellationToken);

            if (user.Phone is { } phone)
            {
                await sms.SendSmsAsync(phone, message, cancellationToken);
            }
        }
    }
}
```

## Domain model

Every entity has a system `Id` (`Guid`) assigned by the database, `CreatedAt` and `UpdatedAt`.

| Record | Main members | Rules the database enforces |
|---|---|---|
| `User` | `UserId` (your external id), `FullName`, `Email`, `Phone`, `Metadata`, `IsActive` | `UserId` is at most 63 characters and unique among active users. `Email` is required. |
| `Group` | `Name`, `Description`, `Metadata`, `IsActive` | `Name` is unique, at most 255 characters. A group has members: any number of users. |
| `AssignmentGroup` | `GroupId` (external id), `GroupName`, `Description`, `Metadata`, `IsActive`, `LastRrIndex` | `GroupId` (at most 63 characters) and `GroupName` (at most 127) are unique. |
| `ShiftRoster` | `AssignmentGroupId`, `UserId`, `StartTime`, `EndTime`, `Priority` (higher is preferred), `IsVirtual`, `Metadata` | The end is after the start. Shifts of one user in one assignment group do not overlap. |
| `EscalationMatrix` | `AssignmentGroupId`, `Level`, `DelaySeconds`, `Action`, `TargetUserId`, `TargetGroupId`, `NotificationType`, `Conditions`, `IsActive` | See below. |
| `AutomationRule` | `Order`, `Conditions`, `Tool`, `ToolConfig`, `Description`, `Metadata`, `IsActive` | See below. |

`Group` and `AssignmentGroup` are different things: a `Group` is a set of users (the `core` schema, shared with other
GoldBull products), an `AssignmentGroup` is a queue that has a rota. A shift does not require the user to be a member of
any group.

`Metadata`, `Conditions` and `ToolConfig` are `JsonNode` values stored as `jsonb`. The packages do not evaluate
`Conditions` or wait for `DelaySeconds`: they are data for your own process. The alert store moves `LastRrIndex` when it
takes the next person on call.

An escalation matrix entry:

- names exactly one target: a user, a group or, with `TargetOnCall`, the person on call of the assignment group;
- with `Action` `Notify` needs a `NotificationType` (`Email`, `Sms`, `PhoneCall`, `PushNotification`, `Webhook`, `Slack`
  or `MicrosoftTeams`), and a group target is then a `Group`;
- with `Action` `Reassign` needs a group target, which is then an `AssignmentGroup`;
- has a `Level` and a `DelaySeconds` above zero, and no other active entry of the assignment group has its level.

The defaults of `EscalationMatrixCreateRequest` (level 1, 30 seconds, `Notify`) name no target and no notification type,
so set both.

An automation rule names a `Tool`, `Workflow` or `Ansible`. `ToolConfig` is a JSON object that holds `workflow_name` and
`workflow_version` for a workflow rule, and `job_template_id` for an Ansible rule. The default, an empty object, is
refused.

## Data operations

`IOpsRotaPlusDataOperations` covers each entity. Every method is asynchronous and takes a `CancellationToken`.

| Entity | Read | Write |
|---|---|---|
| User | `GetUserByIdAsync`, `GetUserByExternalIdAsync`, `GetUsersByIdsAsync`, `GetActiveUsersAsync`, `GetActiveUserIdsAsync` | `CreateUserAsync`, `UpdateUserAsync`, `DeactivateUserAsync`, `DeleteUserAsync` |
| Group | `GetGroupByIdAsync`, `GetGroupByNameAsync`, `GetActiveGroupsAsync`, `GetActiveGroupIdsAsync` | `CreateGroupAsync`, `UpdateGroupAsync`, `DeactivateGroupAsync`, `DeleteGroupAsync` |
| Membership | `IsUserInGroupAsync`, `GetActiveUsersInGroupAsync`, `GetActiveGroupsForUserAsync` | `AddUserToGroupAsync`, `RemoveUserFromGroupAsync` |
| Assignment group | `GetAssignmentGroupByIdAsync`, `GetAssignmentGroupByExternalIdAsync`, `GetAssignmentGroupByNameAsync`, `GetActiveAssignmentGroupsAsync` | `CreateAssignmentGroupAsync`, `UpdateAssignmentGroupAsync`, `DeactivateAssignmentGroupAsync`, `DeleteAssignmentGroupAsync` |
| Shift roster | `GetShiftRosterByIdAsync`, `GetShiftRostersByAssignmentGroupAsync`, `GetShiftRostersByUserAsync`, `GetCurrentShiftsForGroupAsync`, `GetFutureShiftsForGroupAsync` | `CreateShiftRosterAsync`, `UpdateShiftRosterAsync`, `DeleteShiftRosterAsync` |
| Escalation matrix | `GetEscalationMatrixByIdAsync`, `GetActiveEscalationMatricesAsync`, `GetEscalationMatricesByAssignmentGroupIdAsync`, `GetFirstLevelEscalationMatrixAsync`, `GetNextEscalationMatrixAsync` | `CreateEscalationMatrixAsync`, `UpdateEscalationMatrixAsync`, `DeactivateEscalationMatrixAsync`, `DeleteEscalationMatrixAsync` |
| Automation rule | `GetAutomationRuleByIdAsync`, `GetActiveAutomationRulesAsync`, `GetActiveAutomationRulesCachedAsync` | `CreateAutomationRuleAsync`, `UpdateAutomationRuleAsync`, `DeactivateAutomationRuleAsync`, `DeleteAutomationRuleAsync` |

- A create method returns the new `Id`. An update, deactivate or delete method returns `false` when no row matched.
  `AddUserToGroupAsync` returns `false` when the user is already a member.
- In an update request a `null` member keeps the stored value. To empty a nullable value set its `Clear...` flag, such
  as `ClearPhone`. Giving a value together with its flag throws `ArgumentException`.
- A lookup by id or name also returns inactive rows. The lists of "active" rows do not, and neither do
  `GetEscalationMatricesByAssignmentGroupIdAsync`, `GetFirstLevelEscalationMatrixAsync` and
  `GetNextEscalationMatrixAsync`.
- Shift windows overlap the range you ask for. Current shifts are those running now, future shifts those that start from
  now and before the date given. A `DateTime` of local kind is converted to UTC, and one of unspecified kind is taken as
  UTC.
- Deleting a user removes the group memberships but not the shifts or escalation entries that name the user. Deleting a
  group leaves the escalation entries that target it. An assignment group cannot be deleted while a shift, an
  escalation entry, an alert or an SLA target refers to it. Deactivate instead of deleting to keep history consistent.
- Database errors, such as a broken rule above, surface as Npgsql exceptions.
- `GetActiveAutomationRulesCachedAsync` caches the active rules for 30 minutes in the store instance. A rule created,
  updated, deactivated or deleted through the same instance clears the cache. Changes made by another process are seen
  only after the cache expires.

## Notification adapters

| Contract | Methods | Implemented by |
|---|---|---|
| `IOpsRotaPlusEmailNotificationService` | `SendEmailAsync(toEmail, subject, body)` | Smtp, Gmail, Outlook |
| `IOpsRotaPlusSmsNotificationService` | `SendSmsAsync(phoneNumber, message)` | Twilio, Vonage, Plivo, Sinch, Telnyx |
| `IOpsRotaPlusSmsStatusService` | `GetSmsStatusAsync(smsId)` | Twilio, Plivo, Sinch, Telnyx |
| `IOpsRotaPlusPhoneCallNotificationService` | `MakePhoneCallAsync(phoneNumber, message)`, `GetPhoneCallStatusAsync(callId)` | Twilio, Vonage, Plivo, Sinch, Telnyx |
| `IOpsRotaPlusPushNotificationService` | `SendPushNotificationAsync(recipientId, message)` | AzureNotificationHubs |
| `IOpsRotaPlusSlackNotificationService` | `SendSlackMessageAsync(channelId, message)` | Slack |
| `IOpsRotaPlusTeamsNotificationService` | `SendTeamsMessageAsync(teamsChannelId, message)` | Teams |
| `IOpsRotaPlusWebhookNotificationService` | `SendWebhookAsync(webhookUrl, payload)` | Webhook |

### Registration and options

Each method takes an optional `serviceKey`. With a key the services are registered as keyed services, and the options
are the named options of that key (`Configure<TOptions>("key", ...)`). Without a key, the first adapter registered for a
contract wins.

| Method | Options type | Required options | Other options |
|---|---|---|---|
| `AddOpsRotaPlusSmtp` | `OpsRotaPlusSmtpOptions` | `Host`, `FromAddress` | `Port` (587), `UseSsl` (`true`), `Credential` |
| `AddOpsRotaPlusGmail` | `OpsRotaPlusGmailOptions` | `ServiceAccountEmail`, `PrivateKey`, `SenderEmail` | none |
| `AddOpsRotaPlusOutlook` | `OpsRotaPlusOutlookOptions` | `TenantId`, `ClientId`, `ClientSecret`, `SenderUserPrincipalName` | none |
| `AddOpsRotaPlusTwilio` | `OpsRotaPlusTwilioOptions` | `AccountSid`, `AuthToken`, `FromPhoneNumber` | argument `twilioServiceKey` |
| `AddOpsRotaPlusVonage` | `OpsRotaPlusVonageOptions` | `ApiKey`, `ApiSecret`, `ApplicationId`, `ApplicationPrivateKey`, `FromPhoneNumber` | none |
| `AddOpsRotaPlusPlivo` | `OpsRotaPlusPlivoOptions` | `AuthId`, `AuthToken`, `FromPhoneNumber`, `AnswerUrl` | none |
| `AddOpsRotaPlusSinch` | `OpsRotaPlusSinchOptions` | `ProjectId`, `KeyId`, `KeySecret`, `ApplicationKey`, `ApplicationSecret`, `FromPhoneNumber` | none |
| `AddOpsRotaPlusTelnyx` | `OpsRotaPlusTelnyxOptions` | `ApiKey`, `ConnectionId`, `FromPhoneNumber`, `WebhookUrl` | none |
| `AddOpsRotaPlusAzureNotificationHubs` | `OpsRotaPlusAzureNotificationHubsOptions` | `ConnectionString`, `HubName` | none |
| `AddOpsRotaPlusSlack` | `OpsRotaPlusSlackOptions` | `BotToken` | none |
| `AddOpsRotaPlusTeams` | `OpsRotaPlusTeamsOptions` | `ChannelWebhookUrls` (channel name to webhook URL) | none |
| `AddOpsRotaPlusWebhook` | `OpsRotaPlusWebhookOptions` | none | `RequireHttps` (`true`), `AllowedHosts` (empty refuses every URL, `*` allows any host); argument `configure` |

Required options are validated when the host starts. `AddOpsRotaPlusTwilio` builds its client from `AccountSid` and
`AuthToken`. With `twilioServiceKey` it uses the `ITwilioRestClient` you registered under that key instead, and those two
options are not required.

The read-me of each package, which nuget.org shows, describes its vendor setup: permissions, scopes, callback endpoints
and an example.

### Results and errors

- `SendSmsAsync` and `MakePhoneCallAsync` return the vendor's id, or `null` when the vendor reports that it did not
  accept the message or call. `SendSlackMessageAsync` returns `false` when Slack answers `ok: false`.
- Other failures, including transport and authentication errors, throw.
- A successful result means that the provider accepted the request, not that a person received it.
- The adapters mask recipients in their log messages ([Compliance](../compliance/index.md)).

## Telemetry and health checks

The twelve notification adapters record every send on the meter and the activity source `GoldBull.OpsRotaPlus`
(`OpsRotaPlusTelemetry.METER_NAME` and `ACTIVITY_SOURCE_NAME`). Status queries are not measured. No OpenTelemetry package
comes with OpsRotaPlus; the host subscribes:

```csharp
builder.Services.AddOpenTelemetry()
    .WithMetrics(metrics => metrics.AddMeter(OpsRotaPlusTelemetry.METER_NAME))
    .WithTracing(tracing => tracing.AddSource(OpsRotaPlusTelemetry.ACTIVITY_SOURCE_NAME));
```

| Instrument | Type | Records |
|---|---|---|
| `opsrotaplus.notification.sent` | counter | sends the provider accepted |
| `opsrotaplus.notification.failures` | counter | sends that failed |
| `opsrotaplus.notification.duration` | histogram, ms | every send, whatever its outcome |

Each send is also a client span, `opsrotaplus.notification.send`, with the same tags. A failed send sets the span status to
error.

| Tag | On | Values |
|---|---|---|
| `opsrotaplus.channel` | all | `email`, `sms`, `phone_call`, `push`, `slack`, `teams`, `webhook` |
| `opsrotaplus.provider` | all | `smtp`, `gmail`, `outlook`, `twilio`, `plivo`, `sinch`, `telnyx`, `vonage`, `azure_notification_hubs`, `slack`, `teams`, `webhook` |
| `error.type` | failures | `timeout`, `cancelled`, `rejected`, `other` |

`rejected` means the provider refused the send without an exception, such as a `null` message id or `false` from Slack.
An exception message is recorded nowhere, because it can name the recipient.

The store has an opt-in health check, which `AddOpsRotaPlusPostgreSQL` does not add:

```csharp
builder.Services.AddHealthChecks().AddOpsRotaPlusHealthChecks("opsrotaplus-database");
```

What it reports: [Database setup](../database-setup.md#schema-health-checks).

## Workflow step contracts

`GoldBull.OpsRotaPlus.Workflow.Abstractions` declares the steps of an on-call process. They are plain C# interfaces with
no workflow engine attributes.

| Interface | Methods |
|---|---|
| `IOpsRotaPlusCoreSteps` | `GetApplicableAutomationRuleAsync(ticketData, lastProcessedRuleOrder)`, `GetNextAvailableResourceAsync(assignmentGroupId, startTime, endTime, excludeResourceIds)`, `GetApplicableEscalationMatrixIdAsync(assignmentGroupId, ticketData, lastProcessedLevel)` |
| `IOpsRotaPlusEmailNotificationSteps` | `SendEmailAsync(toEmail, subject, body)` |
| `IOpsRotaPlusSmsNotificationSteps` | `SendSmsAsync(userId, message)` |
| `IOpsRotaPlusSmsStatusSteps` | `GetSmsStatusAsync(smsId)` |
| `IOpsRotaPlusPhoneCallNotificationSteps` | `MakePhoneCallAsync(userId, message)`, `GetPhoneCallStatusAsync(callId)` |
| `IOpsRotaPlusPushNotificationSteps` | `SendPushNotificationAsync(recipientId, message)` |
| `IOpsRotaPlusSlackNotificationSteps` | `SendSlackMessageAsync(channelId, message)` |
| `IOpsRotaPlusTeamsNotificationSteps` | `SendTeamsMessageAsync(teamsChannelId, message)` |

**No package implements them yet.** `GoldBull.OpsRotaPlus.Workflow` has no types. Implement the interfaces in your own
code on top of the store and the notification services. An implementation is expected to observe the
`CancellationToken` that every method takes. The methods carry no `[Step]` attribute, so to run them on the
[Workflow engine](../workflow/index.md), declare steps of your own that call your implementation.

## Database

The store needs PostgreSQL 16 or later and the `core` scripts, then the `opsrotaplus` scripts, which the
`GoldBull.OpsRotaPlus.PostgreSQL` package carries. [Database setup](../database-setup.md) describes how to run them, the
[grants the application role needs](../database-setup.md#routine-privileges) and the
[data source](../database-setup.md#opsrotaplus-data-source).

`AddOpsRotaPlusPostgreSQL` also registers `IOpsRotaPlusAlertStore` for alerts and `IOpsRotaPlusSlaStore` for SLA targets.

**Upgrading.** Run
[`opsrotaplus/00002-alerts.pgsql`](../database-setup.md#opsrotaplus-script-00002-alerts-and-sla-targets) before or with
the package upgrade, then grant again: the store does not start on the older schema. During a rolling upgrade, an older
process reads an on-call level as having no target.

## Limits

- ⚠️ A host that sends webhooks must set `OpsRotaPlusWebhookOptions.AllowedHosts`: an empty list refuses every URL, and
  the entry `*` allows any host.
- ⚠️ The queries that list all active rows return at most `OpsRotaPlusPostgreSqlOptions.MaxActiveRows` rows (100,000 by
  default, at least 1) and throw `InvalidOperationException` beyond that. There is no paging.
- 🔒 A recipient, address, vendor message id or URL is never a tag of a metric or a span, so telemetry cannot show what
  happened to one message.
- There is no in-memory store and no store for another database.
- Numbers for SMS and calls must be `+` followed by 10 to 15 digits (E.164), otherwise a `FormatException` is thrown.
- ⚠️ Delivery status differs by vendor:
  - Vonage has no `IOpsRotaPlusSmsStatusService`, because it reports SMS delivery only through its webhook.
  - `GetPhoneCallStatusAsync` of Telnyx answers only `InProgress` or `Unknown`.
  - `MakePhoneCallAsync` of Plivo returns a request id, which is not guaranteed to work with
    `GetPhoneCallStatusAsync`.
- Phone calls through Plivo and Telnyx need a public endpoint of yours: Plivo asks it what to say, and Telnyx sends it
  the call events, on which it has to speak the message.
- Cancelling a Twilio, Vonage or Plivo operation may only stop the wait: the request can still reach the vendor.
- Push sends to a single tag. Tag expressions and whitespace are rejected.
- The `AzureNotificationHubs`, `Gmail`, `Plivo`, `Sinch`, `Telnyx`, `Twilio` and `Vonage` adapters are not marked as
  compatible with trimming or native AOT.
