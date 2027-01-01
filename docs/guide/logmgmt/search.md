# LogMgmt: searching log entries

`GoldBull.LogMgmt.Api` is a library of REST routes that search and read the stored entries. A host adds it to an ASP.NET
Core application, its own or the one that runs the log service. Every request is restricted to the applications the
caller may read, redacted and recorded before an entry is returned.

- [1. Registration](#1-registration)
- [2. Who may read what](#2-who-may-read-what)
- [3. Searching](#3-searching)
- [4. Redaction](#4-redaction)
- [5. The query audit](#5-the-query-audit)
- [6. The client](#6-the-client)

## 1. Registration

The routes need the `logging` schema at version 2: see [logging script 00002](../database-setup.md#logging-script-00002-search),
which also covers a table that already holds many entries.

The host registers its own authentication, the PostgreSQL stores, an authorizer and the API, then maps the routes:

```csharp
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
builder.Services.AddLogManagementPostgreSqlQuery();
builder.Services.AddAuthentication().AddJwtBearer();
builder.Services.AddScoped<ILogQueryAuthorizer, TeamLogQueryAuthorizer>();
builder.Services.AddLogMgmtApi(new LogMgmtApiOptions(), builder.Environment);

WebApplication app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.MapLogMgmtApi();
```

`MapLogMgmtApi` throws when no `ILogQueryAuthorizer`, `ILogQueryRepository` or `ILogQueryAuditStore` is registered. It
returns the route group, for a host that adds rate limiting or CORS to it.

`AddLogManagementPostgreSqlQuery` takes the same service keys as the write store, and a `statementTimeout` (30 seconds by
default) after which the server cancels a statement of a search and the request fails.

`samples/Web/GrpcTest` hosts the routes next to the log service. Its authentication (one configured key in an
`x-search-key` header) and its authorizer are samples and not fit for production.

## 2. Who may read what

**The authorizer** says which applications a caller may read. It runs once per request:

```csharp
internal sealed class TeamLogQueryAuthorizer(ITeamDirectory teams) : ILogQueryAuthorizer
{
    public async Task<LogQueryAccess> GetAccessAsync(ClaimsPrincipal caller, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<Guid> applications = await teams.ApplicationsOfAsync(caller, cancellationToken);

        return LogQueryAccess.To(applications);
    }
}
```

It returns `LogQueryAccess.All`, `LogQueryAccess.None` or `LogQueryAccess.To(ids)`. A search covers the applications the
request names, less those the caller may not read; an entry of another application answers a read by id with `404`.

**The policies** decide what a caller may do. Each needs a scope of its own name in a `scope` or `scp` claim:

| Policy | Allows |
|---|---|
| `logmgmt.read` | Searching and reading entries |
| `logmgmt.read.sensitive` | Seeing and searching exception text, and filtering on masked property keys |
| `logmgmt.holds` | [Legal holds and the partition list](retention.md#4-legal-holds), together with `logmgmt.read` |

`PolicyScopes` changes the scope of a policy, for example `options.PolicyScopes["logmgmt.read"] = "logs"`. A name that is
no policy, or a value that is not one scope, stops the start. `DisableAuthorization` lets every caller pass both
policies; it is refused outside the Development environment.

## 3. Searching

| Route | Does |
|---|---|
| `POST /logmgmt/v1/logs/search` | Returns one page of the entries that match the body |
| `GET /logmgmt/v1/logs/{id}?timestamp=` | Returns one entry. Both values come from a search result |

The body of a search. Only `from` and `to` are required, and every filter given has to match:

| Member | Meaning |
|---|---|
| `from`, `to` | The time range, `from` included and `to` excluded. At most `MaximumRange`, 31 days by default |
| `applicationIds` | Applications to search, at most 1000. Without it, every application the caller may read |
| `minimumLevel` | `Trace`, `Debug`, `Information`, `Warning`, `Error` or `Critical`, with that casing |
| `traceId`, `spanId` | Exact values, at most 127 and 63 characters |
| `text` | Words to find, at most 1000 characters |
| `properties` | At most 8 properties an entry must have, each with exactly that value |
| `hasException` | `true` for entries with exception details, `false` for entries without |
| `pageSize` | 100 by default, at most 500 |
| `cursor` | The `nextCursor` of the previous page |

`text` matches whole words without regard to case and without stemming. A quoted part is a phrase, `or` separates
alternatives and a leading `-` excludes a word. The message is searched; the exception text too for a caller with
`logmgmt.read.sensitive`.

**Paging.** The entries are newest first. While the answer has a `nextCursor`, send the same search again with it; the
end is reached when it is absent. A page can be short, or empty, and still carry a cursor (see
[section 4](#4-redaction)). A cursor belongs to one search: with another filter, or for a caller who may read other
applications, it is refused. The page size may change from page to page.

An invalid search, or a filter on a masked key without the right, answers `400`. A caller who is not authenticated gets
`401`, one without the scope `403`. The answers carry `Cache-Control: no-store`.

## 4. Redaction

Redaction happens when entries are read. The stored entries are not changed.

| Setting of `options.Redaction` | Default | Effect |
|---|---|---|
| `MaskedPropertyKeys` | `password`, `secret`, `token`, `authorization`, `apikey`, `api_key`, `api-key`, `api key`, `cookie` | Their values read as `***`, whatever the casing of the key: in the properties, and wherever the same entry repeats them in its message or exception text |
| `Patterns` | none | Every match in a message or an exception text reads as `***`, for every caller |
| `PatternTimeout` | 100 ms | When a pattern takes longer on one text, the whole text reads as `***` |
| `ShowMaskedPropertiesToSensitiveReaders` | `false` | Callers with `logmgmt.read.sensitive` see the values of the masked keys |

A caller without `logmgmt.read.sensitive` gets no exception text, and may not filter on a masked key.

Patterns are .NET regular expressions that have to work without backtracking, so backreferences and lookarounds are
refused when the host starts; `(?i)` ignores case. The options are set in code. A host with other rules registers its own
`ILogRedactor` before `AddLogMgmtApi`.

**What a text search costs without the right.** The full-text index holds the stored messages. Searching it for a
caller without `logmgmt.read.sensitive` would tell them whether a guessed word is in a masked part. As long as a key or a
pattern is configured, which the default keys are, such a search therefore does not use the index: it reads the entries that match the other filters, newest first, redacts
them and matches the text against the redacted messages. One request examines at most 5000 entries. It can so return a
short or empty page with a cursor, and finding a rare word in a large range takes many requests. Narrow the time range and
the other filters. Callers with the right search through the index, and so does every caller when
`MaskedPropertyKeys` and `Patterns` are both empty.

**Limits of redaction.**

- It hides what the keys and patterns name, and nothing else. Keeping secrets out of logs is still the sending
  application's work.
- Keys are compared whole: `password` does not mask `db_password`, and a property that holds an object with such a
  member is not looked into.
- A value is found in a message or exception text as it was stored, also with its quotes escaped and when it was cut at
  ingest, down to its first four characters. A value written in another form, encoded or reformatted, stays readable.
- Patterns are applied to messages and exception text, not to property values, trace ids or span ids.
- `hasException` tells every caller whether an entry has exception details.
- Callers with `logmgmt.read.sensitive` search the stored text, so they can learn about masked parts of a message.
- Only the values of the same entry are masked: a secret that another entry holds as a property is not known.

## 5. The query audit

Every search and every read by id is recorded in `logging.query_audit` before the answer is sent: the caller, what was
asked and the number of entries returned. The filter is kept with the search text and with the applications the request
named, also those the caller may not read; a request that names none is recorded with the applications it searched.
The value of a masked key is recorded as `***`, and so is the cursor of such a search. A search text is kept as it was
typed. A request that is refused (`400`, `401`, `403`) is not recorded. When the record cannot be written, the
request fails with `500` and returns no entry.

The caller is named by the `sub` claim, else by the name identifier, the identity name or the client id. A caller with
none of these is refused with `403`. A name longer than 255 characters is cut and ends with a hash of the whole name.

The table refuses updates, deletes and truncation; its owner can still disable or drop the triggers that do so. The
audit has no retention: nothing removes its rows. Plan its size, and remember that it holds the search texts and
property values that callers asked for.

## 6. The client

`GoldBull.LogMgmt.Api.Client` is a typed client of the two routes:

```csharp
builder.Services.AddLogMgmtApiClient(new Uri("https://logs.example.com"))
    .AddHttpMessageHandler<TokenHandler>();
```

It attaches no credential of its own; add the handler that does. A path on the address is kept in front of the routes.

```csharp
ILogSearchApiClient logs = services.GetRequiredService<ILogSearchApiClient>();
ApiResponse<LogPageResponse> page = await logs.SearchAsync(
    new LogSearchRequest { From = DateTimeOffset.UtcNow.AddDays(-1), To = DateTimeOffset.UtcNow, Text = "timeout" });
```
