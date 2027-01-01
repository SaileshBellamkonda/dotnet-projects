# ConsoleHost

A host of your own with the [OpsRotaPlus screens](../../../docs/guide/opsrotaplus/console.md): the REST API, the screens
in a UI shell, a workflow worker that tells people about hand-overs, and a seeded rota.

## What it shows

- How the screens join a host: `AddUiShell`, `AddUiShellServer` and `AddOpsRotaPlusUi`, with the API in the same process.
- A hand-over: you put a colleague on call in your place, and they are told. The sample writes the e-mail to its log.
- A calendar feed of your shifts, which a calendar program reads without signing in.
- A development sign-in that stands in for an identity provider.

## The sign-in is for development only

Everybody who reaches the sample is signed in as one user, `Developer`, with every scope. The screens call the API with a
key that the process makes up at each start. The sample therefore starts in the Development environment only and listens
on a loopback address only.

A real host signs people in with OpenID Connect and the API checks their access tokens, as the
[on-call service](../../../docs/guide/opsrotaplus/service.md#access) does. `DevelopmentAccess.cs` holds everything that
you would remove.

## How to run

With a container engine (Docker or a compatible one), from the root of the repository:

```bash
dotnet run --project samples/OpsRotaPlus/ConsoleHost
```

Then open `http://localhost:5290/opsrotaplus`. Ctrl+C stops the host and removes the container.

| Setting | What it does | Default |
|---|---|---|
| `Sample:Url` | where the sample listens; a loopback http address | `http://localhost:5290` |
| `Sample:PostgreSql:ConnectionString` | a database of your own, with the `core`, `opsrotaplus` and `workflow` scripts applied ([Database setup](../../../docs/guide/database-setup.md)) | a container |
| `Sample:PublicBaseAddress` | the https address that calendar feeds are handed out under | `https://rota.example.invalid` |

A database you name is not changed by any script. The rota is written once: a database that already has the user
`development` is left as it is, and its shifts end a week after they were written.

## What you see

1. **On call** shows `Platform on call` with you on shift.
2. **Schedule**: hand over your shift to Asha Rao. The list of who is on call changes, and the log shows the e-mail that
   Asha would get.
3. **Calendar feeds**: create a feed of your own shifts. The address starts with the public address, which here leads
   nowhere: put `http://localhost:5290` in place of `https://rota.example.invalid` to fetch it.
