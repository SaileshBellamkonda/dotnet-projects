# Approve from chat

The [Workflow REST API](rest-api-and-clients.md) can take the Approve and Deny buttons of a card in Slack or Teams. A
click is verified, mapped to a user of your application and then judged like a call to the
[decision route](rest-api-and-clients-planes-and-authorization.md#approval-routes-opt-in). Nothing is decided from chat
until a host turns it on. The cards are posted by the approval gates of the [Slack](collaboration-slack.md) and
[Teams](collaboration-teams.md) libraries, whose pages describe how to set up the app.

## 1. Turn it on

The API host needs the [connection](connections.md) of the chat app, a user mapper and the routes:

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.AddSingleton<IWorkflowChatUserMapper, ChatUserMapper>();
builder.Services.AddWorkflowChatApprovals(new WorkflowChatApprovalOptions
{
    Slack = new WorkflowChatProviderOptions
    {
        Connection = "slack",
        AllowedTenants = { "T0123456789" },
        AllowedTaskHubs = { "default" },
    },
});

// After Build(), and after MapWorkflowApi.
app.MapWorkflowChatApprovalApi();
```

Call `AddWorkflowChatApprovals` beside `AddWorkflowApi`. Each task hub needs what the approval routes need: a store
that keeps approvals and the client that `AddWorkflowClient` registers. An `IWorkflowApprovalAuthorizer` says which
approval groups a user is in, and without one every user is in none.

| Service | Route | Verified by |
|---|---|---|
| `Slack` | `POST {prefix}/chat/slack` | The signature, with `SigningSecret` of the connection |
| `Teams` | `POST {prefix}/chat/teams` | The Bot Connector token, with `Auth:ClientId` of the connection as audience |

`{prefix}` is the route prefix of the API, `/v1/api` by default. The routes ask for no credential of the API, and
`DisableAuthorization` does not switch their checks off.

| `WorkflowChatProviderOptions` | Accepts |
|---|---|
| `Connection` | The name of a configured connection |
| `AllowedTenants` | Slack workspace ids or Microsoft Entra ID tenant ids, compared ignoring case |
| `AllowedTaskHubs` | Task hub names, compared with case |

There is no wildcard, and an empty list refuses every click. The host does not start without the connection services,
with neither `Slack` nor `Teams` set, or with a connection that is not configured.

With `Teams` set, the API adds a JWT bearer scheme for the Bot Connector, which answers on the Teams route only. ASP.NET
Core makes the only scheme of a host its default, so a host that relies on that for a scheme of its own has to name its
default. The API fetches the signing keys from `login.botframework.com` and needs to reach it.

## 2. Write the user mapper

`IWorkflowChatUserMapper` says which user of your application a chat user is. It gets the service, the tenant and the
user id that the verified request names, and the task hub. It returns a `ClaimsPrincipal`, or `null` for a user it does
not know.

> [!IMPORTANT]
> A mapper grants rights. Return the claims that a REST token of the person would carry, with the same subject as their
> sign-in. With another subject, a rule that compares two people sees two, and a requester could approve their own
> request.

The principal is judged as a REST caller is, so it needs:

| Claim | Why |
|---|---|
| An authenticated identity | An identity without an authentication type is refused |
| `sub`, or the claims of `ApproverIdClaimTypes` | Names the person who decided |
| `scope` or `scp` with `workflow.approvals.decide` | The decide policy asks for it, unless authorization is disabled |
| `workflow_hub` | Only where you restrict users to task hubs |
| The claims your authorizers read | Approval groups and, where set, workflow names |
| The claims of `RequiredUserClaimTypes` | Without them the person has no approver id |

```csharp
public sealed class ChatUserMapper(IChatLinks links) : IWorkflowChatUserMapper
{
    public async Task<ClaimsPrincipal?> MapAsync(
        WorkflowChatIdentity identity, string taskHub, CancellationToken cancellationToken = default)
    {
        // Your own table. Fill it while the person is signed in, so that the link is proven.
        LinkedUser? user = await links.FindAsync(identity, cancellationToken);
        if (user is null)
        {
            return null;
        }

        ClaimsIdentity claims = new(
        [
            new Claim("sub", user.Subject),
            new Claim("scope", "workflow.approvals.decide"),
            .. user.Groups.Select(group => new Claim("groups", group)),
        ], authenticationType: "chat");

        return new ClaimsPrincipal(claims);
    }
}
```

`AddWorkflowApprovalClaimAuthorizer("groups")` reads the `groups` claims of this example. Read the groups and rights at
the time of the click, so that a person who has lost them cannot decide. Register the mapper with any lifetime. An
exception fails the request and decides nothing.

The default approver id is `sub`. Some providers, Microsoft Entra ID among them, issue a different `sub` to each
application for the same person, so it cannot be worked out from a chat user id. Either keep a stored link to the
subject your own sign-in saw, as above, or
[name approvers by other claims](#4-name-approvers-by-claims).

## 3. What the person who clicks sees

A refused click leaves the approval pending.

| Case | Answer |
|---|---|
| Decided | The card is replaced: approved or denied from Slack or Teams |
| Already decided or closed | The card is replaced with what became of the approval |
| Expired | The card is replaced: the approval has expired |
| Deny without a reason | A request to write a reason and press Deny again |
| No mapper, `null`, not authenticated or no approver id | The chat account is not linked to a user |
| Hub, policy, group or workflow name refused | They cannot decide this approval |
| A failure on the way | Something went wrong, press the button again |

Teams replaces the card for the person who clicked; the approval gate replaces it for everyone. Slack answers that leave
the card as it is are visible to that person only. A click from a Teams tenant that is not allowed answers `401`, and
Teams shows an error of its own.

Each refusal of a user is logged as a warning with the service, tenant, user id, task hub and approval id, and counted
by `workflow.api.chat.decision.refused` of the meter `GoldBull.Workflow.Api`. The user id in that line is the one to
link.

## 4. Name approvers by claims

`WorkflowApi:Authentication` has two lists, both empty by default, that the default `IWorkflowApprovalUserResolver`
reads. A resolver of your own replaces both.

| Setting | Effect |
|---|---|
| `ApproverIdClaimTypes` | The approver id is these claims, joined with `/` in the listed order, instead of `sub` |
| `RequiredUserClaimTypes` | A caller lacking one of these claims, or holding it blank, has no approver id |

Each listed approver claim has to be there exactly once, its value may not hold `/`, and there is no fallback to `sub`.
Application tokens stay refused. The host does not start with a blank or repeated claim type, or with `oid` without
`tid`.

> [!WARNING]
> The claims together have to name one person, which the API cannot check. `tid` alone names a whole tenant: every
> person of it then has the same approver id, the record does not say who decided, and a comparison of two people treats
> them all as one.

Set them with Microsoft Entra ID when you take approvals from Teams, or when a rule of yours compares two people:

1. Set `ApproverIdClaimTypes` to `tid` and `oid`. Entra ID issues `oid` only when the `profile` scope is asked for.
2. Add the optional claim `idtyp` to your application registration, so that application tokens are refused.
3. Set `RequiredUserClaimTypes` to `scp`. Without `idtyp`, an application's own token otherwise counts as a person and
   could request or decide. Microsoft's claims reference says `scp` is only included for user tokens.
4. Let the mapper return `tid`, `oid` and `scp` too.

The check of `RequiredUserClaimTypes` is that the claim is there, not what it holds.

A Teams click names the person by `from.aadObjectId`. It is not confirmed that this equals the `oid` of their token:
see [what was checked about the user of a click](collaboration-teams.md#the-user-of-a-click). Keep a stored link and
compare the two for your tenant, members and guests, before you derive one from the other.

### When you change the claims

- Recorded decisions keep the old form and are not rewritten.
- Approvals that are still pending are recorded in the new form.
- A person recorded under the old form does not match themselves under the new one, so a rule that keeps a requester
  from approving can pass. Finish or terminate the runs that compare two people first.
- Change every API instance at the same time.
- The same resolver names who created and last edited a [schedule](schedules.md), so those records change too.

## 5. Protect the routes

**The token of Teams.** The Bot Connector signs a token, not the body of the request. Whoever holds a valid token can
send a click in the name of any user your mapper knows, until the token expires. Keep the `Authorization` header out of
every log: your request logging, a gateway or proxy, a tracing agent and the request inspector of a tunnel.
`UseHttpLogging` redacts it unless you list it in `RequestHeaders`.

**Refused requests.** The routes count refused requests per client address, under the settings of
`ApiKeyFailureThrottle`, and past the limit answer `429` instead of `401` or `403`. A request that verifies is never
throttled. Behind a reverse proxy or a tunnel, call `UseForwardedHeaders` with the trusted `KnownProxies` or
`KnownNetworks`, or every caller has the proxy's address and shares one count.

**Request rate.** The throttle does not limit how often a route is called. Put a rate limit in front of the routes. The
Slack route reads a body before it can check the signature, under a shared limit, so a flood of forged requests can make
it answer `503` to real clicks.

**The signing secret.** See [the Slack connection](collaboration-slack.md#3-declare-the-connection) for how to change it
without refusing clicks.

## 6. Cards that stay open

The gates remember where they posted a card in memory, unless you register an `IWorkflowChatMessageStore`. With several
workers, most cards then stay open with live buttons after the approval ends, and a restart does the same. A click on
such a card is answered with the current state of the approval and decides nothing twice.

## 7. Limits

Slack:

- An app installed for a whole organization cannot decide: its clicks name no workspace, and are refused. Install it in
  each workspace.
- On Enterprise Grid, Slack documents that the user's team id can be the id of the organization, which starts with `E`.
  `AllowedTenants` then needs it beside the workspace id, which lets in users of the whole organization who can click in
  that workspace. This was not tried on a Grid.
- The answer to a click goes to `hooks.slack.com` directly, without a proxy. Where outbound traffic needs one, the
  decision is taken, the person gets no answer and the log says it was not sent.

Teams:

- No part of it was run against a real tenant. See [what was not tried](collaboration-teams.md#8-what-was-not-tried).
