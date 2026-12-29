# Slack messages and approval cards

The Slack library has steps that post and change messages and find users, and an approval gate that shows the
[approvals](authoring-guide.md#approvals) of a workflow as cards with Approve and Deny buttons.

## 1. Packages

| Package | Gives | Register |
|---|---|---|
| `GoldBull.Workflow.Steps.Slack` | `ISlackSteps`, `SlackWorkflowApprovalGate`, the tester of the connection type `slack` | `AddSlackSteps`, `AddSlackWorkflowApprovalGate` |
| `GoldBull.Connections` | [Connections](connections.md), which the steps and the gate need | `AddConnections` |

## 2. Create the Slack app

1. Create an app for your workspace in Slack's app settings.
2. Under **OAuth & Permissions**, add the bot token scopes you need and install the app.
3. Copy the **Bot User OAuth Token**. It is the token of the [connection](#3-declare-the-connection).
4. For approval cards, copy the **Signing Secret** under **Basic Information**, **App Credentials**.
5. For approval cards, turn on **Interactivity & Shortcuts** and set the
   [request URL](#the-interactivity-request-url).
6. Invite the app to each channel it posts to, unless `chat:write.public` covers it.

| Bot token scope | Needed for |
|---|---|
| `chat:write` | `Slack/PostMessage`, `Slack/UpdateMessage` and the approval gate |
| `chat:write.public` | Posting to a public channel without inviting the app |
| `users:read` and `users:read.email` | `Slack/FindUser` |

### The interactivity request URL

Slack sends a button click to one address for the whole app: `{prefix}/chat/slack` of your
[Workflow REST API](rest-api-and-clients.md), where `{prefix}` is its route prefix, `/v1/api` by default. The API maps
the route with `MapWorkflowChatApprovalApi()`. It has to be reachable from Slack over HTTPS, and it checks the signature
of every request against the signing secret. Without that route a card is shown and its buttons do nothing.
[Approve from chat](collaboration-approvals.md) says how to turn the route on and who may decide.

## 3. Declare the connection

```csharp
builder.Services.AddConnections(builder.Configuration);
```

```json
{
  "Connections": {
    "slack": {
      "Type": "slack",
      "BaseAddress": "https://slack.com/api/",
      "Auth": { "Kind": "Bearer", "Token": "secret:env:SLACK_BOT_TOKEN" },
      "SigningSecret": "secret:env:SLACK_SIGNING_SECRET"
    }
  }
}
```

Give the workers the connection for the steps and the gate. Give the API the connection too when it receives button
clicks, because it reads `SigningSecret` from it. While you change the secret, put the old value in
`PreviousSigningSecret`.

### Which steps may use it

The type `slack` is [guarded](connections.md#which-steps-may-use-a-connection): a step of another library gets such a
connection only when `AllowedSteps` names it. Without `AllowedSteps`, the Slack steps and the approval gate may use it.

With `AllowedSteps`, only the names it lists may, so list everything that uses the connection:

```json
"AllowedSteps": [ "Slack/PostMessage", "Slack/ApprovalGate", "Connections/Test" ]
```

- The approval gate calls under the name `Slack/ApprovalGate`.
- [Testing the connection](connections.md#3-test-a-connection) calls under `Connections/Test`, so a `slack` connection
  can be tested only when `AllowedSteps` names it. The test asks Slack who the token belongs to.
- Steps registered under a service key are named `key/Slack/PostMessage` and so on. The gate keeps the name
  `Slack/ApprovalGate` under any key.

## 4. Post, change and find

```csharp
builder.Services.AddWorkflowWorker(worker => worker.AddSlackSteps());
```

```csharp
ISlackSteps slack = context.CreateClient<ISlackSteps>();
SlackPostMessageResultV1 posted = await slack.PostMessageV1Async(
    new SlackPostMessageRequestV1("slack", "C0123456789", "Deploy started"));
await slack.UpdateMessageV1Async(
    new SlackUpdateMessageRequestV1("slack", posted.Channel, posted.Timestamp, "Deploy finished"));
```

| Step | Request | Result |
|---|---|---|
| `Slack/PostMessage` | `Connection`, `Channel`, `Text`, `Blocks`, `ThreadTimestamp` | `Channel`, `Timestamp` |
| `Slack/UpdateMessage` | `Connection`, `Channel`, `Timestamp`, `Text`, `Blocks` | `Channel`, `Timestamp` |
| `Slack/FindUser` | `Connection`, `Email` | `UserId`, `TeamId`, `Name`, `IsBot`, `IsDeleted` |

`Blocks` and `ThreadTimestamp` are optional. Change a message by the channel id and timestamp that posting it returned.
`Slack/FindUser` fails when no user has the address.

- **Text** is escaped (`&`, `<`, `>`), so data in it mentions nobody and makes no labelled link. A posted message is not
  formatted and gets no link or media preview. In a changed message `*bold*` and the like still apply. Slack can still
  show a bare address as a link.
- **Failures.** A refusal fails the step, and the failure message holds the error code Slack sent.
- **Retries.** A post or change is sent again only when Slack refuses it for its rate. A wait that the step cannot sit
  out fails the step, with the seconds in the failure property `retryAfterSeconds`, so the workflow can set a timer.
- **Repeated runs.** A step that runs again posts its message again.

> [!WARNING]
> `Blocks` are sent as you give them. They can hold Approve and Deny buttons that name another approval than their text
> describes, so a reader could decide something they did not mean to. Never build `Blocks` from data you do not trust.

## 5. Show approvals in Slack

Register the gate where approval gates run and hand it to `AddWorkflowApprovalGate`:

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.AddSlackWorkflowApprovalGate(options =>
{
    options.TaskHub = "default";
    options.Routes["operations"] = "C0123456789";
});
builder.Services.AddWorkflowApprovalGate(services => services.GetRequiredService<SlackWorkflowApprovalGate>());
```

| `SlackWorkflowApprovalGateOptions` | Default | Meaning |
|---|---|---|
| `TaskHub` | none, required | The task hub of the approvals |
| `Connection` | `slack` | The connection that posts the cards |
| `Routes` | empty | The channel id or name for each approval group. Group names compare ignoring case |

To show approvals in more than one place, register each gate and give `AddWorkflowApprovalGate` one
`CompositeWorkflowApprovalGate` that holds them.

### What leaves your deployment

For a group with a route, the card sends Slack the description of the approval, its group, its expiry, its id and the
task hub. When the approval ends, the card also gets the outcome, who decided, when and the reason. Everyone who can
read the channel reads all of it. A description longer than 3,000 characters is cut. For a group without a route
nothing is sent.

### What happens to a card

The card has the two buttons and a reason field. When the approval is decided, times out or is withdrawn, the gate
replaces it with one that shows the outcome and has nothing to click.

The gate remembers where it posted a card in memory, unless you register an `IWorkflowChatMessageStore` of your own:

- With several workers, the worker that hears of the end is often not the one that posted the card. Most cards then stay
  open with live buttons.
- A restart does the same to the cards that were open.

A store of your own that survives a restart has to let a reservation without a message reference expire after a
bounded time, longer than a post can take, or a process that dies between reserving and posting keeps the card from
ever being posted.
- A click on such a card is answered with the current state of the approval and decides nothing twice.

Delivery to a gate is at least once. When Slack accepts a card and its answer is lost, the channel gets a second one.
A refusal such as `not_in_channel` is retried until it succeeds, so fix the channel or the scope and the card appears.
