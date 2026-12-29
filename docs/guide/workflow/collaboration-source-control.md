# GitHub and GitLab steps

The GitHub and GitLab libraries have steps for issues, pull or merge requests, files, and workflow runs or pipelines.
Each step works through a [connection](connections.md), so a workflow names the connection and never holds a token.

The steps are tested against recorded reply shapes of github.com and gitlab.com, not against a live service. See
[limits of the steps](#9-limits-of-the-steps) before you rely on them.

## 1. Packages

| Package | Gives | Register |
|---|---|---|
| `GoldBull.Workflow.Steps.GitHub` | `IGitHubSteps`, the connection type `github`, the `GitHubApp` sign-in | `AddGitHubSteps` |
| `GoldBull.Workflow.Steps.GitLab` | `IGitLabSteps`, the connection type `gitlab` | `AddGitLabSteps` |
| `GoldBull.Connections` | [Connections](connections.md), which the steps need | `AddConnections` |

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.AddWorkflowWorker(worker => worker.AddGitHubSteps().AddGitLabSteps());
```

A host without `AddConnections` fails at start.

## 2. Connect to GitHub

A connection signs in with a fine-grained personal access token or as an installation of a GitHub App. An app is
the better choice for a shared deployment: it belongs to no person and its tokens expire.

### Permissions

Give the token or the app access to the repositories the workflows work on, and only the permissions of the steps you
use.

| Steps | Repository permission |
|---|---|
| `GitHub/GetIssue` | Issues: read |
| `GitHub/CreateIssue`, `GitHub/UpdateIssue`, `GitHub/AddComment` | Issues: read and write |
| `GitHub/AddComment` on a pull request | Pull requests: read and write |
| `GitHub/GetPullRequest` | Pull requests: read |
| `GitHub/CreatePullRequest` | Pull requests: read and write |
| `GitHub/GetFile` | Contents: read |
| `GitHub/PutFile` | Contents: read and write |
| `GitHub/PutFile` under `.github/workflows` | Workflows: read and write, beside Contents |
| `GitHub/GetWorkflowRun` | Actions: read |
| `GitHub/DispatchWorkflow` | Actions: read and write |

### A fine-grained token

1. In GitHub, create a fine-grained personal access token for the owner of the repositories.
2. Choose **Only select repositories**, set the permissions above and give the token an expiry date.
3. Store it where your host reads secrets from, and name it in the connection as a `secret:` reference.

```json
{
  "Connections": {
    "github": {
      "Type": "github",
      "BaseAddress": "https://api.github.com/",
      "Auth": { "Kind": "Bearer", "Token": "secret:env:GITHUB_TOKEN" }
    }
  }
}
```

### A GitHub App

1. Register a GitHub App with the permissions above. Turn its webhook off: the steps receive no events.
2. Generate a private key for the app. GitHub gives it to you as an unencrypted PEM file.
3. Install the app on the repositories. The number at the end of the address of the installation's settings page is
   the installation id.
4. Declare the connection with the client id or app id, the installation id and the key.

```json
{
  "Connections": {
    "github": {
      "Type": "github",
      "BaseAddress": "https://api.github.com/",
      "Auth": {
        "Kind": "GitHubApp",
        "AppId": "<client id or app id>",
        "InstallationId": "<installation id>",
        "PrivateKey": "secret:env:GITHUB_APP_PRIVATE_KEY"
      }
    }
  }
}
```

`PrivateKey` is a `secret:` reference; a key written into the settings is refused. The connection asks for an
installation token and renews it five minutes before it expires.

### Version and test

`ApiVersion` sets the version of the REST API as a date. Without it the connection uses `2026-03-10`.
[Testing the connection](connections.md#3-test-a-connection) reads `rate_limit`, or the path that `TestPath` names.

## 3. Connect to GitLab

Use a project or group access token where you can: it reaches that project or group only. GitLab makes a user for it,
and that user appears as the author of what the steps create.

1. Create the token with the scope `api`, or `read_api` for a connection that only reads.
2. Give it the lowest role that allows what your workflows do. GitLab's permissions page lists what each role may do.
3. Store it where your host reads secrets from, and name it in the connection as a `secret:` reference.

```json
{
  "Connections": {
    "gitlab": {
      "Type": "gitlab",
      "BaseAddress": "https://gitlab.com/api/v4/",
      "Auth": { "Kind": "ApiKey", "Header": "PRIVATE-TOKEN", "Key": "secret:env:GITLAB_TOKEN" }
    }
  }
}
```

`"Kind": "Bearer"` with `"Token"` sends the token as a bearer token instead. Testing the connection reads `user`, or
the path that `TestPath` names.

A step names a project by its id, such as `42`, or by its path, such as `group/project`.

## 4. Limit what a connection can reach

The owner, repository, project and pipeline of a step are workflow input. Whoever controls that input chooses the
target, within what the token and the connection allow. For every connection that can write, set both of these:

- `Limits:AllowedPathPrefixes`, the repositories or projects the connection may address
- `AllowedSteps`, the steps that may [use the connection](connections.md#which-steps-may-use-a-connection)

```json
{
  "Connections": {
    "github": {
      "AllowedSteps": [ "GitHub/CreateIssue", "GitHub/GetIssue", "Connections/Test" ],
      "Limits": {
        "AllowedPathPrefixes": [ "repos/contoso/shop", "user", "rate_limit" ]
      }
    },
    "gitlab": {
      "AllowedSteps": [ "GitLab/CreateIssue", "GitLab/GetIssue", "Connections/Test" ],
      "Limits": {
        "AllowedPathPrefixes": [ "projects/contoso%2Fshop", "user" ]
      }
    }
  }
}
```

The example shows the two settings only; each connection also has the settings of section 2 or 3.

| Prefix | Needed for |
|---|---|
| `repos/{owner}/{repository}` | the GitHub steps on that repository |
| `projects/{project}` | the GitLab steps on that project |
| `user` | a step with an `IdempotencyKey`, except through a GitHub App; the GitLab connection test |
| `rate_limit` | the GitHub connection test |

A prefix is compared with case, segment by segment. Write it as the workflows write the names, and write a GitLab path
with `%2F` for `/`. A workflow that names a project by id needs the prefix with the id.

Both connection types are guarded: without `AllowedSteps`, only the steps of its own library may use a connection.
`AllowedSteps` replaces that, so list `Connections/Test` there when you test the connection.

[Limits are not authorization](connections.md#limits-are-not-authorization). The permissions of the token are the
boundary.

### A self-managed server

GitHub Enterprise Server and a self-managed GitLab work through the base address, `https://<host>/api/v3/` and
`https://<host>/api/v4/`. A server with a private address needs `Network:AllowPrivate` on its connection. Only the
reply shapes of the cloud services are tested. An older GitHub Enterprise Server may not know the default API version;
set `ApiVersion` to one it knows. It may also refuse the `return_run_details` member that `GitHub/DispatchWorkflow`
sends, which was not checked.

## 5. GitHub steps

Every request names a `Connection`, an `Owner` and a `Repository`.

| Step | Other request members | Result |
|---|---|---|
| `GitHub/CreateIssue` | `Title`, `Body`, `Labels`, `IdempotencyKey` | `Number`, `Url`, `State`, `AlreadyExisted` |
| `GitHub/GetIssue` | `Number` | `Number`, `Url`, `State`, `Title`, `Body`, `Labels` |
| `GitHub/UpdateIssue` | `Number`, `Title`, `State`, `Labels` | `Number`, `Url`, `State` |
| `GitHub/AddComment` | `Number`, `Body`, `IdempotencyKey` | `Id`, `Url`, `AlreadyExisted` |
| `GitHub/CreatePullRequest` | `Title`, `HeadBranch`, `BaseBranch`, `Body`, `Draft` | `Number`, `Url`, `State`, `AlreadyExisted` |
| `GitHub/GetPullRequest` | `Number` | `Number`, `Url`, `State`, `Title`, `IsDraft`, `IsMerged`, `HeadBranch`, `BaseBranch` |
| `GitHub/GetFile` | `Path`, `Ref` | `Path`, `Sha`, `Content` |
| `GitHub/PutFile` | `Path`, `Content`, `Message`, `Branch`, `Sha` | `Path`, `Sha`, `CommitSha` |
| `GitHub/DispatchWorkflow` | `Workflow`, `Ref`, `Inputs` | `RunId`, `Url` |
| `GitHub/GetWorkflowRun` | `RunId` | `RunId`, `Url`, `Status`, `Conclusion` |

- The state of an issue is `open` or `closed`. An empty `Labels` list removes every label.
- `HeadBranch` is `owner:branch` for a pull request from a fork.
- `PutFile` replaces a file only with the `Sha` that `GetFile` returned. Without `Sha` it creates a file.
- `RunId` and `Url` of a dispatch are `null` when GitHub names no run.

A step reads the status of a run once. A workflow waits with a [timer](authoring-guide.md#timers):

```csharp
IGitHubSteps github = context.CreateClient<IGitHubSteps>();
GitHubDispatchWorkflowResultV1 started = await github.DispatchWorkflowV1Async(
    new GitHubDispatchWorkflowRequestV1("github", "contoso", "shop", "deploy.yml", "main"));

GitHubGetWorkflowRunResultV1 run;
do
{
    await context.CreateTimer(context.CurrentUtcDateTime.AddMinutes(1), true);
    run = await github.GetWorkflowRunV1Async(
        new GitHubGetWorkflowRunRequestV1("github", "contoso", "shop", started.RunId!.Value));
}
while (run.Status != "completed");
```

## 6. GitLab steps

Every request names a `Connection` and a `Project`. `Iid` is the number of an issue or a merge request in its project.

| Step | Other request members | Result |
|---|---|---|
| `GitLab/CreateIssue` | `Title`, `Description`, `Labels`, `IdempotencyKey`, `AllowQuickActions` | `Iid`, `Url`, `State`, `AlreadyExisted` |
| `GitLab/GetIssue` | `Iid` | `Iid`, `Url`, `State`, `Title`, `Description`, `Labels` |
| `GitLab/UpdateIssue` | `Iid`, `Title`, `State`, `Labels` | `Iid`, `Url`, `State` |
| `GitLab/AddNote` | `Target`, `Iid`, `Body`, `IdempotencyKey`, `AllowQuickActions` | `Id`, `AlreadyExisted` |
| `GitLab/CreateMergeRequest` | `Title`, `SourceBranch`, `TargetBranch`, `Description`, `AllowQuickActions` | `Iid`, `Url`, `State`, `AlreadyExisted` |
| `GitLab/GetMergeRequest` | `Iid` | `Iid`, `Url`, `State`, `Title`, `IsDraft`, `IsMerged`, `SourceBranch`, `TargetBranch` |
| `GitLab/GetFile` | `Path`, `Ref` | `Path`, `LastCommitId`, `Content` |
| `GitLab/CommitFile` | `Path`, `Content`, `Message`, `Branch`, `LastCommitId` | `Path`, `CommitId` |
| `GitLab/RunPipeline` | `Ref`, `Variables` | `PipelineId`, `Url`, `Status` |
| `GitLab/GetPipeline` | `PipelineId` | `PipelineId`, `Url`, `Status` |

- The state of an issue is `opened` or `closed`. A label has a name without a comma.
- `Target` of a note is `Issue` or `MergeRequest`.
- A title that starts with `Draft:` makes a merge request a draft.
- `CommitFile` replaces a file only with the `LastCommitId` that `GetFile` returned. Without it, it creates a file.
- `GetFile` without `Ref` reads the default branch.

A workflow waits for a pipeline as it waits for a GitHub run: a timer, then `GetPipeline`.

### Quick actions

GitLab runs a line that starts with `/` in the description of an issue or a merge request, and in a note, as a
[quick action](https://docs.gitlab.com/user/project/quick_actions/) with the rights of the token: `/merge`,
`/approve`, `/close` and more. Workflow text often comes from outside, so the steps take that meaning away. Such a
line, also one after blanks, is sent with `\` before the `/`, and Markdown shows the `/` alone.

In a code block the `\` shows, because GitLab does not document which lines of code it passes over.

`AllowQuickActions = true` sends the text as it is. Set it only for text that the workflow itself writes. With it, a
note that holds nothing but quick actions creates no note, and the step fails although GitLab ran them.

## 7. Which calls may repeat

| Call | When the connection or the step sends it again |
|---|---|
| A read | after a network failure, a slow answer, a server error or a rate limit refusal |
| A write | after a rate limit refusal |

Either is also sent once more after a 401 when the sign-in has a new token, as with a GitHub App.

A write that times out or gets a server error is not sent again, although the service may have carried it out. A
[retry of the step](authoring-guide.md#4-retries) sends it once more, so check what a second run does:

| Step | A second run |
|---|---|
| `CreateIssue`, `AddComment`, `AddNote` with an `IdempotencyKey` | returns what the first run made, with `AlreadyExisted` |
| `CreateIssue`, `AddComment`, `AddNote` without one | creates another |
| `CreatePullRequest`, `CreateMergeRequest` | returns the open one of the same branches, if it is still open |
| `UpdateIssue` | sets the same values again |
| `PutFile`, `CommitFile` | is refused when the first run changed the file |
| `DispatchWorkflow`, `RunPipeline` | starts another run |

A step with an `IdempotencyKey` writes a hidden comment into the text and looks for it before it creates:

- among the newest 300 issues, or the newest 300 notes or comments of the item;
- only on an item that the connection's own account, app or token user made. A user who can edit such an item can put
  the comment there.

The search and the create are two calls, so a key covers one run after another, not two at the same time. Each
step run that searches for a key first asks the connection who it is. After you give the same secret reference a
token of another account, only what that account made counts.

A merge request counts only when its source branch is in the project itself, not in a fork.

### Rate limits

A step waits for the delay the service asks for when its `Timeout` allows it. Otherwise it fails with the seconds in
the failure property `retryAfterSeconds`, so that a workflow can set a timer.

## 8. Text from outside

Titles, descriptions, comments and file contents that a step reads are text that others wrote. Treat them as data.

Text that a step sends is Markdown to the service:

- `@name` notifies that person or group.
- Words such as `Closes #12` in a pull or merge request description, or in a commit message, close that issue when
  the change reaches the default branch.

A secret of the connection that the service sends back is written as `[redacted]`, also in the content of a file. A
workflow that writes such content back changes the file.

## 9. Limits of the steps

| What | Limit |
|---|---|
| File content that a step reads or writes | UTF-8 text of at most 1 MiB |
| Body or description that a step returns | 65,536 characters |
| Title that a step returns | 1,024 characters |
| Labels that a step returns | 100 |

Reading a file over about 700 KiB also needs a larger `MaxResponseBytes` on the connection
([other settings](connections.md#other-settings)), because the answer carries the file as base64.

Not tried: a live github.com or gitlab.com, a self-managed server, and the setup steps on this page.
