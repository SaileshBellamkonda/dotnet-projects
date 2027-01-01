# SSH middleware sample

Middleware of an application around what a server and a client are asked, as described in
[Extending SSH](../../../docs/guide/ssh/extensibility.md#middleware).

| Side | Middleware | Context | Does |
|---|---|---|---|
| server | `ServerLog` | `SshServerContext` | logs connections, logins and requests |
| server | `CommandGuard` | `SshCommandMiddlewareContext` | refuses `rm` |
| server | `CommandLimit` | `SshCommandMiddlewareContext` | lets each user run three commands |
| client | `ClientLog` | `SshClientContext` | logs connects and operations |
| client | `ShutdownGuard` | `SshClientCommandMiddlewareContext` | refuses `shutdown` before it is sent |

An audit sink on each side shows the refusals: a denied event whose property `middleware` names who refused.
`CommandLimit` is registered under the name `sample/command-limit` and placed by it; the others are placed by type.

```bash
dotnet run --project samples/Ssh/Middleware
```

The program ends by itself and exits with 0 when everything held.
