# LogMgmt: the search screen

`GoldBull.LogMgmt.Ui` adds a log search screen to a Blazor user interface. It calls the
[search API](search.md), which decides what each user may read.

- [1. Registration](#1-registration)
- [2. Permissions](#2-permissions)
- [3. The screen](#3-the-screen)
- [4. Sample](#4-sample)

## 1. Registration

```csharp
builder.Services.AddLogMgmtUi(builder.Configuration);
```

| Setting | Meaning |
|---|---|
| `LogMgmtApi:BaseAddress` | The address of the log API as the server reaches it. Required outside the browser |
| `LogMgmtApi:Scopes` | The scopes a token for the API has to carry, separated by spaces |
| `LogMgmtApi:Resource` | The resource such a token is issued for, where the identity provider needs one |

A shell built with `AddUiShell` and `AddUiShellServer` supplies the sign-in, the credential for the API, the router, the
navigation and the style sheets. A host of its own supplies them by hand: see
[shell, sign-in, modules and theming](../ui/shell-sign-in-modules-and-theming.md), and link
`_content/GoldBull.LogMgmt.Ui/logmgmt-ui.css`. When pages run in the browser, call `AddLogMgmtUi` in the browser project
too.

Behind OpenID Connect, a host whose screens call more than one API has to give each its own scopes or resource, or it
does not start: set `LogMgmtApi:Scopes` or `LogMgmtApi:Resource`, and the same for the other APIs.

## 2. Permissions

The module has the id `logmgmt` and two permissions, `ui.search` and `ui.retention`, which its navigation entries need.
Every signed-in user holds them, because the API has no route that says what a user may do. The API protects the data: a
user without the `logmgmt.read` policy (and, for holds, `logmgmt.holds`) sees "Access denied", and only the applications
the user may read are searched.

## 3. The screen

The screen is at `logs`. Times are entered and shown in UTC, and the first search covers the last 24 hours. The filters
are the time range, the lowest level, application ids, a trace id, a text and properties.

The address keeps the filters, so that a search can be bookmarked. It leaves out the text and the properties, which can
hold what should not stay in a browser history or an access log.

Every search is recorded in the query audit of the API, the first one included. A next page is read on request. A page
with few entries can say that the range is not searched to its end: see
[what a text search costs](search.md#4-redaction).

Choosing an entry shows all its fields and, for an entry with a trace id, the entries of that trace within the searched
range. Log text is always shown as text, never as markup.

The page at `logs/retention` lists the legal holds and the monthly partitions, and places and releases holds, asking for a
reason before a release. It marks months without a search index and shows the command that builds it. It needs an API
with [retention](retention.md); without one it says so.

## 4. Sample

`samples/Ui/CustomHost` hosts the screen under its development sign-in and calls the API of `samples/Web/GrpcTest`, at
`LogMgmtApi:BaseAddress`. Start
the gRPC sample with its database, then the host, and open `logs`. The key the host sends to the API is a placeholder of
the two samples and not a way to protect a real one.
