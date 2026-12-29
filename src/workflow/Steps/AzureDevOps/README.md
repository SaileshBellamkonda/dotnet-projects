# GoldBull.Workflow.Steps.AzureDevOps

Workflow steps that work with Azure DevOps work items, pull requests, files and pipelines. Every step names a connection
of type `azuredevops`.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.AzureDevOps
```

## Usage

```csharp
using GoldBull.Workflow.Steps.AzureDevOps;

builder.Services.AddConnections(builder.Configuration);
builder.Services.AddWorkflowWorker(worker => worker.AddAzureDevOpsSteps());
```

The host also registers the connection services with `AddConnections`; it fails at start without them.

## Connection

The connection holds the address of the organization and a credential. A service principal of Microsoft Entra ID, added
to the organization as a user, asks for its own tokens:

```json
{
  "Connections": {
    "azuredevops": {
      "Type": "azuredevops",
      "BaseAddress": "https://dev.azure.com/your-organization/",
      "Auth": {
        "Kind": "OAuth2",
        "TokenUrl": "https://login.microsoftonline.com/your-tenant-id/oauth2/v2.0/token",
        "ClientId": "your-client-id",
        "ClientSecret": "secret:env:AZURE_DEVOPS_CLIENT_SECRET",
        "Scope": "499b84ac-1321-427f-aa17-267ca6975798/.default"
      }
    }
  }
}
```

A personal access token is sent as `Basic` with an empty user name instead:

```json
"Auth": { "Kind": "Basic", "Password": "secret:env:AZURE_DEVOPS_TOKEN" }
```

Without `AllowedSteps`, only the Azure DevOps steps may use a connection of this type. With it, only the steps it names
may.

A connection test reads `_apis/connectionData`, or the path that `TestPath` names.

## Steps

| Step | What it does |
|------|--------------|
| `AzureDevOps/CreateWorkItem` | Creates a work item. |
| `AzureDevOps/GetWorkItem` | Reads a work item. |
| `AzureDevOps/UpdateWorkItem` | Changes the title, the state or the tags of a work item. |
| `AzureDevOps/AddWorkItemComment` | Adds a comment to a work item. |
| `AzureDevOps/CreatePullRequest` | Opens a pull request. |
| `AzureDevOps/GetPullRequest` | Reads a pull request. |
| `AzureDevOps/AddPullRequestThread` | Starts a thread of comments on a pull request. |
| `AzureDevOps/GetFile` | Reads a file. |
| `AzureDevOps/PushFile` | Creates or replaces a file with a push. |
| `AzureDevOps/RunPipeline` | Starts a run of a pipeline. |
| `AzureDevOps/GetPipelineRun` | Reads the state of a run of a pipeline. |

A step names a project, and a repository, by its name or id.

## Behavior

- With an `IdempotencyKey`, `AzureDevOps/CreateWorkItem`, `AzureDevOps/AddWorkItemComment` and
  `AzureDevOps/AddPullRequestThread` first look for a marker that names the key and report `AlreadyExisted`. Only what
  the connection's own identity made counts. The search and the create are not one operation, so this covers a repeated
  step run, not two runs at the same time.
- The search asks `_apis/connectionData` once for each connection. A connection whose limits name path prefixes has to
  allow it.
- `AzureDevOps/CreatePullRequest` returns an active pull request of the same source and target branch, with
  `AlreadyExisted`, instead of opening one. A pull request from a fork does not count.
- The description of a work item and the text of a work item comment are plain text and are HTML-encoded. Pull request
  text, threads and commit messages are sent as written, so Azure DevOps acts on mentions, `#123` and `[skip ci]` in
  them.
- `AzureDevOps/GetFile` and `AzureDevOps/PushFile` take text of at most 1 MiB. A large file also needs a larger
  `MaxResponseBytes` on the connection to be read.
- `AzureDevOps/RunPipeline` starts a run each time the step runs, and `AzureDevOps/PushFile` without `OldObjectId`
  pushes each time.
- A write is sent again only when Azure DevOps refuses it for its rate. A delay that the step cannot wait out fails the
  step with the failure property `retryAfterSeconds`.
- A request that Azure DevOps delays is still accepted and is not sent again. The steps do not hold back the next
  request after it.
- A secret of the connection that Azure DevOps sends back is written as `[redacted]`.

## Guide

[Azure DevOps steps](https://saileshbellamkonda.github.io/dotnet-projects/workflow/collaboration-azure-devops.html):
sign-in, the limits to set on a connection, the steps and which calls may repeat.
