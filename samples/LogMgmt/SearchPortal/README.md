# SearchPortal

The log search routes and the search screens in one host, with two made-up users who may read different things, and the
audit of what they searched. See [searching log entries](../../../docs/guide/logmgmt/search.md) and
[the search screen](../../../docs/guide/logmgmt/search-screen.md).

## Run

The sign-in has no password, so the sample runs only in Development and on loopback addresses. It needs a container engine
unless you give a database with the schema applied (`Sample:PostgreSql:ConnectionString`).

```bash
dotnet run --project samples/LogMgmt/SearchPortal -- --environment Development
```

Open the address it prints (`http://127.0.0.1:5090/sample/sign-in` by default) and sign in. With a container the database
starts with three made-up entries.

| User | Applications | Exception details | Audit and holds |
|---|---|---|---|
| Alice | all | yes | yes |
| Bob | shop only | no | no |

## What you see

- The search screen at `/logs`: Alice finds the three entries, Bob the two of the shop, without the exception.
- `/sample/audit`, signed in as Alice: who searched, with which filter, and how many entries they got. The log API has no
  route for the audit; the sample reads the table itself. Bob gets `403`.

The sign-in here stands in for OpenID Connect, where the UI shell forwards the signed-in user's token to the API. Do not
copy it into an application.
