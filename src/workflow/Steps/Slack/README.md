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

Without `AllowedSteps`, only the Slack steps may use a connection of this type. With it, only the steps it names may.

## Steps

| Step | What it does |
|------|--------------|
| `Slack/PostMessage` | Posts a message to a channel. |
| `Slack/UpdateMessage` | Changes a message that was posted before. |
| `Slack/FindUser` | Finds a user by e-mail address. |
