# OpsRotaPlus escalation

The escalation is a workflow, `OpsRotaPlus/Escalate` version `V1`, that runs on the [Workflow engine](../workflow/index.md).
Your application reports an alert. The workflow then notifies the levels of an assignment group one after another until
somebody acknowledges it, and afterwards watches the deadline of the alert. It comes with
`GoldBull.OpsRotaPlus.Workflow`.

**Nobody is paged at once.** Every level waits its own delay before it is notified, the first one included. The delay of
an escalation entry is 30 seconds unless you set another.

## What it is not

- There is no phone app. Nobody can acknowledge by answering a message or a call: your application takes
  the answer and calls the [alert service](#open-acknowledge-and-resolve). A REST API, acknowledge links and
  [screens](console.md) come with the [on-call service](service.md).
- There is no guarantee that a page arrives. Providers, networks and devices can lose it, and a provider that accepts a
  message has not said that a person saw it.
- A page can arrive twice. A send that was claimed but not confirmed is sent again.
- It is one more system that can be down. Watch it from outside, see [What to monitor](#what-to-monitor).

## Set up a host

You need the [`core` and `opsrotaplus` database scripts](../database-setup.md), those of the Workflow store, the
[grants](../database-setup.md#routine-privileges) for both, and a worker. This one stores alerts and runs in PostgreSQL,
pages by email and SMS and posts to a webhook:

```csharp
using System.Net;

using GoldBull.Connections;
using GoldBull.OpsRotaPlus;
using GoldBull.OpsRotaPlus.Notifications;
using GoldBull.OpsRotaPlus.Store;
using GoldBull.OpsRotaPlus.Workflow;
using GoldBull.Workflow;
using GoldBull.Workflow.Store;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);
IServiceCollection services = builder.Services;

services.AddSingleton(_ => NpgsqlDataSource.Create(builder.Configuration.GetConnectionString("OpsRotaPlus")!));
services.AddOpsRotaPlusPostgreSQL();

services.Configure<OpsRotaPlusSmtpOptions>(options =>
{
    options.Host = "smtp.example.com";
    options.FromAddress = "oncall@example.com";
    options.Credential = new NetworkCredential("oncall@example.com", builder.Configuration["Smtp:Password"]);
});
services.AddOpsRotaPlusSmtp();

services.Configure<OpsRotaPlusTwilioOptions>(options =>
{
    options.AccountSid = builder.Configuration["Twilio:AccountSid"];
    options.AuthToken = builder.Configuration["Twilio:AuthToken"];
    options.FromPhoneNumber = "+14155550100";
});
services.AddOpsRotaPlusTwilio();

// Only for the webhook channel.
services.AddConnections(builder.Configuration);

services.AddPostgreSqlWorkflowStore(options => options.HubName = "default");
services.AddWorkflowClient();
services.AddWorkflowWorker(worker => worker
    .AddOpsRotaPlusSteps(options =>
    {
        options.FallbackGroupId = builder.Configuration.GetValue<Guid>("OpsRotaPlus:FallbackGroupId");
        options.FallbackChannels.Add(NotificationType.Email);
        options.FallbackChannels.Add(NotificationType.PhoneCall);
        options.AllowedAutomationWorkflows.Add("Ops/RestartService");
    })
    .AddOpsRotaPlusEscalationWorkflow());
services.AddOpsRotaPlusAlertService();

await builder.Build().RunAsync();
```

- `AddOpsRotaPlusPostgreSQL` registers the data operations, the alert store and the SLA store. The escalation needs all
  three. With another store, register `IOpsRotaPlusDataOperations`, `IOpsRotaPlusAlertStore` and
  `IOpsRotaPlusSlaStore` yourself.
- Register a notification service for every channel your escalation entries use. `AddOpsRotaPlusTwilio` covers SMS,
  SMS status and phone calls.
- `AddOpsRotaPlusAlertService` can live in another process, such as your API. That process needs the alert store, the
  SLA store and a workflow client. It reads `MaxAlertDataBytes`, `DefaultSeverity`, `MaxRepeats`, `MaxReassignments` and
  `DeliveryCheckAfter` from its own options, so set them there: the worker does not.

> [!IMPORTANT]
> Every worker on the task hub must register the OpsRotaPlus steps and the escalation workflow, with the same
> notification services, connections and options. Any worker can pick up any step of any run. One that lacks a step or a
> channel cannot do that work, and a page can use up its attempts there.

`OpsRotaPlus/Escalate` `V1` does not change once it is released. A changed course comes as a new version, so runs that
are under way finish as they started.

### Options

The options are `OpsRotaPlusStepsOptions`. A value outside its range stops the host at start.

| Option | Default | What it sets |
|---|---|---|
| `FallbackGroupId` | none | The `Group.Id` notified when nobody acknowledged. |
| `FallbackChannels` | empty | Its channels. |
| `AllowNoFallbackGroup` | `false` | Start without the two above. |
| `MaxRepeats` | 3 | Repeats after the first pass over the levels, 0 to 10. |
| `MaxReassignments` | 5 | Hand-overs to another assignment group in one run. |
| `MaxRecipientsPerLevel` | 50 | People notified by one level. |
| `SendTimeout` | 30 seconds | One attempt to send. |
| `DeliveryCheckAfter` | 2 minutes | When an SMS or call is checked. |
| `DefaultSeverity` | `High` | Severity of an alert opened without one. |
| `MaxAlertDataBytes` | 64 KiB | Largest alert data the service accepts. |
| `AllowedAutomationWorkflows` | empty | Workflows that rules may start. |
| `SlaWarnPercent` | 75 | Warning point of a target that sets none, 1 to 99. |
| `SlaRecheckInterval` | 5 minutes | Longest time between two looks at a deadline. |
| `DeadlineSourceTimeout` | 10 seconds | One call of the deadline source. |
| `SlaSourceStaleAfter` | 1 hour | Silence of the source after which people are told. |

`EmailServiceKey`, `SmsServiceKey`, `PhoneCallServiceKey`, `PushServiceKey`, `SlackServiceKey`, `TeamsServiceKey` and
`WebhookServiceKey` name keyed registrations. Without a key the unkeyed service is used. `SlackChannels` is used by one
[send step](index.md#workflow-step-contracts), not by the escalation.

The host does not start when `FallbackGroupId` or `FallbackChannels` is missing, unless `AllowNoFallbackGroup` is set,
or when a fallback channel has no service. It does not check that the group exists or has anybody with an address.

## Levels, delays and conditions

The levels of an assignment group are its active [escalation entries](index.md#domain-model), in the order of `Level`.
Create them with the data operations:

```csharp
await data.CreateEscalationMatrixAsync(
    new EscalationMatrixCreateRequest
    {
        AssignmentGroupId = assignmentGroupId,
        Level = 1,
        DelaySeconds = 30,
        TargetOnCall = true,
        NotificationType = NotificationType.PhoneCall,
    },
    cancellationToken);
```

For each level the run waits `DelaySeconds`, then notifies it on its one channel. After the last level the whole list is
passed again, `MaxRepeats` more times, so four passes by default. Then the run waits the delay of the last level once
more and ends as described under [When nobody answers](#when-nobody-answers).

| Target | Who is notified |
|---|---|
| `TargetOnCall` | The person on call of the assignment group. |
| `TargetUserId` | That user, while active. |
| `TargetGroupId` with `Notify` | The group's channel, or its active members, see below. |
| `TargetGroupId` with `Reassign` | The levels of that assignment group take over. |

- **A group with a channel of its own gets one post and nobody else.** On Slack, Teams and webhooks, a group that has an
  address in its metadata is posted to once. Its members are notified one by one only when it has no such address. A
  post that fails does not fall back to the members.
- The person on call is taken in turn from the users on shift in the highest priority tier. An assignee who still
  qualifies keeps the alert. The escalation also assigns the person on call when it starts.
- At most `MaxRecipientsPerLevel` members are notified, those with the lowest ids.
- A `Reassign` entry ends the levels of the current group and continues with those of the target. A hand-over to a group
  already used, or beyond `MaxReassignments`, goes to the fallback group. The alert keeps its own assignment group, so
  its SLA targets do not change.

`Conditions` is a [JSON Logic](../json/index.md) rule over the alert data. An empty object, `null` and the stored default
`{"true": []}` match. A level is left out when its condition does not match. A condition that cannot be evaluated, such
as an object with two keys, makes the level apply and records `ConditionInvalid`. Conditions are read when a group's
levels are planned, so a changed entry can affect a run that has not reached that group.

A group with no level, or none whose condition matches, goes to the fallback group at once, and the run ends `NoPolicy`.

## Open, acknowledge and resolve

Use `IOpsRotaPlusAlertService`, not the alert store: the service starts and informs the runs.

```csharp
AlertOpenResult opened = await alerts.OpenAsync(
    new AlertOpenRequest
    {
        AssignmentGroupId = assignmentGroupId,
        DedupKey = "disk-full:db01",
        Severity = AlertSeverity.Critical,
        Data = new JsonObject { ["host"] = "db01", ["environment"] = "production" },
    },
    cancellationToken);

await alerts.AcknowledgeAsync(opened.Alert.Id, new AlertActor { UserId = userId, Name = "On call" }, cancellationToken);
await alerts.ResolveAsync(opened.Alert.Id, new AlertActor { Name = "Monitoring" }, cancellationToken);
```

| Method | Effect |
|---|---|
| `OpenAsync` | Opens an alert, or repeats the unresolved one with the same key. |
| `AcknowledgeAsync` | Stops the paging and starts watching the deadline. |
| `ResolveAsync` | Ends the alert. Its key then opens a new one. |
| `ReassignAsync` | Moves it to another group and pages that group from the start. |
| `LinkTicketAsync` | Sets the ticket reference. |
| `RefreshDeadlineAsync` | Has the deadline read again. |

The **dedup key** (1 to 512 characters) identifies the problem. While an alert with that key is unresolved, in any group,
a report opens no second one. It keeps its group and data, and a higher severity raises it. A repeat starts the
escalation again only when the alert is `unacknowledged`, or `open` with no running run.

Actions need no user in the database, but the `UserId` of the actor is what a deadline reminder is sent to. The service
does no authorization: decide in your application who may call which method.

## Where addresses come from

No address is passed to the workflow. A step looks it up from the id when it sends.

| Channel | User | Group |
|---|---|---|
| Email | `User.Email` | none |
| SMS, phone call | `User.Phone`, E.164 | none |
| Push | metadata `pushRecipientId` | none |
| Slack | metadata `slackChannelId` | metadata `slackChannelId` |
| Teams | metadata `teamsChannelKey` | metadata `teamsChannelKey` |
| Webhook | metadata `webhookConnection` | metadata `webhookConnection` |

The metadata values are strings. `teamsChannelKey` is a key of `OpsRotaPlusTeamsOptions.ChannelWebhookUrls`.
`webhookConnection` is the name of a [connection](../workflow/connections.md), never a URL. An inactive user or group has
no address. To keep addresses elsewhere, register your own `IOpsRotaPlusContactResolver` before `AddOpsRotaPlusSteps`
and `AddOpsRotaPlusEscalationWorkflow`.

> [!WARNING]
> A recipient with no address on the level's channel, or a channel with no registered service, is passed over. The alert
> history holds `NotificationFailed` with the level, the user or group id and the reason, and the run goes on. Check
> that the people on a rota have the addresses their levels need.

### Webhook connections

The escalation posts `{"alertId": ..., "subject": ..., "body": ...}` to the connection's `BaseAddress`. The connection
has the type `opsrotaplus-webhook`. Keep the address, which usually holds a token, in a
[secret](../workflow/connections.md#2-declare-a-connection):

```json
{
  "ConnectionSecrets": { "FileRoot": "/var/run/secrets/connections" },
  "Connections": {
    "ops-bridge": {
      "Type": "opsrotaplus-webhook",
      "BaseAddress": "secret:file:webhooks/ops-bridge",
      "AllowedSteps": [ "OpsRotaPlus/*" ]
    }
  }
}
```

The library guards this type: a step of another library gets the connection only when `AllowedSteps` names it. The
[rules of connections](../workflow/connections.md#5-what-protects-a-connection-and-what-does-not) apply, so a private
address needs `Network:AllowPrivate`. Any answer that is not a success counts as a failed send.
`OpsRotaPlusWebhookOptions` and the webhook adapter are not used here. No connection tester exists for this type, so
`Connections/Test` cannot test such a connection.

## When nobody answers

After the last level an alert that is still open is marked `unacknowledged`, and the fallback group is notified on each
of the `FallbackChannels`: one post where the group has an address for the channel, otherwise its active members one by
one. A post that fails does not fall back to the members. These sends get twelve attempts, about eight minutes of waits.
If nobody was reached, the history holds `FallbackUnreached`. A member or channel without an address or service is recorded as
`NotificationFailed` once the other sends succeed.

The run then ends `Unacknowledged` (or `NoPolicy`). The levels do not page the alert again until it is reported or
reassigned.

## When sends fail

- A send is limited by `SendTimeout` and tried three times. A final failure is recorded as `NotificationFailed`, and the
  other recipients and levels go on.
- After `DeliveryCheckAfter` an SMS or call of a level is checked once, where the provider can report a status. A failed
  one is recorded as `DeliveryFailed`. It does not send again.
- Steps that read and write the database are retried without a practical limit, at most five minutes apart. While the
  database is down, runs wait and nothing is paged.

## Alert data, messages and secrets

The alert data is stored as given. Put no secret in it. The default messages carry the severity and a name of the
problem in every channel, the ticket reference when there is one, and on email, Slack, Teams and webhooks the first
1,000 characters of the data. The name is the `alertname` label of the data (`labels.alertname`), else its `summary`
annotation (`annotations.summary`), cut to 120 characters, and the dedup key when the data has neither. Put no secret in
those two, the dedup key or the ticket reference either. To write other texts, register your own
`IOpsRotaPlusMessageComposer` before the two `AddOpsRotaPlus...` calls.

### What workflow history records

History is kept in the Workflow store and shown to whoever may read workflow instances. The escalation itself puts ids,
target and connection names there, not addresses or alert data. Text that your code writes can end up there.

The inputs of the send and lookup steps are `MaskedText` or `MaskedJson`: e-mail addresses and phone numbers become
`[email]` and `[phone]` before they are recorded. This changes what is used:

- a send step sends the masked text, not yours;
- the two lookup steps, `GetApplicableAutomationRule` and `GetApplicableEscalationMatrixId`, evaluate conditions against
  the masked data, so a condition that compares an address or a number does not match;
- an automation workflow receives its configured input masked.

The escalation's own messages are composed inside the step from the stored alert and are not masked.

> [!WARNING]
> Masking is a safety net with holes. Keep contact details and URLs out of host text.

It does not catch:

- digit runs without a `+` or separators, and national numbers not grouped as 3, 3 and 4 digits;
- names, URLs, IP addresses, identifiers and timestamps;
- an address written as `name at host` or with a quoted local part;
- numbers held as JSON numbers;
- a step called by name or from a workflow definition with a plain string or plain JSON;
- your own workflows' input, events, status and output;
- a host serializer that ignores `JsonConverterAttribute`.

Also recorded as given:

- what an automation workflow returns or throws. **It must not return or throw contact details, secrets or URLs**;
- the message of an exception from the alert store or the data operations, which fails a step;
- the message id a provider returns.

Failures of providers, connections, the contact resolver and the message composer are replaced by a text that holds the
channel, a type name or status and an id.

## Automations

When an escalation starts, every active [automation rule](index.md#domain-model) whose condition matches the alert data
is considered, whatever the group. The workflows run beside the levels and delay no page.

- Only a `Workflow` rule whose `workflow_name` is in `AllowedAutomationWorkflows` starts. `Ansible` rules are recorded
  as `AutomationUnsupported`, other names as `AutomationNotAllowed`.
- The workflow receives the object under `ToolConfig["workflow_input"]`, or `{}`. It does not receive the alert data.
  `workflow_version` names the version.
- A rule runs once for an alert, also when the alert is escalated again.
- A run stays open until its automation workflows end, so give them a time limit.

## SLA deadlines

A deadline matters after the acknowledgement: it tells the person who took the alert that time is running out, and pages
again when it has passed. An alert that is still open is paged by the levels and has no deadline handling.

Severity is `Critical`, `High`, `Medium` or `Low`. An SLA target says for one assignment group and severity how long an
alert may take:

```csharp
await slaTargets.CreateAsync(
    new SlaTargetCreateRequest
    {
        AssignmentGroupId = assignmentGroupId,
        Severity = AlertSeverity.Critical,
        ResolveMinutes = 60,
        WarnPercent = 75,
    },
    cancellationToken);
```

Nobody types a deadline for an alert. It is computed: the time your deadline source answers for the linked ticket, else
the opening time plus `ResolveMinutes` plus the time on hold. Without a target and without a ticket that a source can
read, an acknowledged alert stays quiet.

- **Warning.** At the warning point, a percentage of the time from opening to deadline, the acknowledger is reminded on
  the channels that reached them for this alert, else on those of the group's first level. Without an active user, or
  when they have no address, the fallback group is reminded.
- **Deadline passed.** The alert returns to `open` and is escalated again from the first level of its group. Each
  deadline value does this once.
- **Acknowledged after the deadline.** One reminder and no new escalation.
- **One reminder for each deadline value.** A person who acknowledges again after such a restart gets none when that
  deadline was already warned about.
- **On hold.** No reminder and no restart. A target's deadline moves by the held time. A ticket's deadline is used as
  your source gives it, so include the hold time there.

### Connect a ticket system

The library knows no ticket product. You connect yours in four steps:

1. Implement `IOpsRotaPlusAlertDeadlineSource` and register it on every worker.
2. Pass the ticket reference in `AlertOpenRequest.TicketReference`, or set it later with `LinkTicketAsync`.
3. Call `RefreshDeadlineAsync` when the ticket changes.
4. Call `ResolveAsync` when the ticket closes. A closed ticket does not resolve the alert by itself.

```csharp
public sealed class TicketDeadlines(ITicketClient tickets) : IOpsRotaPlusAlertDeadlineSource
{
    public async Task<AlertTicketDeadline?> GetAsync(string ticketReference, CancellationToken cancellationToken = default)
    {
        // ITicketClient is yours. Let a failed call throw.
        Ticket? ticket = await tickets.FindAsync(ticketReference, cancellationToken);
        return ticket is null
            ? null
            : new AlertTicketDeadline { ResolveBy = ticket.DueAtUtc, OnHold = ticket.IsWaiting };
    }
}

services.AddSingleton<IOpsRotaPlusAlertDeadlineSource, TicketDeadlines>();
```

Return `null` only when there is no such ticket, and throw when you cannot tell. The source is called again and again
from several processes, so it must only read. `AlertTicketDeadline.Severity` is not used.

A linked ticket can change a deadline, so give `LinkTicketAsync` only to people who may manage alerts. A change that
arrives just as a run ends can be missed; calling `RefreshDeadlineAsync` again repairs it.

### When the ticket source is down

A source that throws or exceeds `DeadlineSourceTimeout` never means "no deadline". The last known deadline and hold stay
in force, or the target's deadline when the source never answered. After `SlaSourceStaleAfter` without an answer a hold
ends at the last answer, and the acknowledger and the fallback group are told that the deadline cannot be read, once for
each plan of a run. When that notice goes out, the history holds `DeadlineSourceUnavailable`. Its error text is not
logged or recorded.

## What to monitor

A dead worker or database pages nobody and raises no page about it. **Have a check outside this system**, on other
infrastructure, that the worker and database are up, and ideally one that opens a test alert and expects it to arrive.

| Watch | Where |
|---|---|
| Worker and database up | `AddWorkflowWorkerHealthCheck`, `AddOpsRotaPlusHealthChecks` |
| Alerts open or `unacknowledged` beyond your policy time | `opsrotaplus.alerts` |
| Notifications still pending or failed | `opsrotaplus.notifications` with no `sent_at` |
| Fallback that reached nobody | event `fallback_unreached` |
| Silent deadline source | event `deadline_source_unavailable`, worker warnings |
| `NoPolicy` and `Unacknowledged` results | events `no_policy`, `unacknowledged` |
| Failed workflow instances | instances named `opsrotaplus-alert-<alert id>-<run>` |
| Provider errors | `opsrotaplus.notification.failures`, error logs |

Webhook posts go through connections, so the [OpsRotaPlus metrics](index.md#telemetry-and-health-checks) do not count
them. A recipient that could not be paged because of a missing address or service appears as `notification_failed`.

The application role can write `alert_events` but not read it, so run these with a role that can read:

```sql
-- Not acknowledged after 15 minutes
SELECT id, dedup_key, status, created_at
FROM opsrotaplus.alerts
WHERE status IN ('open', 'unacknowledged') AND created_at < now() - INTERVAL '15 minutes';

-- Claimed but not sent after 5 minutes
SELECT alert_id, purpose, channel, created_at
FROM opsrotaplus.notifications
WHERE sent_at IS NULL AND created_at < now() - INTERVAL '5 minutes';

-- Trouble in the last hour
SELECT alert_id, kind, detail, created_at
FROM opsrotaplus.alert_events
WHERE kind IN ('fallback_unreached', 'notification_failed', 'delivery_failed', 'no_policy', 'unacknowledged',
               'no_recipient', 'automation_failed', 'deadline_source_unavailable')
  AND created_at > now() - INTERVAL '1 hour';
```

A notification stays marked sent when its delivery check fails later, so read `delivery_failed` too.

## Limits

- One channel for each level. There is no per minute throttle: the dedup key and the caps above are what bound an alert
  storm and its cost.
- Alerts and their history are not removed by the library.
- An assignment group with alerts or SLA targets cannot be hard-deleted. Deactivate it.
