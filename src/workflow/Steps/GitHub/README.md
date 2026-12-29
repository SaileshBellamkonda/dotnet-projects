# GoldBull.Workflow.Steps.GitHub

Workflow steps that work with GitHub issues, pull requests, files and workflow runs. Every step names a connection of
type `github`.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.GitHub
```

## Usage

```csharp
using GoldBull.Workflow.Steps.GitHub;

builder.Services.AddConnections(builder.Configuration);
builder.Services.AddWorkflowWorker(worker => worker.AddGitHubSteps());
```

The host also registers the connection services with `AddConnections`; it fails at start without them.

## Connection

The connection holds the address of the GitHub REST API and a token as a `secret:` reference:

```json
{
  "Connections": {
    "github": {
      "Type": "github",
      "BaseAddress": "https://api.github.com/",
      "Auth": {
        "Kind": "Bearer",
        "Token": "secret:env:GITHUB_TOKEN"
      }
    }
  }
}
```

A connection can also sign in as an installation of a GitHub App. `AddGitHubSteps` registers this kind of
authentication:

```json
{
  "Auth": {
    "Kind": "GitHubApp",
    "AppId": "12345",
    "InstallationId": "67890",
    "PrivateKey": "secret:env:GITHUB_APP_PRIVATE_KEY"
  }
}
```

`AppId` is the client id or the app id of the app. `PrivateKey` is a `secret:` reference to the unencrypted key as PEM; a key written into the settings is refused. The
installation token is kept until five minutes before it expires and asked for again after a 401.

Without `AllowedSteps`, only the GitHub steps may use a connection of this type. With it, only the steps it names may.

`ApiVersion` sets the version of the REST API as a date; without it the connection uses `2026-03-10`. A connection test
reads `rate_limit`, or the path that `TestPath` names.

## Steps

| Step | What it does |
|------|--------------|
| `GitHub/CreateIssue` | Creates an issue. |
| `GitHub/GetIssue` | Reads an issue. |
| `GitHub/UpdateIssue` | Changes the title, the state or the labels of an issue. |
| `GitHub/AddComment` | Adds a comment to an issue or a pull request. |
| `GitHub/CreatePullRequest` | Opens a pull request. |
| `GitHub/GetPullRequest` | Reads a pull request. |
| `GitHub/GetFile` | Reads a file. |
| `GitHub/PutFile` | Creates or replaces a file with a commit. |
| `GitHub/DispatchWorkflow` | Starts a GitHub Actions workflow. |
| `GitHub/GetWorkflowRun` | Reads the status of a workflow run. |

## Behavior

- With an `IdempotencyKey`, `GitHub/CreateIssue` and `GitHub/AddComment` first look for a hidden comment that names
  the key, among the last 300 issues or comments, and report `AlreadyExisted`. Only an item that the connection's own
  account or app made counts. The search and the create are not one operation, so this covers a repeated step run, not
  two runs at the same time.
- The search asks `GET /user` once for each connection, or `GET /app` for a GitHub App. A connection whose limits name
  path prefixes has to allow `user`.

- `GitHub/CreatePullRequest` returns an open pull request of the same head and base branch, with `AlreadyExisted`,
  instead of opening one. A head without `owner:` is a branch of the repository's owner.
- `GitHub/GetFile` and `GitHub/PutFile` take UTF-8 text of at most 1 MiB. Reading a file over about 700 KiB also needs
  a larger `MaxResponseBytes` on the connection, because the answer carries the file as base64. `GitHub/PutFile` needs
  the `Sha` of the file that it replaces.
- A secret of the connection that stands in a file is `[redacted]` in the result of `GitHub/GetFile`, so writing that
  text back changes the file.
- `GitHub/DispatchWorkflow` starts a run each time the step runs. It gives no `RunId` when GitHub names none.
- A write is sent again only when GitHub refuses it for its rate. A delay that the step cannot wait out fails the step
  with the failure property `retryAfterSeconds`.
- A secret of the connection that GitHub sends back is written as `[redacted]`.

## Guide

[GitHub and GitLab steps](https://saileshbellamkonda.github.io/dotnet-projects/workflow/collaboration-source-control.html):
least privilege connections, the steps and which calls may repeat.
