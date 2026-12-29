# GoldBull.Workflow.Steps.GitLab

Workflow steps that work with GitLab issues, merge requests, files and pipelines. Every step names a connection of
type `gitlab`.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.GitLab
```

## Usage

```csharp
using GoldBull.Workflow.Steps.GitLab;

builder.Services.AddConnections(builder.Configuration);
builder.Services.AddWorkflowWorker(worker => worker.AddGitLabSteps());
```

The host also registers the connection services with `AddConnections`; it fails at start without them.

## Connection

The connection holds the address of the GitLab REST API and a personal, project or group access token as a `secret:`
reference, sent in the `PRIVATE-TOKEN` header:

```json
{
  "Connections": {
    "gitlab": {
      "Type": "gitlab",
      "BaseAddress": "https://gitlab.com/api/v4/",
      "Auth": {
        "Kind": "ApiKey",
        "Header": "PRIVATE-TOKEN",
        "Key": "secret:env:GITLAB_TOKEN"
      }
    }
  }
}
```

`"Kind": "Bearer"` with `"Token"` sends the token as a bearer token instead.

Without `AllowedSteps`, only the GitLab steps may use a connection of this type. With it, only the steps it names may.

A connection test reads `user`, or the path that `TestPath` names.

## Steps

| Step | What it does |
|------|--------------|
| `GitLab/CreateIssue` | Creates an issue. |
| `GitLab/GetIssue` | Reads an issue. |
| `GitLab/UpdateIssue` | Changes the title, the state or the labels of an issue. |
| `GitLab/AddNote` | Adds a note to an issue or a merge request. |
| `GitLab/CreateMergeRequest` | Opens a merge request. |
| `GitLab/GetMergeRequest` | Reads a merge request. |
| `GitLab/GetFile` | Reads a file. |
| `GitLab/CommitFile` | Creates or replaces a file with a commit. |
| `GitLab/RunPipeline` | Starts a pipeline. |
| `GitLab/GetPipeline` | Reads the status of a pipeline. |

A step names a project by its id or by its path, such as `group/project`.

## Behavior

- With an `IdempotencyKey`, `GitLab/CreateIssue` and `GitLab/AddNote` first look for a hidden comment that names the
  key, among the newest 300 issues or notes, and report `AlreadyExisted`. Only an item that the connection's own user
  made counts. The search and the create are not one operation, so this covers a repeated step run, not two runs at
  the same time.
- The search asks `GET /user` once for each connection. A connection whose limits name path prefixes has to allow
  `user`.
- GitLab runs a line of an issue text or a note that starts with `/` as a quick action, with the rights of the token.
  Do not put text from outside into one without checking it.
- A write is sent again only when GitLab refuses it for its rate. A delay that the step cannot wait out fails the step
  with the failure property `retryAfterSeconds`.
- A secret of the connection that GitLab sends back is written as `[redacted]`.
