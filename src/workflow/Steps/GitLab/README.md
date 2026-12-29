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
- `GitLab/CreateMergeRequest` returns an open merge request of the same source and target branch of the project, with
  `AlreadyExisted`, instead of opening one. A merge request from a fork does not count.
- `GitLab/GetFile` and `GitLab/CommitFile` take UTF-8 text of at most 1 MiB. Reading a file over about 700 KiB also
  needs a larger `MaxResponseBytes` on the connection, because the answer carries the file as base64.
  `GitLab/CommitFile` needs the `LastCommitId` of the file that it replaces.
- A secret of the connection that stands in a file is `[redacted]` in the result of `GitLab/GetFile`, so writing that
  text back changes the file.
- `GitLab/RunPipeline` starts a pipeline each time the step runs.
- The search asks `GET /user` once for each connection. A connection whose limits name path prefixes has to allow
  `user`.
- GitLab runs a line that starts with `/`, in the text of an issue or a merge request and in a note, as a quick action
  with the rights of the token. The steps send such a line, also one after blanks, with `\` before the `/`, so that it
  shows as text; in code the `\` shows too. `AllowQuickActions = true` on the request sends the text as it is.
- A write is sent again only when GitLab refuses it for its rate. A delay that the step cannot wait out fails the step
  with the failure property `retryAfterSeconds`.
- A secret of the connection that GitLab sends back is written as `[redacted]`.

## Guide

[GitHub and GitLab steps](https://saileshbellamkonda.github.io/dotnet-projects/workflow/collaboration-source-control.html):
least privilege connections, the steps and which calls may repeat.
