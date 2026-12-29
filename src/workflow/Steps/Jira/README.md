# GoldBull.Workflow.Steps.Jira

Workflow steps that work with Jira Cloud issues and Jira Service Management requests. Every step names a connection of
type `jira`.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Jira
```

## Usage

```csharp
using GoldBull.Workflow.Steps.Jira;

builder.Services.AddConnections(builder.Configuration);
builder.Services.AddWorkflowWorker(worker => worker.AddJiraSteps().AddJiraServiceDeskSteps());
```

The host also registers the connection services with `AddConnections`; it fails at start without them.

The [Jira steps guide](https://saileshbellamkonda.github.io/dotnet-projects/workflow/collaboration-jira.html) describes
the connection, its limits, each step and which calls may repeat.

## Connection

The connection holds the address of the site, and the e-mail address and API token of the account that the steps work as:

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

A token with scopes goes to the gateway of Atlassian with the cloud id of the site. The token of a service account can
be sent as `Bearer`; a token with scopes of a user account is sent as `Basic` with the e-mail address:

```json
"BaseAddress": "https://api.atlassian.com/ex/jira/your-cloud-id/",
"Auth": { "Kind": "Bearer", "Token": "secret:env:JIRA_API_TOKEN" }
```

Without `AllowedSteps`, only the steps of this package may use a connection of this type. With it, only the steps it
names may.

A connection test reads `rest/api/3/myself`, or the path that `TestPath` names.

## Steps

| Step | What it does |
|------|--------------|
| `Jira/CreateIssue` | Creates an issue. |
| `Jira/GetIssue` | Reads an issue. |
| `Jira/UpdateIssue` | Changes the summary, the description or the labels of an issue. |
| `Jira/SearchIssues` | Searches issues with a JQL query, one page at a time. |
| `Jira/AddComment` | Adds a comment to an issue. |
| `Jira/ListTransitions` | Lists the transitions that an issue can make. |
| `Jira/Transition` | Moves an issue through a transition. |
| `JiraServiceDesk/CreateRequest` | Creates a customer request. |
| `JiraServiceDesk/GetRequest` | Reads a customer request. |
| `JiraServiceDesk/AddComment` | Adds a comment to a request, which only agents see unless it is public. |
| `JiraServiceDesk/Transition` | Moves a request through a customer transition. |

On an issue of a service management project, the customer can see a comment that `Jira/AddComment` adds. For an
internal note, use `JiraServiceDesk/AddComment`.

## Text that Jira reads as markup

Every description and comment is plain text. The platform API and the description of a new customer request take it as a
document, so Jira shows it as it is written. A comment of the service desk API is read as wiki markup, so
`JiraServiceDesk/AddComment` escapes it, which is not complete:

- An address stays as it is and becomes a link to where it shows.
- An emoticon without brackets, such as `:D`, and an issue key can be shown as a picture or a link.
- The escaping follows the converter that Atlassian publishes for wiki markup. A site can read markup differently.

The escaped text can hold the invisible character U+2060.

## Behavior

- With an `IdempotencyKey`, `Jira/CreateIssue` gives the issue a label made from the key, and first searches the project
  for an issue with it that the account of the connection created. The issue type needs the Labels field. The search of
  Jira can lag behind a new issue, so a repeat soon after can still create a second one, and so can runs at the same
  time.
- With an `IdempotencyKey`, `Jira/AddComment` looks for its comment among the 100 newest comments of the issue.
- With an `IdempotencyKey`, `JiraServiceDesk/CreateRequest` gives the request a label made from the service desk and
  the key, and returns a request with that label that the account of the connection created. The request type needs the
  field Labels, else the step fails and creates nothing. The search of Jira can lag behind a new request here too.
- `JiraServiceDesk/AddComment` writes the label of an `IdempotencyKey` onto the comment after it added it, as the
  service desk API takes none. A run whose answer was lost in between can add the comment again, as can one whose
  account may not edit its own comments.
- A comment that was to be internal and that Jira shows to the customer fails the step.
- `Jira/Transition` and `JiraServiceDesk/Transition` take the id of a transition or its name. A name that two
  transitions share is refused, and so is one that the issue cannot make from its status.
- A write is sent again only when Jira refuses it for its rate. A delay that the step cannot wait out fails the step
  with the failure property `retryAfterSeconds`.
- A credential that Jira does not take fails the step, also when Jira answers with status 200.
- A secret of the connection that Jira sends back is written as `[redacted]`.
