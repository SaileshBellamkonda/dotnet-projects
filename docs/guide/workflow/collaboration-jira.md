# Jira steps

The Jira library has steps for Jira issues and for Jira Service Management requests. Each step works through a
[connection](connections.md), so a workflow names the connection and never holds a token.

The steps work with Jira Cloud only. Jira Data Center and Jira Server are not supported. The steps are tested against
reply shapes from the documentation of the Jira REST APIs, not against a live site. See
[limits of the steps](#8-limits-of-the-steps) before you rely on them.

## 1. Packages

| Package | Gives | Register |
|---|---|---|
| `GoldBull.Workflow.Steps.Jira` | `IJiraSteps`, the connection type `jira` | `AddJiraSteps` |
| The same package | `IJiraServiceDeskSteps` | `AddJiraServiceDeskSteps` |
| `GoldBull.Connections` | [Connections](connections.md), which the steps need | `AddConnections` |

```csharp
builder.Services.AddConnections(builder.Configuration);
builder.Services.AddWorkflowWorker(worker => worker.AddJiraSteps().AddJiraServiceDeskSteps());
```

A host without `AddConnections` fails at start.

## 2. Connect to Jira

The steps sign in with an Atlassian API token. What they create appears under the account the token belongs to, so use
an account that stands for the automation and not for a person.

### A token without scopes

The token is sent as `Basic`, with the e-mail address of its account, to the address of your site:

```json
{
  "Connections": {
    "jira": {
      "Type": "jira",
      "BaseAddress": "https://your-domain.atlassian.net/",
      "Auth": {
        "Kind": "Basic",
        "UserName": "automation@example.com",
        "Password": "secret:env:JIRA_API_TOKEN"
      }
    }
  }
}
```

### A token with scopes, and service accounts

A token with scopes does not go to the address of your site. It goes to the gateway of Atlassian, with the cloud id of
the site in the path. `https://your-domain.atlassian.net/_edge/tenant_info` shows the cloud id. It is not the id of
your organization.

A [service account](https://support.atlassian.com/user-management/docs/manage-api-tokens-for-service-accounts/)
belongs to no person, and its token can be sent as `Bearer`:

```json
"BaseAddress": "https://api.atlassian.com/ex/jira/your-cloud-id/",
"Auth": { "Kind": "Bearer", "Token": "secret:env:JIRA_API_TOKEN" }
```

A token with scopes of a user account goes to the same address, as `Basic` with the e-mail address
([API tokens](https://support.atlassian.com/atlassian-account/docs/manage-api-tokens-for-your-atlassian-account/)).

The gateway does not say where your site is, so the `Url` in a result of a `Jira/` step is empty. The service desk
steps return the address that Jira sends with a request.

The REST API names these classic scopes for the operations of the steps. No step was tried with a real token, so test
yours with the steps you use.

| Steps | Scopes |
|---|---|
| `Jira/GetIssue`, `SearchIssues`, `ListTransitions` | `read:jira-work` |
| `Jira/CreateIssue`, `UpdateIssue`, `AddComment`, `Transition` | `read:jira-work`, `write:jira-work` |
| `JiraServiceDesk/GetRequest` | `read:servicedesk-request` |
| The other `JiraServiceDesk/` steps | `read:servicedesk-request`, `write:servicedesk-request` |
| A step with an `IdempotencyKey` | also `read:jira-user`, `read:jira-work` |
| `JiraServiceDesk/AddComment` with an `IdempotencyKey` | also `write:jira-work` |
| The connection test | `read:jira-user` |

### Token expiry

An API token expires. You choose 1 to 365 days when you create it, and one year is the default. Set a reminder, since a
step with an expired token fails. Put the new token where the secret reference points. When the new token belongs to
another account, a key no longer finds what the old account created: see [idempotency keys](#idempotency-keys).

### The account

Give the account only the project permissions that your steps need. The service desk steps need an account that can
work with requests of the service desk; an internal comment needs an agent.

### Test the connection

[Testing the connection](connections.md#3-test-a-connection) reads `rest/api/3/myself`, or the path that `TestPath`
names.

## 3. Limit what a connection can reach

The project, the issue and the service desk of a step are workflow input. Whoever controls that input chooses the
target, within what the account and the connection allow. For every connection that can write, set both of these:

- `Limits:AllowedPathPrefixes`, the parts of the API the connection may address
- `AllowedSteps`, the steps that may [use the connection](connections.md#which-steps-may-use-a-connection)

This connection can only comment on requests and read them, without an idempotency key:

```json
{
  "Connections": {
    "jira": {
      "AllowedSteps": [ "JiraServiceDesk/AddComment", "JiraServiceDesk/GetRequest", "Connections/Test" ],
      "Limits": {
        "AllowedPathPrefixes": [ "rest/servicedeskapi/request", "rest/api/3/myself" ]
      }
    }
  }
}
```

The example shows the two settings only; the connection also has the settings of section 2.

| Prefix | Needed for |
|---|---|
| `rest/api/3/issue` | the `Jira/` steps other than the search; `JiraServiceDesk/AddComment` with a key |
| `rest/api/3/search/jql` | `Jira/SearchIssues`; creating an issue or a request with a key |
| `rest/api/3/comment` | adding a comment with a key |
| `rest/api/3/myself` | a step with a key, and the connection test |
| `rest/servicedeskapi/request` | the service desk steps |
| `rest/servicedeskapi/servicedesk` | `JiraServiceDesk/CreateRequest` with a key |

A prefix does not keep a connection inside one project. A new issue names its project in the body, a search in the
query, and the path of an issue names only the issue. The project permissions of the account are what limit the
projects.

The connection type is guarded: without `AllowedSteps`, only the steps of this library may use a connection of this
type. `AllowedSteps` replaces that, so list `Connections/Test` there when you test the connection.

[Limits are not authorization](connections.md#limits-are-not-authorization). The permissions of the account are the
boundary.

## 4. Jira steps

Every request names a `Connection`.

| Step | Other request members | Result |
|---|---|---|
| `Jira/CreateIssue` | `Project`, `IssueType`, `Summary`, `Description`, `Labels`, `IdempotencyKey` | `IssueKey`, `Url`, `Status`, `AlreadyExisted` |
| `Jira/GetIssue` | `IssueKey` | `IssueKey`, `Url`, `Summary`, `Description`, `IssueType`, `Status`, `Labels` |
| `Jira/UpdateIssue` | `IssueKey`, `Summary`, `Description`, `Labels` | `IssueKey`, `Url` |
| `Jira/SearchIssues` | `Jql`, `MaxResults`, `NextPageToken` | `Issues`, `NextPageToken` |
| `Jira/AddComment` | `IssueKey`, `Text`, `IdempotencyKey` | `CommentId`, `AlreadyExisted` |
| `Jira/ListTransitions` | `IssueKey` | `Transitions` |
| `Jira/Transition` | `IssueKey`, `Transition` | `IssueKey`, `Status` |

> [!WARNING]
> On an issue of a service management project, the customer can see a comment that `Jira/AddComment` adds. For an
> internal note, use [`JiraServiceDesk/AddComment`](#comments-and-who-sees-them).

- `Project` is the key of a project, and `IssueType` the name of one of its issue types.
- A label holds no white space. `Labels` of an update replace the labels of the issue, and an empty list removes them.
  The labels that start with `gb-idem-` name idempotency keys: they stay, results leave them out, and one in the input
  is refused.
- `Jql` is sent as written. Do not build it from text that others can write without quoting that text.
- `SearchIssues` returns one page of at most 100 issues. Pass `NextPageToken` back for the next one.
- `Transition` is the id of a transition or its name. A name that two transitions share is refused, and so is one that
  the issue cannot make from its status. `ListTransitions` shows what there is.

## 5. Jira Service Management steps

| Step | Other request members | Result |
|---|---|---|
| `JiraServiceDesk/CreateRequest` | `ServiceDeskId`, `RequestTypeId`, `Summary`, `Description`, `IdempotencyKey` | `IssueKey`, `Url`, `Status`, `AlreadyExisted` |
| `JiraServiceDesk/GetRequest` | `IssueKey` | `IssueKey`, `Url`, `Summary`, `Description`, `Status`, `RequestTypeId` |
| `JiraServiceDesk/AddComment` | `IssueKey`, `Text`, `Public`, `IdempotencyKey` | `CommentId`, `Public`, `AlreadyExisted` |
| `JiraServiceDesk/Transition` | `IssueKey`, `Transition` | `IssueKey`, `Status` |

```csharp
IJiraServiceDeskSteps serviceDesk = context.CreateClient<IJiraServiceDeskSteps>();
JiraServiceDeskCreateRequestResultV1 created = await serviceDesk.CreateRequestV1Async(
    new JiraServiceDeskCreateRequestRequestV1("jira", "1", "25", "New laptop", IdempotencyKey: order.Id));
await serviceDesk.AddCommentV1Async(
    new JiraServiceDeskAddCommentRequestV1("jira", created.IssueKey, "Ordered from stock."));
```

- The lists `rest/servicedeskapi/servicedesk` and `rest/servicedeskapi/servicedesk/{serviceDeskId}/requesttype` of your
  site show the ids of the service desks and of their request types.
- The account of the connection raises the request. No step raises one on behalf of a customer.
- `CreateRequest` sends the summary, the description and the label of a key, and no other field. A request type that
  requires another one refuses the request.
- `Status` is the status that the customer is shown, and `Url` the address of the issue for an agent.
- `Transition` takes the id or the name of a transition that Jira offers for the request. The service desk API offers
  customer transitions only; `Jira/Transition` offers all transitions of the issue. When the new status cannot be read
  after the request has moved, `Status` is empty.

### Comments and who sees them

A comment of `JiraServiceDesk/AddComment` is internal, which only agents see, unless `Public` is `true`. When Jira
shows the customer a comment that was to be internal, the step fails. The comment is there by then, so remove it by
hand.

## 6. Which calls may repeat

| Call | When the connection or the step sends it again |
|---|---|
| A read | after a network failure, a slow answer, a server error or a rate limit refusal |
| A write | after a rate limit refusal |

A comment step with a key reads the properties of comments with a request that is sent the way a write is, so a server
error there fails the step.

A write that times out or gets a server error is not sent again, although Jira may have carried it out. A
[retry of the step](authoring-guide.md#4-retries) sends it once more, so check what a second run does:

| Step | A second run |
|---|---|
| `Jira/CreateIssue`, `JiraServiceDesk/CreateRequest` with an `IdempotencyKey` | returns what the first run made, with `AlreadyExisted` |
| Either `AddComment` with an `IdempotencyKey` | returns the comment of the first run, with `AlreadyExisted` |
| The same without one | creates another |
| `Jira/UpdateIssue` | sets the same values again |
| Either `Transition` | fails when the transition cannot be made from the new status, and otherwise makes it again |

### Idempotency keys

A step with an `IdempotencyKey` writes a marker that starts with `gb-idem-` and looks for it before it creates:

| Step | Marker | Where it looks |
|---|---|---|
| `Jira/CreateIssue` | a label on the issue | the issues of the project |
| `JiraServiceDesk/CreateRequest` | a label on the request | the requests of the service desk |
| Either `AddComment` | a property of the comment | the 100 newest comments of the issue |

A marker counts only on what the account of the connection created, so another user cannot plant it. A key covers one
run after another, not two at the same time.

The first run can be missed in these cases, and a second issue, request or comment made:

- The search of Jira can lag behind a new issue. A repeat soon after a lost answer can miss it.
- `JiraServiceDesk/AddComment` writes the property after it has added the comment, because the service desk API takes
  none with it. A run whose answer was lost in between is added again.
- An account that may not edit its own comments cannot write that property. The step still succeeds, the failure is
  logged, and a repeat adds the comment again.

The keys need two more things:

- A label needs the field Labels. An issue type without it refuses `Jira/CreateIssue`. `CreateRequest` checks the
  request type first, and fails without creating anything when the field is not on it.
- Each step run that searches for a key first asks the connection who it is. After you give the same secret reference
  the token of another account, only what that account created counts.

### Rate limits

A step waits for the delay Jira asks for when its `Timeout` allows it. Otherwise it fails with the seconds in the
failure property `retryAfterSeconds`, so that a workflow can set a [timer](authoring-guide.md#timers).

## 7. Text from outside

Summaries and descriptions that a step reads are text that others wrote, a customer included. Treat them as data.

Every text that a step writes is plain text. How it is sent decides what Jira can make of it:

| Text | How it is sent |
|---|---|
| `Summary` | a plain field, as written |
| `Description` and `Text` of the `Jira/` steps | as an Atlassian document, shown as written |
| `Description` of `JiraServiceDesk/CreateRequest` | as an Atlassian document, shown as written |
| `Text` of `JiraServiceDesk/AddComment` | as wiki markup, escaped |

The document holds text and line breaks only, so text from outside adds no link, mention or image to it. The request
body field that lets the service desk API take a document is marked experimental by Atlassian.

The service desk API reads a comment as wiki markup. The step puts a backslash before the characters that start a link,
a mention, an image, a macro, a table, a list or a text effect. This escaping is not complete:

- An address stays as it is, and Jira makes a link of it that shows where it leads.
- An emoticon without brackets, such as `:D`, can show as a picture, and an issue key as a link.
- The escaping follows the converter that Atlassian
  [publishes for wiki markup](https://www.npmjs.com/package/@atlaskit/editor-wikimarkup-transformer). Your site can
  read markup differently, so try it there before you pass on text that others wrote.

The escaped text can hold the invisible character U+2060, after a backslash of your text and in a heading or a quote
at the start of a line. The `Description` that `GetRequest` returns is as the service desk API gives it, which can be
markup rather than the plain text that `CreateRequest` took.

A secret of the connection that Jira sends back is written as `[redacted]`.

## 8. Limits of the steps

| What | Limit |
|---|---|
| Description that a step returns | 32,767 characters |
| Summary, status and other short texts that a step returns | 256 characters |
| Labels, transitions and search results | 100 |

An answer larger than `MaxResponseBytes` of the connection, 1 MiB by default, fails the step
([other settings](connections.md#other-settings)).

No step deletes anything, attaches a file, assigns an issue or sets custom fields.

Not tried: a live site, the scopes above, and the setup steps on this page.
