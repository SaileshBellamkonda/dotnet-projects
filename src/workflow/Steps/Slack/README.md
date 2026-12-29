# GoldBull.Workflow.Steps.Slack

Workflow steps that post and update Slack messages and find Slack users. Every step names a connection of type `slack`.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Slack
```

## Usage

```csharp
using GoldBull.Workflow.Steps.Slack;

builder.Services.AddConnections(builder.Configuration);
builder.Services.AddWorkflowWorker(worker => worker.AddSlackSteps());
```

The host also registers the connection services with `AddConnections`; it fails at start without them.

## Connection

The connection holds the address of the Slack Web API and the bot token as a `secret:` reference:

```json
{
  "Connections": {
    "slack": {
      "Type": "slack",
      "BaseAddress": "https://slack.com/api/",
      "Auth": {
        "Kind": "Bearer",
        "Token": "secret:env:SLACK_BOT_TOKEN"
      }
    }
  }
}
```

Without `AllowedSteps`, only the Slack steps and the approval gate may use a connection of this type. With it, only the
names it lists may; list `Connections/Test` there to test the connection.

## Steps

| Step | What it does |
|------|--------------|
| `Slack/PostMessage` | Posts a message to a channel. |
| `Slack/UpdateMessage` | Changes a message that was posted before. |
| `Slack/FindUser` | Finds a user by e-mail address. |

## Approval gate

`AddSlackWorkflowApprovalGate` registers a gate that shows the approvals of routed groups as cards with Approve and Deny
and replaces a card when its approval ends. Give the gate to `AddWorkflowApprovalGate`, which runs it:

```csharp
builder.Services.AddSlackWorkflowApprovalGate(options =>
{
    options.TaskHub = "default";
    options.Connection = "slack";
    options.Routes["operations"] = "C0123456789";
});
builder.Services.AddWorkflowApprovalGate(services => services.GetRequiredService<SlackWorkflowApprovalGate>());
```

The description of a routed approval leaves the deployment. With `AllowedSteps` on the connection, name
`Slack/ApprovalGate`. The cards are followed in memory unless an `IWorkflowChatMessageStore` is registered, so after a
restart, or with several workers, a card can stay open; a click then answers with the current state.

## Behavior

- `&`, `<` and `>` in the text of a message are escaped, so it holds no mention and no labelled link. A posted text is not
  formatted; in an updated one `*bold*` and the like still apply, because `chat.update` cannot switch them off. Slack can
  still show a bare address as a link. A posted message gets no link or media preview. Blocks are sent as they are: do not
  put data you do not trust into them.
- A write is sent again only when Slack refuses it for its rate. A delay that the step cannot wait out fails the step with
  the failure property `retryAfterSeconds`.
- A repeated step run posts its message again.
- A secret of the connection that Slack sends back is written as `[redacted]`.

## Guide

[Slack messages and approval cards](https://saileshbellamkonda.github.io/dotnet-projects/workflow/collaboration-slack.html)
says how to create the Slack app, which scopes it needs and what an approval card sends to Slack.
