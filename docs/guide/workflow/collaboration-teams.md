# Teams messages and approval cards

The Teams library has steps that post and change messages, and an approval gate that shows the
[approvals](authoring-guide.md#approvals) of a workflow as cards. It reaches Teams as a bot or through a webhook of a
channel.

The setup steps on this page were not tried against a real Teams tenant. See [what was not tried](#8-what-was-not-tried)
before you rely on them.

## 1. Packages

| Package | Gives | Register |
|---|---|---|
| `GoldBull.Workflow.Steps.Teams` | `ITeamsSteps`, `TeamsWorkflowApprovalGate`, the tester of the connection type `teamsbot` | `AddTeamsSteps`, `AddTeamsWorkflowApprovalGate` |
| `GoldBull.Connections` | [Connections](connections.md), which the steps and the gate need | `AddConnections` |

## 2. Choose a bot or a webhook

| | Bot | Webhook |
|---|---|---|
| What you set up | An Azure Bot and a Teams app | A workflow in the channel |
| Messages | Posts and changes them | Posts them |
| Approval card | Has Approve and Deny, and is replaced when the approval ends | Opens the approvals screen, and stays as posted |
| Calls into your deployment | Yes, for a button click | No |

One deployment can use both, for different approval groups.

## 3. Set up a bot

1. Create an Azure Bot of the single tenant type, with an app registration and a client secret. Use one bot for each
   organization you serve.
2. Keep Microsoft Teams as the only channel of the bot, and remove the others, Web Chat and Direct Line among them.
3. Set the messaging endpoint of the bot to [the address of your API](#the-messaging-endpoint).
4. Make a Teams app from the [manifest](#the-app-manifest) and add it to each team or group chat the bot posts to.
5. [Declare the connection](#declare-the-connections) and [find the conversation id](#find-the-conversation-id).

> [!IMPORTANT]
> Every channel of a bot reaches the same endpoint with a token of the same issuer. A channel such as Web Chat lets its
> client write the sender of an activity, so a person could approve under another name. The API refuses an activity
> that is not from Teams, and removing the other channels closes the way in altogether.

### The messaging endpoint

Teams sends a button click to one address for the whole bot: `{prefix}/chat/teams` of your
[Workflow REST API](rest-api-and-clients.md), where `{prefix}` is its route prefix, `/v1/api` by default. The API maps
the route with `MapWorkflowChatApprovalApi()`. It has to be reachable over HTTPS. Without that route a card is shown and
its buttons do nothing. [Approve from chat](collaboration-approvals.md) says how to turn the route on, who may decide
and why the `Authorization` header of this address must stay out of logs.

### The app manifest

Put this file, named `manifest.json`, in a zip archive with a colour icon of 192 by 192 pixels (`color.png`) and a
transparent outline icon of 32 by 32 pixels (`outline.png`). The files are at the top of the archive, not in a folder.

```json
{
  "$schema": "https://developer.microsoft.com/json-schemas/teams/v1.25/MicrosoftTeams.schema.json",
  "manifestVersion": "1.25",
  "version": "1.0.0",
  "id": "<a new GUID for the Teams app>",
  "developer": {
    "name": "Contoso",
    "websiteUrl": "https://www.contoso.com/",
    "privacyUrl": "https://www.contoso.com/privacy",
    "termsOfUseUrl": "https://www.contoso.com/terms"
  },
  "name": { "short": "Approvals", "full": "Workflow approvals" },
  "description": {
    "short": "Approve or deny workflow requests.",
    "full": "Posts workflow messages and approval requests, and takes the decision from the card."
  },
  "icons": { "color": "color.png", "outline": "outline.png" },
  "accentColor": "#FFFFFF",
  "bots": [
    { "botId": "<app id of the bot>", "scopes": [ "team", "groupChat" ] }
  ]
}
```

Upload the archive in Teams under **Apps**, **Manage your apps**, **Upload an app**. A Teams administrator decides
whether you may upload one.

### Find the conversation id

- For a channel, copy the link of the channel in Teams. It looks like
  `https://teams.microsoft.com/l/channel/19%3A...%40thread.tacv2/General?groupId=...`. The conversation id is the part
  after `/channel/`, percent decoded: `19:...@thread.tacv2`.
- For a group chat, or to check a channel, add the app and read the conversation id that the API writes to its log when
  the app is installed.

The bot can post only where the app is installed.

### Declare the connections

```csharp
builder.Services.AddConnections(builder.Configuration);
```

```json
{
  "Connections": {
    "bot": {
      "Type": "teamsbot",
      "BaseAddress": "https://smba.trafficmanager.net/teams/",
      "Auth": {
        "Kind": "OAuth2",
        "TokenUrl": "https://login.microsoftonline.com/<tenant id>/oauth2/v2.0/token",
        "ClientId": "<app id of the bot>",
        "ClientSecret": "secret:env:TEAMS_CLIENT_SECRET",
        "Scope": "https://api.botframework.com/.default"
      }
    },
    "releases": {
      "Type": "teamswebhook",
      "BaseAddress": "secret:env:TEAMS_WEBHOOK_URL"
    }
  }
}
```

Give the workers the connections for the steps and the gate. `bot` uses the global service address of the public cloud.

## 4. Set up a webhook

1. In the channel, use the Workflows app to create a workflow with the trigger **When a Teams webhook request is
   received** that posts the card it gets to the channel.
2. Let the trigger accept a call from anyone who has its address. The step sends no sign-in token.
3. Put the address of the trigger in the secret that the `releases` connection names.

The address is the only credential: whoever has it can post to the channel. A workflow belongs to the people who own it,
so add a second owner to keep it working when one of them leaves.

## 5. Which steps may use a connection

Both types are [guarded](connections.md#which-steps-may-use-a-connection): a step of another library gets such a
connection only when `AllowedSteps` names it. Without `AllowedSteps`, the Teams steps and the approval gate may use it.

With `AllowedSteps`, only the names it lists may, so list everything that uses the connection:

```json
"AllowedSteps": [ "Teams/PostMessage", "Teams/ApprovalGate", "Connections/Test" ]
```

- The approval gate calls under the name `Teams/ApprovalGate`.
- [Testing the connection](connections.md#3-test-a-connection) calls under `Connections/Test`, so a `teamsbot`
  connection can be tested only when `AllowedSteps` names it. The test gets a token. It does not show that the app is
  installed anywhere. A `teamswebhook` connection has no test.
- Steps registered under a service key are named `key/Teams/PostMessage` and so on. The gate keeps the name
  `Teams/ApprovalGate` under any key.

## 6. Post and change messages

```csharp
builder.Services.AddWorkflowWorker(worker => worker.AddTeamsSteps());
```

```csharp
ITeamsSteps teams = context.CreateClient<ITeamsSteps>();
TeamsPostMessageResultV1 posted = await teams.PostMessageV1Async(
    new TeamsPostMessageRequestV1("bot", "19:...@thread.tacv2", "Deploy started"));
await teams.UpdateMessageV1Async(
    new TeamsUpdateMessageRequestV1("bot", posted.ConversationId, posted.ActivityId, "Deploy finished"));
await teams.PostWebhookCardV1Async(
    new TeamsPostWebhookCardRequestV1("releases", Text: "Deploy finished"));
```

| Step | Request | Result |
|---|---|---|
| `Teams/PostMessage` | `Connection`, `ConversationId`, `Text`, `Card`, `ReplyToActivityId` | `ConversationId`, `ActivityId` |
| `Teams/UpdateMessage` | `Connection`, `ConversationId`, `ActivityId`, `Text`, `Card` | `ConversationId`, `ActivityId` |
| `Teams/PostWebhookCard` | `Connection`, `Card` or `Text` | `StatusCode` |

`Card` is an Adaptive Card. A bot message takes a text, a card or both, and a webhook takes exactly one of the two.
A change replaces the message.

- **Text** of a bot message is sent as plain text. A webhook shows `Text` as it is written, without markdown.
- **Failures.** A refusal fails the step, and the failure message holds the error code Teams sent.
- **Retries.** A request is sent again only when the service refuses it for its rate. A wait that the step cannot sit
  out fails the step, with the seconds in the failure property `retryAfterSeconds`, so the workflow can set a timer.
- **Repeated runs.** A step that runs again posts its message again.
- **Webhooks.** A successful step means that the address accepted the request, not that the workflow posted the card.

> [!WARNING]
> A `Card` is sent as you give it. It can hold Approve and Deny actions that name another approval than its text
> describes, so a reader could decide something they did not mean to. Never build a `Card` from data you do not trust.

## 7. Show approvals in Teams

Register the gate where approval gates run and hand it to `AddWorkflowApprovalGate`:

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.AddTeamsWorkflowApprovalGate(options =>
{
    options.TaskHub = "default";
    options.Routes["operations"] = new TeamsApprovalRoute { Connection = "bot", ConversationId = "19:...@thread.tacv2" };
    options.Routes["releases"] = new TeamsApprovalRoute { Connection = "releases" };
    options.ApprovalsScreenAddress = new Uri("https://workflows.example.com/");
});
builder.Services.AddWorkflowApprovalGate(services => services.GetRequiredService<TeamsWorkflowApprovalGate>());
```

| `TeamsWorkflowApprovalGateOptions` | Default | Meaning |
|---|---|---|
| `TaskHub` | none, required | The task hub of the approvals |
| `Routes` | empty | A route for each approval group. Group names compare ignoring case |
| `ApprovalsScreenAddress` | none | The base address of the approvals screen, required when a route is a webhook |

A route with a `ConversationId` posts as a bot through a `teamsbot` connection. A route without one posts through a
`teamswebhook` connection.

`ApprovalsScreenAddress` is the base address of your [approval inbox](../ui/workflow-screens.md#approval-inbox-opt-in).
It has to be an HTTPS address without query or fragment, or the host does not start. A webhook card opens
`hubs/{hub}/approvals/{approvalId}` below it, and the person signs in there.

To show approvals in more than one place, register each gate and give `AddWorkflowApprovalGate` one
`CompositeWorkflowApprovalGate` that holds them.

### What leaves your deployment

For a group with a route, the card sends Teams the description of the approval, its group and its expiry, with the task
hub and the approval id in its buttons or its link. When the approval ends, a bot card also gets the outcome, who
decided, when and the reason. Everyone who can read the conversation reads all of it. A description longer than 3,000
characters is cut. For a group without a route nothing is sent.

Text from a workflow or a person is shown as it is written: it formats nothing, links nothing and mentions nobody.

### What happens to a card

A bot card has the two buttons and a reason field, which a denial requires. When the approval is decided, times out or is
withdrawn, the gate replaces it with one that shows the outcome and has nothing to click. The buttons need a Teams client
that supports Adaptive Cards 1.4, and the card has no fallback for an older one.

A webhook card cannot be changed, so it keeps its link after the approval ends. The screen shows what became of the
approval.

The gate remembers where it posted a card in memory, unless you register an `IWorkflowChatMessageStore` of your own:

- With several workers, the worker that hears of the end is often not the one that posted the card. Most bot cards then
  stay open with live buttons.
- A restart does the same to the cards that were open.

A store of your own that survives a restart has to let a reservation without a message reference expire after a
bounded time, longer than a post can take, or a process that dies between reserving and posting keeps the card from
ever being posted.
- A click on such a card is answered with the current state of the approval and decides nothing twice.

Delivery to a gate is at least once. When Teams accepts a card and its answer is lost, the conversation gets a second one.
A card that is refused is posted again until it succeeds, so fix the route or add the app and the card appears. A bot
card that can no longer be changed, because the message is gone or the bot was removed, is given up with a warning in the
log.

## 8. What was not tried

No part of this page was run against a real Teams tenant. That covers the bot and channel setup, the manifest and its
upload, the two ways to find a conversation id, the workflow of the webhook, how the cards look, and a button click with
its answer. Whether Azure lets you remove the Web Chat channel of a bot was not checked either.

### The user of a click

Teams names the person who clicked in `from.aadObjectId`, and the API passes that value and the tenant of the activity to
your user mapper.

What was checked: the channel account section of the
[Bot Framework activity schema](https://github.com/microsoft/botframework-sdk/blob/main/specs/botframework-activity/botframework-activity.md),
version 3.1.12. It defines `aadObjectId` as an optional string, the object ID of the account in Microsoft Entra ID.

What it does not say: that the value equals the `oid` claim of a token for that person, which directory's object ID it is
for a guest, or that Teams always sends it.

What was not checked: no activity from a real tenant was compared with the object ID of its user, for a member or for a
guest.

> [!IMPORTANT]
> A mapper that treats the tenant id and `aadObjectId` as the `tid` and `oid` of a REST caller relies on an unconfirmed
> assumption. Before you use it, and above all before a rule compares two people such as the requester and the approver,
> compare the value your mapper receives with the object ID that Microsoft Entra ID shows for that person, for a member
> and for a guest.
