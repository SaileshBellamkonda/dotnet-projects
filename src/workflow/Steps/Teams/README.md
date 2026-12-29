# GoldBull.Workflow.Steps.Teams

Workflow steps that post to Microsoft Teams. The bot steps name a connection of type `teamsbot`, the webhook step one
of type `teamswebhook`.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Teams
```

## Usage

```csharp
using GoldBull.Workflow.Steps.Teams;

builder.Services.AddConnections(builder.Configuration);
builder.Services.AddWorkflowWorker(worker => worker.AddTeamsSteps());
```

The host also registers the connection services with `AddConnections`; it fails at start without them.

## Connections

A bot connection holds the service address of the bot and the client credentials of its app. A webhook connection holds
the address of the webhook, which is a secret, and nothing else:

```json
{
  "Connections": {
    "bot": {
      "Type": "teamsbot",
      "BaseAddress": "https://smba.trafficmanager.net/teams/",
      "Auth": {
        "Kind": "OAuth2",
        "TokenUrl": "https://login.microsoftonline.com/<tenant id>/oauth2/v2.0/token",
        "ClientId": "<app id>",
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

Without `AllowedSteps`, only the Teams steps may use a connection of these types. With it, only the names it lists may;
list `Connections/Test` there to test a bot connection.

## Steps

| Step | What it does |
|------|--------------|
| `Teams/PostMessage` | Posts a message or a card to a conversation as a bot. |
| `Teams/UpdateMessage` | Changes a message that the bot posted before. |
| `Teams/PostWebhookCard` | Posts a card or a text through a Workflows webhook. |

## Approval gate

`AddTeamsWorkflowApprovalGate` registers a gate that shows the approvals of routed groups as cards. A route with a
conversation is a bot: its card has Approve and Deny and is replaced when the approval ends. A route without one is a
webhook: its card opens the approvals screen and cannot be changed afterwards. Give the gate to
`AddWorkflowApprovalGate`, which runs it:

```csharp
builder.Services.AddTeamsWorkflowApprovalGate(options =>
{
    options.TaskHub = "default";
    options.Routes["operations"] = new TeamsApprovalRoute { Connection = "bot", ConversationId = "19:...@thread.tacv2" };
    options.Routes["releases"] = new TeamsApprovalRoute { Connection = "releases" };
    options.ApprovalsScreenAddress = new Uri("https://workflows.example.com/");
});
builder.Services.AddWorkflowApprovalGate(services => services.GetRequiredService<TeamsWorkflowApprovalGate>());
```

The description of a routed approval leaves the deployment. With `AllowedSteps` on a connection, name
`Teams/ApprovalGate`.

## Guide

[Teams messages and approval cards](https://saileshbellamkonda.github.io/dotnet-projects/workflow/collaboration-teams.html)
says how to set up the bot or the webhook, with the app manifest, and what an approval card sends to Teams.
