# Azure DevOps steps

The Azure DevOps library has steps for work items, pull requests, files and pipelines. Each step works through a
[connection](connections.md), so a workflow names the connection and never holds a token.

The steps are tested against reply shapes from the documentation of the Azure DevOps REST API, not against a live
organization. See [limits of the steps](#7-limits-of-the-steps) before you rely on them.

## 1. Packages

| Package | Gives | Register |
|---|---|---|
| `GoldBull.Workflow.Steps.AzureDevOps` | `IAzureDevOpsSteps`, the connection type `azuredevops` | `AddAzureDevOpsSteps` |
| `GoldBull.Connections` | [Connections](connections.md), which the steps need | `AddConnections` |

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.AddWorkflowWorker(worker => worker.AddAzureDevOpsSteps());
```

A host without `AddConnections` fails at start.

## 2. Connect to Azure DevOps

A connection holds the address of the organization and signs in as a service principal of Microsoft Entra ID or with
a personal access token. Prefer the service principal: it belongs to no person and its tokens are short-lived.

> [!IMPORTANT]
> Azure DevOps Services stops accepting global personal access tokens, the ones for all accessible organizations,
> after January 27, 2027
> ([announcement](https://devblogs.microsoft.com/devops/retirement-of-global-personal-access-tokens-in-azure-devops/)).
> Before that date, move a connection that uses one to a service principal or to a token of one organization.
> Azure DevOps Server is not affected.

### A service principal

1. Register an application in Microsoft Entra ID and create a client secret for it.
2. In the organization, add the service principal as a user and give it an access level. Azure Repos needs Basic or
   higher. Microsoft describes this in
   [service principals and managed identities](https://learn.microsoft.com/en-us/azure/devops/integrate/get-started/authentication/service-principal-managed-identity).
3. Give it the project permissions that the steps of your workflows need, and no more.
4. Store the client secret where your host reads secrets from, and name it in the connection as a `secret:`
   reference.

```json
{
  "Connections": {
    "azuredevops": {
      "Type": "azuredevops",
      "BaseAddress": "https://dev.azure.com/contoso/",
      "Auth": {
        "Kind": "OAuth2",
        "TokenUrl": "https://login.microsoftonline.com/<tenant id>/oauth2/v2.0/token",
        "ClientId": "<client id>",
        "ClientSecret": "secret:env:AZURE_DEVOPS_CLIENT_SECRET",
        "Scope": "499b84ac-1321-427f-aa17-267ca6975798/.default"
      }
    }
  }
}
```

The scope is the same for every organization: it names Azure DevOps.

### A personal access token

A token is sent as `Basic` with an empty user name. It acts as the person who made it, so what the steps create
appears under that person.

```json
"Auth": { "Kind": "Basic", "Password": "secret:env:AZURE_DEVOPS_TOKEN" }
```

Make the token for one organization, give it an expiry date and only the scopes of the steps you use:

| Steps | Token scope |
|---|---|
| `GetWorkItem` | Work Items: read |
| `CreateWorkItem`, `UpdateWorkItem`, `AddWorkItemComment` | Work Items: read and write |
| `GetPullRequest`, `GetFile` | Code: read |
| `CreatePullRequest`, `AddPullRequestThread`, `PushFile` | Code: read and write |
| `GetPipelineRun` | Build: read |
| `RunPipeline` | Build: read and execute |

### Test the connection

[Testing the connection](connections.md#3-test-a-connection) reads `_apis/connectionData`, or the path that `TestPath`
names.

## 3. Limit what a connection can reach

The project, repository and pipeline of a step are workflow input. Whoever controls that input chooses the target,
within what the identity and the connection allow. For every connection that can write, set both of these:

- `Limits:AllowedPathPrefixes`, the parts of the organization the connection may address
- `AllowedSteps`, the steps that may [use the connection](connections.md#which-steps-may-use-a-connection)

```json
{
  "Connections": {
    "azuredevops": {
      "AllowedSteps": [ "AzureDevOps/CreateWorkItem", "AzureDevOps/GetWorkItem", "Connections/Test" ],
      "Limits": {
        "AllowedPathPrefixes": [ "Shop/_apis/wit", "_apis/connectionData" ]
      }
    }
  }
}
```

The example shows the two settings only; the connection also has the settings of section 2.

| Prefix | Needed for |
|---|---|
| `{project}` | every step in that project |
| `{project}/_apis/wit` | the work item steps |
| `{project}/_apis/git/repositories/{repository}` | the pull request and file steps on that repository |
| `{project}/_apis/pipelines/{pipelineId}` | the pipeline steps on that pipeline |
| `_apis/connectionData` | a step with an `IdempotencyKey`, and the connection test |

A prefix is compared with case, segment by segment. Write it as the workflows write the names: a workflow that names
a project by id needs the prefix with the id. A space may be written as it is. Write other special characters the way
a request does, such as `%28` for `(`.

A work item id is unique in the whole organization. Whether Azure DevOps refuses the id of another project under a
project path was not tried, so do not rely on a prefix to keep the work item steps inside one project.

The connection type is guarded: without `AllowedSteps`, only the Azure DevOps steps may use a connection of this
type. `AllowedSteps` replaces that, so list `Connections/Test` there when you test the connection.

[Limits are not authorization](connections.md#limits-are-not-authorization). The permissions of the identity are the
boundary.

## 4. Steps

Every request names a `Connection` and a `Project`, by its name or id. A `Repository` is named the same way.

| Step | Other request members | Result |
|---|---|---|
| `AzureDevOps/CreateWorkItem` | `Type`, `Title`, `Description`, `Tags`, `IdempotencyKey` | `WorkItemId`, `Url`, `State`, `AlreadyExisted` |
| `AzureDevOps/GetWorkItem` | `WorkItemId` | `WorkItemId`, `Url`, `State`, `Rev`, `Type`, `Title`, `Description`, `Tags` |
| `AzureDevOps/UpdateWorkItem` | `WorkItemId`, `Title`, `State`, `Tags`, `ExpectedRev` | `WorkItemId`, `Url`, `State`, `Rev` |
| `AzureDevOps/AddWorkItemComment` | `WorkItemId`, `Text`, `IdempotencyKey` | `CommentId`, `AlreadyExisted` |
| `AzureDevOps/CreatePullRequest` | `Repository`, `Title`, `SourceBranch`, `TargetBranch`, `Description` | `PullRequestId`, `Url`, `Status`, `AlreadyExisted` |
| `AzureDevOps/GetPullRequest` | `Repository`, `PullRequestId` | `PullRequestId`, `Url`, `Status`, `Title`, `IsDraft`, `SourceBranch`, `TargetBranch` |
| `AzureDevOps/AddPullRequestThread` | `Repository`, `PullRequestId`, `Text`, `IdempotencyKey` | `ThreadId`, `AlreadyExisted` |
| `AzureDevOps/GetFile` | `Repository`, `Path`, `Branch` | `Path`, `CommitId`, `Content` |
| `AzureDevOps/PushFile` | `Repository`, `Path`, `Content`, `Message`, `Branch`, `OldObjectId` | `Path`, `CommitId` |
| `AzureDevOps/RunPipeline` | `PipelineId`, `Branch`, `TemplateParameters`, `Variables` | `PipelineId`, `RunId`, `Url`, `State`, `Result` |
| `AzureDevOps/GetPipelineRun` | `PipelineId`, `RunId` | `PipelineId`, `RunId`, `Url`, `State`, `Result` |

### Work items

- `Type` is a work item type of the process of the project, such as `Task` or `Bug`. The states also depend on the
  process.
- A tag holds no `;` or `,`. `Tags` of an update replace the tags of the item, and an empty list removes them. The
  tags that start with `gb-idem-` name idempotency keys: they stay, and one in the input is left out.
- With `ExpectedRev`, the `Rev` that `GetWorkItem` returned, an update fails when the item has changed since.

### Pull requests and files

- A branch is named with or without `refs/heads/`. Results hold the name without it.
- The `Status` of a pull request is `active`, `abandoned` or `completed`, which is merged.
- The `Url` of a pull request is built from the base address of the connection. Through a proxy it names the proxy.
- A thread starts as active. A branch policy that requires resolved comments blocks completion until somebody
  resolves it.
- `GetFile` without `Branch` reads the default branch.
- `PushFile` writes to a branch that exists. Give it the `CommitId` of `GetFile` as `OldObjectId`, and the push is
  refused when the branch has moved since. Without it, the push goes on top of whatever the branch holds then.

### Pipelines

`TemplateParameters` and `Variables` are workflow input and are kept in the history, so put no secret in them.
`State` is `inProgress`, `canceling` or `completed`. `Result` is `succeeded`, `failed` or `canceled` once the run is
completed.

A step reads a run once. A workflow waits with a [timer](authoring-guide.md#timers):

```csharp
IAzureDevOpsSteps devOps = context.CreateClient<IAzureDevOpsSteps>();
AzureDevOpsRunPipelineResultV1 started = await devOps.RunPipelineV1Async(
    new AzureDevOpsRunPipelineRequestV1("azuredevops", "Shop", 12, "main"));

AzureDevOpsGetPipelineRunResultV1 run;
do
{
    await context.CreateTimer(context.CurrentUtcDateTime.AddMinutes(1), true);
    run = await devOps.GetPipelineRunV1Async(
        new AzureDevOpsGetPipelineRunRequestV1("azuredevops", "Shop", 12, started.RunId));
}
while (run.State != "completed");
```

## 5. Which calls may repeat

| Call | When the connection or the step sends it again |
|---|---|
| A read | after a network failure, a slow answer, a server error or a rate limit refusal |
| A write | after a rate limit refusal |

Either is also sent once more after a 401 when the sign-in has a new token, as with a service principal. The search
for a key among work items is sent the way a write is, so a server error there fails the step.

A write that times out or gets a server error is not sent again, although Azure DevOps may have carried it out. A
[retry of the step](authoring-guide.md#4-retries) sends it once more, so check what a second run does:

| Step | A second run |
|---|---|
| `CreateWorkItem`, `AddWorkItemComment`, `AddPullRequestThread` with an `IdempotencyKey` | returns what the first run made, with `AlreadyExisted` |
| The same without one | creates another |
| `CreatePullRequest` | returns the one of the same branches that is still active, whoever opened it |
| `UpdateWorkItem` | sets the same values again, or is refused with `ExpectedRev` |
| `PushFile` with `OldObjectId` | is refused when the branch has moved |
| `PushFile` without it | pushes another commit |
| `RunPipeline` | starts another run |

### Idempotency keys

A step with an `IdempotencyKey` writes a marker that starts with `gb-idem-` and looks for it before it creates:

| Step | Marker | Where it looks |
|---|---|---|
| `CreateWorkItem` | a tag on the work item | the work items of the project |
| `AddWorkItemComment` | a last line that readers see | the newest comments of the work item, three pages of 200 at most |
| `AddPullRequestThread` | a hidden comment in the text | the threads of the pull request |

A marker counts only on what the connection's own identity created. A user who can edit such a work item can put the
tag there. The search and the create are two calls, so a key covers one run after another, not two at the same time.

Each step run that searches for a key first asks the connection who it is. After you give the same secret reference
the credential of another identity, only what that identity created counts. The tests stand in for the answers about
identity, so check once with your own connection that a repeated run returns `AlreadyExisted`.

### Rate limits

A step waits for the delay Azure DevOps asks for when its `Timeout` allows it. Otherwise it fails with the seconds in
the failure property `retryAfterSeconds`, so that a workflow can set a timer. A request that Azure DevOps only delays
is accepted and not sent again, and the steps do not hold back the next request.

## 6. Text from outside

Titles, descriptions and file contents that a step reads are text that others wrote. Treat them as data. The
`Description` that `GetWorkItem` returns is what Azure DevOps stores, which is HTML, or Markdown for a field that was
switched to it. It is not the plain text that `CreateWorkItem` took.

What Azure DevOps does with the text of a step depends on where it goes:

| Text | How it is sent |
|---|---|
| Work item `Description`, work item comment `Text` | plain text, HTML-encoded, line breaks kept |
| Work item `Title`, `State`, `Tags` | plain fields, as written |
| Pull request `Title`, `Description`, thread `Text` | as written, Markdown where Azure DevOps reads Markdown |
| Commit `Message` of `PushFile` | as written |

The HTML encoding means that text of a work item description or comment adds no markup and no mention written as
markup. There is no setting that sends HTML. Whether Azure DevOps still turns a plain `#123` in a comment into a link
was not tried.

> [!CAUTION]
> Pull request and commit text goes to Azure DevOps unchanged, and Azure DevOps acts on it with the rights of the
> connection's identity. Do not pass text from outside into it without checking it.

- A mention can notify a person or a group.
- `#123` links a work item. `Fixes #123` in a commit message can
  [resolve that work item](https://learn.microsoft.com/en-us/azure/devops/repos/git/resolution-mentions) when the
  commit reaches the default branch and the repository allows it. A state before `#123` in a pull request
  description can
  [change its state](https://learn.microsoft.com/en-us/azure/devops/boards/work-items/auto-complete-work-items-pull-requests)
  when the pull request is merged.
- `[skip ci]` or `***NO_CI***` in a commit message
  [keeps the push from starting pipelines](https://learn.microsoft.com/en-us/azure/devops/pipelines/repos/azure-repos-git).

In the text of a work item comment or a thread, `gb-idem-` is written as `gb idem `, so that input cannot claim a
key.

A secret of the connection that Azure DevOps sends back is written as `[redacted]`, also in the content of a file. A
workflow that writes such content back changes the file.

## 7. Limits of the steps

| What | Limit |
|---|---|
| File content that a step reads or writes | text of at most 1 MiB |
| Work item description that a step returns | 65,536 characters |
| Title that a step returns | 1,024 characters |
| Tags that a step returns | 100 |

`GetFile` refuses a folder and a binary file.

An answer larger than `MaxResponseBytes` of the connection, 1 MiB by default, fails the step
([other settings](connections.md#other-settings)). The answer about a file holds its content as JSON text, so it is
larger than the file. A thread with a key reads all threads of its pull request, which on a busy one can be large.

Not tried: a live organization, Azure DevOps Server, an empty file, and the setup steps on this page.
