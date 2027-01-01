# SSH middleware

The client and the server each run the middleware of an application around what is asked of them, as ASP.NET Core does
with a request. A request passes the built-in checks first, then the custom middleware, then what records it or does it.
This is a design of our own: no RFC or draft defines it. How to register middleware is in
[the usage guide](../../guide/ssh/extensibility.md#middleware).

## What it can and cannot do

A custom middleware refuses or observes. It cannot allow what a built-in check refused, because it is not called then,
and it cannot change a request: the contexts are read only and hold no channel, carrier or stream.

There is no middleware for the identification line, key exchange, the host key check or packets, and none that sees the
bytes of a channel. There is no context for algorithms, signers, signatures, certificates, host keys, carriers (which
have [their own layers](../../guide/ssh/carriers.md)), recording, audit sinks, automation, server administration (it has
its own authorizer) or public key management (it has its own access policy).

## Contracts

There is one interface for each side, `ISshServerMiddleware<TContext>` in `Ssh.Server.Abstractions` and
`ISshClientMiddleware<TContext>` in `Ssh.Client.Abstractions`. The context type is the category. A class implements the
interface once for each context it handles. `SshMiddlewareNext<TContext>`, `SshMiddlewareItems`, `SshForwardingKind` and
`SshMiddlewareOutcome` are in `Ssh.Abstractions`.

A middleware over a base context runs for every context derived from it. Over `SshServerContext` that includes
connections and SFTP paths.

| Server context | Derives from | Carries |
|---|---|---|
| `SshServerContext` | nothing | server name, endpoints, items |
| `SshConnectionMiddlewareContext` | server | nothing more |
| `SshRequestMiddlewareContext` | server | kind, user, name |
| `SshLoginMiddlewareContext` | request | methods |
| `SshCommandMiddlewareContext` | request | the command that runs, forced or not, terminal |
| `SshShellMiddlewareContext` | request | terminal, environment |
| `SshSubsystemMiddlewareContext` | request | subsystem name, `sftp` included |
| `SshForwardingMiddlewareContext` | request | kind, direction, target |
| `SshResumeMiddlewareContext` | request | the held session |
| `SshSftpMiddlewareContext` | server | user, operation, path |

A custom channel open, a custom request and a request such as `pty-req`, `env`, `window-change` or `signal` use
`SshRequestMiddlewareContext` as it is.

| Client context | Derives from | Carries |
|---|---|---|
| `SshClientContext` | nothing | client name, identity, items |
| `SshConnectMiddlewareContext` | client | hop, call home |
| `SshOperationMiddlewareContext` | client | kind, channel type |
| `SshClientCommandMiddlewareContext` | operation | command, terminal |
| `SshClientShellMiddlewareContext` | operation | terminal |
| `SshClientSubsystemMiddlewareContext` | operation | subsystem name |
| `SshClientForwardingMiddlewareContext` | operation | forwarding kind, direction, target |
| `SshSftpClientMiddlewareContext` | client | operation, paths, extension name |

The two SFTP contexts live in `Ssh.Sftp.Server` and `Ssh.Sftp.Client`, which are experimental, so no stable assembly
names them. Those libraries register their context with `AddMiddlewareContext<TContext>` and run it through
`ISshServerMiddlewareSlot` or `ISshClientMiddlewareSlot`, which a library of an application can use in the same way.

## Pipelines

Each runs once for each occurrence, never for a packet. A built-in check applies to the requests it applies to on its
own; only the custom step is common to all.

| Server pipeline | Custom runs after | and before | Time limit |
|---|---|---|---|
| Connection | carrier layers, address checks, guard | the `connection` event | `HandshakeTimeout`, its own |
| Login | credentials, `AuthorizeLogin` | account session, `authentication` event | that of authentication |
| Channel, request, subsystem | drain, key restrictions, policies, approval | allow event, recorder, handler | `MiddlewareTimeLimit` |
| Forced command | both judgements | `command` event | `MiddlewareTimeLimit` |
| Forwarding connect or listen | key restrictions, policies, approval | dial or listen | `MiddlewareTimeLimit` |
| Resume attach | every judgement | switch and accept | `MiddlewareTimeLimit` |
| SFTP path | path policies, approval | decision and file events | `MiddlewareTimeLimit` |

| Client pipeline | Custom runs after | and before |
|---|---|---|
| Connect | local lookups | audit demand, carrier open |
| Call home | key exchange, host key check | authentication |
| Operation | the channel type is known | audit demand, send |
| SFTP operation | argument checks | first packet |

The client has no time limit of its own: the cancellation token of the caller bounds its middleware.

Custom middleware run once for each request of a client. With a command that a key sets, the command context holds what
runs. An attach is asked once, not once for each judgement. A forwarding that a session channel asks for, such as agent
or X11 forwarding, reaches the forwarding context and no request context.

Only what the built-in checks judge and allow reaches request middleware. Cancelling a remote forwarding and a request
that nothing handles do not.

A login middleware has nothing behind it: its `next` does nothing, and the login is recorded after the pipeline. Where
the server runs a network process, `next` of a request that a handler in that process serves returns when the monitor
accepts it, not when the handler has answered. `next` of a command or a shell returns when the program has started, not
when it ends.

## Registration and order

A package registers a middleware with `AddMiddleware(owner, name, instance or factory)` and takes it out with
`RemoveMiddleware`, one pair for each side. An application orders them with `UseMiddleware`, whose blocks are each for one
context type: `ForAll` for the base context, `For<TContext>` for any other. In a block, `Use<T>()` registers a class and
places it, and `Use("owner/name")` places a registration.

For one context the order is: the matching blocks in declared order with their entries in order, then the registrations
no matching block placed, in registration order. `UseMiddleware` may be called more than once and the blocks append.

The host does not start when

- a block places a name that nothing registers, or a middleware that does not handle the context of the block,
- a middleware is placed twice in blocks that overlap,
- a class handles both a context and one of its base contexts,
- a class is placed by its type and registered by name too,
- a registration handles no context the host knows, such as an SFTP context without the SFTP server or client, or
- the factory of a registration throws.

A middleware is one instance for all connections, so it has to be safe to call from several at once. Matching is a type
test in generic code, so no reflection scans for middleware and native AOT works.

The order across pipelines (connection, then login, then command) is that of the protocol and cannot be changed.
`context.Items` carries facts from an earlier stage to a later one of the same connection. It is safe for use from
several threads, and no built-in check reads it.

## Rules of a run

- A middleware refuses by returning without calling `next`.
- A throw, a time limit or a cancelled token before `next` refuses too.
- Returning without awaiting `next` can refuse the request, so await it.
- `next` takes the context the middleware was given. A second call throws, and so does a call after a refusal.
- A throw after `next` returned is logged and changes nothing. A failure of what `next` runs reaches the caller.
- The time limit does not count the time spent inside `next`.

The runner is `SshMiddlewarePipeline<TContext>` in `Ssh.Protocol`.

## Refusals

On the server a refusal is a `policy-decision` event with the outcome Denied and the property `middleware`, which names
it. A refused login has the action `login`, a refused forwarding `forward-listen` or `forward-connect`, and a refused
connection is a `connection` Denied event with the same property. A refusal of a connection does not count against the
attempt guard. No event that allows the refused request precedes its denial. A refused channel open or forwarding reaches
the client as `AdministrativelyProhibited`, and a refused attach is "not approved", so the held session stays.

On the client the event is the Denied form of the one the request would have had (`connection`, `channel`, `command`,
`subsystem`, `forwarding` or `file-operation`), with the same property. A refused connect throws
`SshClientMiddlewareRefusedException`. A refused operation throws `SshChannelOpenException` with
`AdministrativelyProhibited` and that exception inside, and a refused SFTP operation an `SshSftpException` with
`PermissionDenied` and that exception inside (`SshSftpTransferException` around it for a transfer). The pool and a
resumable session do not retry a refused connect.

A broker that asks its own client records its allow event first. When the middleware of that client then refuse, the
broker records a denial after it.

## Network process

Where the server runs [a network process](separation.md), middleware run in the monitor only. The network process runs
none. A server with operating system accounts is always separated, and its SFTP middleware run in the monitor too.

## Checks that came with the pipelines

- A server that drains refuses requests to listen on a TCP address or a Unix socket.
- Agent and X11 forwarding are judged by the forwarding policies, held for the approver where a policy says so, and
  recorded. Their handlers describe the forwarding through `ISshServerForwardingRequestHandler` and ask no policy.
- A connection is not ended as idle while a decision about a channel or request is pending, for at most
  `ApprovalTimeout`.

## Limits

- An interactive shell is judged when it starts. What is typed into it cannot be judged command by command.
- The bytes of channels, forwardings included, are not filtered.
- Replies to global requests keep their order, as RFC 4254 section 4 requires, so a waiting decision delays the replies
  behind it, keepalive replies among them.
- An idle connection with a pending decision ends after at most the idle timeout plus one approval timeout. Two approvals
  on one request can exceed that.
- A drain refuses listen requests of TCP and Unix socket forwarding only. Agent and X11 requests are not refused.
- On the client, the agent and X11 requests of a session, the requests of connection hooks, keepalive, host key rotation
  and a hand-sent `streamlocal` listen request without a registered forwarding protocol are not judged.
- The client has no forwarding kind for Unix sockets: it reports `Tcp` or `Other`.
- A session that resume attaches again on the client runs no operation middleware. The new connection runs connect
  middleware.
- SFTP reads, writes and close on an open handle are not asked, on either side. The open was.
- A folder upload whose final rename a client middleware refuses leaves the `.partial` file on the server.
- A separated server without operating system accounts is for tests only. It runs no SFTP middleware and no forwarding
  middleware for agent, X11 or another forwarding that a session channel asks for.
- A reload that drops a middleware succeeds and logs warning 18229, which names it.
- A brokered client name that has middleware stops the host at start. Register them on the broker's own client.

## Log events

| Event id | Says |
|---|---|
| 18160 | a middleware failed before `next`, so the request is refused |
| 18161 | a middleware failed after `next` |
| 18162 | a middleware did not finish within the time limit |
| 18229 | a reload drops middleware |

## Test cases

The cases are in `test-cases/`, pages `middleware-00001` to `middleware-00008`, listed in the
[docs index](../../README.md#ssh-test-cases).
