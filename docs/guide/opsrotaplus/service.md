# OpsRotaPlus on-call service

The on-call service is a runnable ASP.NET Core application. It takes alerts from monitoring systems, pages the people on
call with single use acknowledge links, serves an authorized REST API and the [screens](console.md) of the rota. You build and run it from the repository, from
`src/apps/OpsRotaPlus/Server`; it is not a package.

[Alert sources and API](alert-sources.md) shows how to connect a sender and how to call the API. The paging itself is the
[escalation workflow](escalation.md).

## What it is not

- There is no phone app. The [screens](console.md) are web pages.
- There is no guarantee that a page arrives. Providers, networks and devices can lose it, and a message that a provider
  accepted was not necessarily seen.
- It is not a status page.
- Nobody can answer by SMS or voice, and it takes no alerts by e-mail.
- It has no recurring rotations or swap requests, and no rights per team.
- It has no API keys, no SCIM, no reports and no maintenance windows.
- It connects to no ticket system. SLA deadlines come from [SLA targets](alert-sources.md#sla-targets).
- It ships no automation workflows.
- Nobody is paged at once: every [level](escalation.md#levels-delays-and-conditions) waits its delay.

It is one more system that can be down, and then nobody is paged. Read [What to monitor](#what-to-monitor) before you
rely on it.

## What you need

- PostgreSQL with the `core`, `workflow` and `opsrotaplus` scripts and the [grants](../database-setup.md#routine-privileges)
  for both stores ([Database setup](../database-setup.md)). The host does not start without reaching the database.
- An OpenID Connect issuer, over HTTPS, that issues JWT access tokens with the [scopes](#access) below.
- At least one [notification adapter](#notification-adapters).
- A public HTTPS address for the senders, the acknowledge links and the screens.
- For the screens, a client of the issuer for this service.

## Settings

Set these as for any ASP.NET Core application. `src/apps/OpsRotaPlus/Server/appsettings.Sample.json` shows a whole
configuration with invented values.

| Setting | Meaning |
|---|---|
| `ConnectionStrings:OpsRotaPlus` | The rota database. Required. |
| `ConnectionStrings:Workflow` | The workflow store. Defaults to the first. |
| `Authentication:Authority`, `Authentication:Audience` | The issuer (an `https` address) and the audience of its tokens. Both required; no setting turns authentication off. |
| `OpsRotaPlus:TaskHub` | The task hub of the workflows. Default `default`. |
| `OpsRotaPlus:Notifications` | One section for each [adapter](#notification-adapters). |
| `OpsRotaPlus:Escalation` | The [escalation options](escalation.md#options), with `FallbackGroupId` and `FallbackChannels`. |
| `OpsRotaPlus:Intake` | `FailureAssignmentGroupId` and the [sources](alert-sources.md#source-settings), one for each hook. |
| `OpsRotaPlus:AcknowledgeLinks` | `PublicBaseAddress` (required, `https`), `AcknowledgeLinkChannels`, `MaxSmsBodyLength` (480). |
| `OpsRotaPlus:Api` | `UserClaimType` (`sub`), `AcknowledgeRequestsPerAddressPerMinute` (30), `AcknowledgeRequestsPerMinute` (6000), `PublicBaseAddress` (`https`, for [calendar feeds](console.md#calendar-feeds); without it none can be created), `CalendarRequestsPerAddressPerMinute` (60), `CalendarRequestsPerMinute` (6000). |
| `OpsRotaPlus:Screens:Enabled` | Whether the service serves the [screens](#screens). `true` by default. |
| `Authentication:Mode`, `Authentication:Oidc`, `OpsRotaPlusApi` | The [sign-in of the screens](#screens). Required while they are on. |
| `OpsRotaPlus:WebhookRequestsPerAddressPerMinute` | Deliveries a minute from one address, 600 by default; above it `503`, so that senders retry. |
| `OpsRotaPlus:ForwardedHeaders` | `KnownProxies` and `KnownNetworks`, see [Behind a proxy](#behind-a-proxy). |
| `WorkflowApi:Webhooks` | The [hooks](alert-sources.md#hooks). At least one. |
| `WorkflowApi:RoutePrefix` | The prefix of the hook address, `/v1/api` by default. |

Of the `WorkflowApi` section the host reads only the hooks, the prefix and the throttle of refused deliveries. It maps no
other route of the workflow API.

A connection string may be written out or be a `secret:` reference. Hook secrets and the secrets of the adapters must be
[references](../workflow/connections.md), such as `secret:env:NAME`.

### Notification adapters

Each section under `OpsRotaPlus:Notifications` registers an [adapter](index.md#registration-and-options), under the option
names listed there.

| Section | Settings that must be `secret:` references |
|---|---|
| `Smtp` (also `Port`, `UseSsl`, `UserName`) | `Password` |
| `Gmail` | `PrivateKey` |
| `Outlook` | `ClientSecret` |
| `Twilio` | `AuthToken` |
| `Telnyx` | `ApiKey` |
| `Vonage` | `ApiSecret`, `ApplicationPrivateKey` |
| `Plivo` | `AuthToken` |
| `Sinch` | `KeySecret`, `ApplicationSecret` |
| `AzureNotificationHubs` | `ConnectionString` |
| `Slack` | `BotToken` |
| `Teams` | every entry of `ChannelWebhookUrls` |
| `Webhook` | none |

Configure at most one e-mail adapter and one SMS and voice adapter.

## Screens

The service serves the [screens](console.md) unless `OpsRotaPlus:Screens:Enabled` is `false`. **They are on by default**,
so a service that serves only the API has to switch them off, or the sign-in below has to be configured.

Register a client at your issuer for the authorization code flow with PKCE and refresh tokens, with
`https://<host>/signin-oidc` as its redirect address and `https://<host>/signout-callback-oidc` as its address after a
sign-out.

| Setting | Meaning |
|---|---|
| `Authentication:Mode` | `Oidc`. The other mode of the [UI shell](../ui/shell-sign-in-modules-and-theming.md#5-sign-in-and-api-calls), `Development`, gives the screens no token, so the API refuses them. |
| `Authentication:Oidc:Authority`, `Authentication:Oidc:ClientId` | The issuer and the client. |
| `Authentication:Oidc:ClientSecret` | A `secret:` reference. Leave it out for a client without a secret. |
| `OpsRotaPlusApi:BaseAddress` | The public `https` address of this service: the screens call its API with the user's token. |
| `OpsRotaPlusApi:Scopes` | What the sign-in asks for, separated by spaces: the [scopes](#access) you give out, and `offline_access` to keep a sign-in going. |

`Ui:RenderMode` must be `Server`, which it is by default.

The API accepts bearer tokens only. The sign-in cookie of the screens opens no route of it.

**What the screens offer** follows the scopes of the token response of the sign-in, or those asked for where the issuer
leaves them out. A scope named after its API, such as `api://rota/opsrotaplus.read`, counts as `opsrotaplus.read`. The
screens only decide what to show: the API checks every request.

**Sign-ins are kept in the memory of the service.** A restart signs everybody out, and with more than one instance your
proxy has to send a user to the same one every time.

### When the host does not start

Besides a missing required setting, the host refuses to start when:

- a secret is written out, cannot be read, or is too short for its hook (32 characters for a `Bearer` or `Basic` token,
  16 for a signing secret);
- there is no adapter, an adapter section is unknown, or two adapters serve e-mail or SMS;
- a fallback channel has no adapter;
- there is no hook, a hook does not start the intake, has no source of its name, or sets `Input` or `Filter`;
- a hook needs a [deduplication window](alert-sources.md#the-deduplication-window) and has none;
- a hook sets `AllowInsecureTransport` outside the `Development` environment;
- the screens are on and the sign-in or `OpsRotaPlusApi:BaseAddress` is missing, or `Ui:RenderMode` is not `Server`;
- an option is invalid, such as a source with neither a default group nor a rule;
- the `opsrotaplus` or `workflow` schema is older than the store needs. The message names the schema and the version.

## First start

The group ids are assigned by the database, and you create the groups through the running API.

1. Start the host with any non-empty ids for `FallbackGroupId`, `FailureAssignmentGroupId` and the default groups of the
   sources. `/health` reports unhealthy until the first two are right.
2. Create [users](alert-sources.md#calling-the-api), a group for the fallback, the assignment groups, their shifts and
   their escalation levels.
3. Put the real ids into the settings and restart.
4. Send a test alert and acknowledge it.

`FallbackGroupId` is a group of users. `FailureAssignmentGroupId` is an assignment group.

## The fallback group and failure alerts

The fallback group is notified on the `FallbackChannels` when [nobody answers](escalation.md#when-nobody-answers), when a
group has no matching level, and when an [SLA deadline](escalation.md#sla-deadlines) notice has nobody else to go to.

A sender gets its answer before the service reads the delivery, and may never send again. So a delivery that cannot be
applied opens an alert of severity `High` in the assignment group `Intake:FailureAssignmentGroupId`. **Give that group a
level that pages somebody.** Without levels its failure alerts go to the fallback group.

| Reason | Cause |
|---|---|
| `unreadable` | The body is not what the format of the source expects. |
| `unconfigured` | The hook has no source settings. |
| `unroutable` | No rule and no default group gives an assignment group, or the group does not exist. |
| `failed` | Anything else, after retries of about eight minutes. |

- The alert data holds the hook name and the reason, never the body, a header or an error text.
- Its dedup key is `intake:{hook}:{reason}:{yyyy-MM-dd}`, with the UTC day, so a failure that goes on pages again the
  next day. **Resolve it once handled.** After it was acknowledged, a further failure of the same day does not page.
- A group that does not exist pages the failure alert at once, after the other alerts of the delivery were applied. An
  inactive group still gets the alert.
- The workflow run then fails and is kept, so a [redelivery](alert-sources.md#recovery) can try again.
- A wrong `FailureAssignmentGroupId` does not stop the start. It shows only as an unhealthy `/health`, and failure reports
  are retried until it is corrected.

## Access

Each route of the API needs a token of the issuer with a scope, in the `scope` or `scp` claim:

| Scope | Allows |
|---|---|
| `opsrotaplus.read` | reading users, groups, assignment groups, shifts, levels, SLA targets, on-call, alerts and the OpenAPI document |
| `opsrotaplus.respond` | opening, acknowledging, resolving and reassigning alerts, refreshing a deadline |
| `opsrotaplus.manage` | changing groups, assignment groups, shifts, escalation levels and SLA targets, linking a ticket |
| `opsrotaplus.admin` | changing users; everything about automation rules, reading them included |

A scope gives only its own rows, so most callers need `read` as well. A signed in account without the scope of a route
gets 403.

**There is one set of rights for all teams.** Whoever may manage may change every group's schedules, levels and SLA
targets. Whoever may respond may close any alert.

The claim `UserClaimType` (`sub` by default) must hold the `UserId` of the caller. It names the caller in the audit
columns and in alert changes. A change by a token without it is refused. Writes of the intake name the database login.

## Acknowledge links

A page to one person by e-mail, SMS or push carries a link. `AcknowledgeLinkChannels` adds other channels to these. A
page to a shared channel is composed for no user, so it carries no link: anyone in the channel could have acknowledged as
somebody else. A voice call carries no link.

- A link works once, for 24 hours. Opening it shows a confirmation and changes nothing, because mail and chat scanners
  follow links. Pressing the button acknowledges as the user the link was made for.
- When the alert is already acknowledged, the page says so and when, without a name.
- An unknown or expired link, a used link of an alert that is not acknowledged, a resolved alert and a missing or
  inactive user all answer the same 404.
- **Unused links of other recipients keep working until they expire**, also after a reassign or a reopen.
- The link routes need no sign-in. They allow 30 requests a minute for each address (an IPv6 /64 counts as one) and 6000
  in total.

### The token is in the path

The link holds its token in the URL path. The host writes no request log, holds the `Microsoft.AspNetCore` log categories
at `Warning` or higher whatever your settings say, and replaces the path in the tags of the request activity. That does
not cover:

- access logs of a proxy, load balancer or firewall: leave the paths `/opsrotaplus/v1/ack/` and
  [`/opsrotaplus/v1/calendar/`](#the-feed-address-is-a-secret) out of them;
- the `Microsoft-AspNetCore-Hosting` event source;
- an exporter of your own that reads the path before the application's middleware runs.

## The feed address is a secret

A [calendar feed](console.md#calendar-feeds) is fetched without a sign-in, with its token in the path of
`/opsrotaplus/v1/calendar/{token}.ics`. The service keeps only a hash of the token and keeps the path out of its logs and
request traces. A proxy, load balancer or firewall in front of it does not: **leave that path out of their access logs**,
as for the acknowledge link. A feed route allows 60 requests a minute for each address and 6000 in total.

A feed has no expiry date. Its creator or a manager [revokes](console.md#calendar-feeds) it, on the Calendar feeds screen
or with `DELETE /opsrotaplus/v1/calendar-feeds/{id}`. It stops by itself only when its creator, or the person it is
about, is switched off. **It keeps working after its creator loses their rights**, so revoke a person's feeds when you
take their rights away.

## Behind a proxy

- Set `OpsRotaPlus:ForwardedHeaders` to your proxy's address or network. Without it all senders and all people share the
  proxy's address and its limits, and a `Bearer` or `Basic` hook behind a proxy that ends TLS refuses deliveries.
- Only what you name is trusted, loopback included. For a proxy on the same machine, name the address it connects from,
  `127.0.0.1` or `::1`.
- One hop is read. With two proxies in a row, everybody behind the outer one shares one address.
- For the screens, keep the `Host` header of the request and set `X-Forwarded-Proto`: the sign-in builds its redirect
  address from them. `X-Forwarded-Host` is not read.
- **Restrict `/health`.** It needs no sign-in, has no rate limit and queries the database on each call.

## What to monitor

A dead service or database pages nobody and raises no page about it. **Have a check outside this system**, on other
infrastructure, that sends a test delivery to a hook and expects the page to arrive. `/health` alone does not show that
runs are being worked or that a message is delivered. Keep your old paging route until the service has proved itself.

| Watch | Where |
|---|---|
| The service is alive | the outside check |
| Both schemas, the fallback group and the failure group | `/health` |
| Deliveries that were not applied | alerts with a key that starts with `intake:`, failed `OpsRotaPlus/IntakeAlert` runs |
| Deliveries that were refused | `401`, `413`, `422` and `500` answers, at your proxy or at the sender |
| Alerts open or `unacknowledged` too long | [the queries](escalation.md#what-to-monitor) |
| Notifications pending or failed, provider errors | the same, and the error logs |

The host writes no request log and exports no metrics or traces.

Completed workflow runs are removed after 14 days. Failed runs stay until you remove them, with a Workflow client of your
own against the same store.

**Expired acknowledge tokens are never removed**, so the table `opsrotaplus.ack_tokens` grows with every page. Alerts and
their history are not removed either.

## Database and upgrade

The service needs `opsrotaplus` version 4. Before or with an upgrade, run the
[scripts](../database-setup.md#upgrading) above the version your database reports and grant again;
`opsrotaplus/00003-acknowledge.pgsql` and `opsrotaplus/00004-console.pgsql` add
tables that have no earlier [grant](../database-setup.md#routine-privileges).

The screens are on by default. An upgrade from a version without them has to configure their [sign-in](#screens) or set
`OpsRotaPlus:Screens:Enabled` to `false`, or the service does not start.

## Known limits

- A delivery whose JSON text holds half a surrogate pair, such as a message cut in the middle of an emoji and written as
  an escape, is answered `500`. No run starts and nobody is paged, and a retry fails the same way. Watch for `500`.
- A body above the limit of its hook is refused with `413`. Senders do not send it again, so the alert is lost
  ([body size](alert-sources.md#body-size-and-max_alerts)).
- While the database is down, deliveries are refused and nothing is paged. A sender that does not retry loses them.
- Signed deliveries that are not verified yet share a fixed memory budget
  ([Workflow webhooks](../workflow/webhooks.md#refused-and-unverified-deliveries)). Many slow large requests can make real
  ones answer `503`, so limit concurrent requests at your proxy.

## Use the libraries in your own host

To host the service yourself, for example to add a deadline source or automation workflows, take the packages and
register on one worker:

```csharp
services.AddWorkflowWorker(worker => worker
    .AddOpsRotaPlusSteps(options => configuration.GetSection("OpsRotaPlus:Escalation").Bind(options))
    .AddOpsRotaPlusEscalationWorkflow()
    .AddOpsRotaPlusAlertIntake(options => configuration.GetSection("OpsRotaPlus:Intake").Bind(options))
    .AddOpsRotaPlusAcknowledgeLinks(options => configuration.GetSection("OpsRotaPlus:AcknowledgeLinks").Bind(options)));
```

`AddOpsRotaPlusAcknowledgeLinks` replaces the message composer that is registered, so a host with a composer of its own
does not call it. For the API, call `AddOpsRotaPlusApi` and `MapOpsRotaPlusApi` from `GoldBull.OpsRotaPlus.Api`, and keep
the token of the link path out of your logs yourself.
