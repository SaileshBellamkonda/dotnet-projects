# Extending SSH

The libraries are extended the way NetTiller is: a package adds a feature with a verb on the client or server builder or
one of its scopes. The contracts carry bytes, so an implementation needs no .NET key type. There is no plugin manifest or
assembly scanning, so trimming and native AOT keep working.

| Verb | Effect |
|---|---|
| `Use` | selects the one implementation of an exclusive seam, such as a signer, a verifier or a carrier |
| `Add` | registers one more item, such as a cipher, a method, an audit sink or a subsystem |
| `Remove` | takes an item out, built-ins included |
| `Update` | changes settings in place |

The scopes are `ConfigureAlgorithms`, `ConfigureAuthentication`, `ConfigureGovernance`, `ConfigureObservability`,
`ConfigureTransport`, `ConfigureChannels` and `ConfigureForwarding`. Each verb takes the owner's name. A package that adds
a name again changes nothing when the item is equal to the first, and stops the host when it differs. A start-up check
reports every mistake at once. `AddSsh` gives each client or server name a registry of its own.

## Writing an extension

The sample in `samples/Ssh/ThirdPartyExtension` is written the way another company would write one: it references only
`Ssh.Abstractions`, `Ssh.Protocol` and `Ssh.Server` and uses public types only. It adds a cipher, a subsystem, a
forwarding protocol and an audit sink, and with a verb of its own a server middleware.

⚠️ Its cipher has not been reviewed. Do not use it to protect anything.

A verb of a package checks that it was built for the contract it uses, then calls a public verb. The sample's cipher and
audit sink:

```csharp
public static ISshAlgorithmsBuilder AddSampleCipher(this ISshAlgorithmsBuilder scope)
{
    SshFeatureOperations.RequireContract(scope, SampleNames.OWNER, SampleNames.BUILT_FOR_CONTRACT);
    return scope.AddCipher(SampleNames.OWNER, new SampleCipherAlgorithm());
}

public static ISshGovernanceBuilder AddSampleAuditSink(this ISshGovernanceBuilder scope, SampleAuditSink sink)
{
    SshFeatureOperations.RequireContract(scope, SampleNames.OWNER, SampleNames.BUILT_FOR_CONTRACT);
    return scope.AddAuditSink(SampleNames.OWNER, SampleNames.AUDIT_SINK, sink);
}
```

`AddSample` calls all four verbs: `services.AddSsh().AddSample(new SampleAuditSink())`. A sink is registered under a
name, so it can be removed again. `AddSample` does not add the middleware: `AddSampleCommandMiddleware` does. See
[the audit trail](audit.md) for what it receives.

## Algorithms from another library

The package `GoldBull.Ssh.Algorithms.BouncyCastle` adds algorithms that .NET does not provide, on the primitives of
`BouncyCastle.Cryptography` (MIT licence). The SSH formats are written from their specifications, and no SSH code of
that library is used. The primitives are not reviewed by this project. Referencing the package adds nothing on its own:

```csharp
services.AddSsh().ConfigureAlgorithms(algorithms => algorithms.AddBouncyCastleAlgorithms("MyApplication"));
```

| Verb | Adds |
|---|---|
| `AddBouncyCastleAlgorithms` | `curve25519-sha256` (also as `curve25519-sha256@libssh.org`), `diffie-hellman-group14-sha256`, `group16-sha512`, `group18-sha512`, `diffie-hellman-group-exchange-sha256` and `ssh-ed25519` |
| `AddBouncyCastleSha1KeyExchanges` | `diffie-hellman-group14-sha1`, `diffie-hellman-group-exchange-sha1` and `diffie-hellman-group1-sha1`, offered after all others |

- The SHA-1 methods are weak. Use them only to reach a peer that offers nothing better.
- Group exchange takes groups of 2048 to 8192 bits (RFC 8270). A server answers with a group of RFC 3526. The old
  request of RFC 4419 section 5 is not answered.
- Ed25519 private keys are read from PKCS#8 files, encrypted or not; `SshEd25519KeyType.Generate` makes one. The
  OpenSSH private key format is not read.

`samples/Ssh/BouncyCastleAlgorithms` shows the same from outside the product: it plugs `chacha20-poly1305` in through
the public contracts.

A custom implementation takes the same path: implement the contract (`ISshKeyExchangeAlgorithm`, `ISshKeyType`,
`ISshPublicKeyAlgorithm`, `ISshCipherAlgorithm` or `ISshMacAlgorithm`) and register it with the matching `Add` verb.

⚠️ This is sample code, not reviewed cryptography. Review it before you rely on it.

A key exchange method sends its messages into a queue of the connection: `SendAsync` does not wait until a message is
written. More than 1024 waiting writes end the connection with a protocol error, although the peer behaves. A method
with many messages therefore receives from the peer in between and never sends anything near 1024 in a row.

## Middleware

Middleware run around what is asked of a client or a server, as ASP.NET Core middleware run around a request: the
built-in checks first, then yours, then what records the request or does it. A middleware can only refuse or observe. It
is not called for what a built-in check refused, and it cannot change a request.

A server middleware implements `ISshServerMiddleware<TContext>` (`Ssh.Server.Abstractions`), a client middleware
`ISshClientMiddleware<TContext>` (`Ssh.Client.Abstractions`). The context type says what it handles. To refuse, return
without calling `next`.

```csharp
using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Server.Middleware;

public sealed class CommandGuard : ISshServerMiddleware<SshCommandMiddlewareContext>
{
    public async ValueTask InvokeAsync(
        SshCommandMiddlewareContext context,
        SshMiddlewareNext<SshCommandMiddlewareContext> next,
        CancellationToken cancellationToken = default)
    {
        // A reporting account runs commands without a terminal only.
        if (context.User.UserName == "reporting" && context.Terminal is not null)
        {
            return;
        }

        await next(context, cancellationToken);
    }
}
```

`Command` is what runs: where a key sets a command, it is that command and `Forced` is set.

### What a middleware can handle

| Server context | Asked about |
|---|---|
| `SshConnectionMiddlewareContext` | a connection that passed the address checks |
| `SshLoginMiddlewareContext` | a login whose credentials and policies allow it |
| `SshCommandMiddlewareContext` | a command |
| `SshShellMiddlewareContext` | a shell |
| `SshSubsystemMiddlewareContext` | a subsystem, `sftp` included |
| `SshForwardingMiddlewareContext` | a forwarding to connect or listen, agent and X11 included |
| `SshResumeMiddlewareContext` | an attach to a session that resume holds |
| `SshRequestMiddlewareContext` | any request; alone for custom channels and requests |
| `SshSftpMiddlewareContext` | a path an SFTP request uses (🧪 experimental) |
| `SshServerContext` | everything above |

| Client context | Asked about |
|---|---|
| `SshConnectMiddlewareContext` | a connect, with the jump host number and call home |
| `SshClientCommandMiddlewareContext` | a command |
| `SshClientShellMiddlewareContext` | a shell |
| `SshClientSubsystemMiddlewareContext` | a subsystem |
| `SshClientForwardingMiddlewareContext` | a forwarding |
| `SshOperationMiddlewareContext` | any of the four above; alone for custom channel opens |
| `SshSftpClientMiddlewareContext` | an SFTP operation (🧪 experimental) |
| `SshClientContext` | everything above |

A middleware over a base context runs for all that derive from it, so one over `SshServerContext` sees connections,
logins, requests and SFTP paths. A class implements the interface once for each context it handles, and never for both a
context and its base.

### Items

`context.Items` is a bag for one connection that carries facts from an earlier stage to a later one. It is safe for use
from several threads, and the built-in checks never read it. Do not put secrets in it.

```csharp
public sealed class Audience : ISshServerMiddleware<SshLoginMiddlewareContext>, ISshServerMiddleware<SshCommandMiddlewareContext>
{
    private static readonly object Key = new();

    public async ValueTask InvokeAsync(
        SshLoginMiddlewareContext context,
        SshMiddlewareNext<SshLoginMiddlewareContext> next,
        CancellationToken cancellationToken = default)
    {
        context.Items.Set(Key, context.Methods.Contains("publickey"));
        await next(context, cancellationToken);
    }

    public async ValueTask InvokeAsync(
        SshCommandMiddlewareContext context,
        SshMiddlewareNext<SshCommandMiddlewareContext> next,
        CancellationToken cancellationToken = default)
    {
        if (context.Items.TryGetValue(Key, out object? byKey) && byKey is true)
        {
            await next(context, cancellationToken);
        }
    }
}
```

### Registering and ordering

An application orders middleware with `UseMiddleware`. `For<TContext>` is a block for one context, `ForAll` the block of
the base context. `Use<T>()` registers a class and places it; the class is taken from the container or built with it.

```csharp
server.UseMiddleware(pipeline => pipeline
    .ForAll(all => all.Use<SessionLogging>())
    .For<SshCommandMiddlewareContext>(commands => commands
        .Use<CommandGuard>()
        .Use("contoso/audit-tag")));
```

A package registers under its owner and a name, which `Use("contoso/audit-tag")` places, and an application can remove:

```csharp
server.AddMiddleware("contoso", "audit-tag", new AuditTag());
server.AddMiddleware("contoso", "limits", provider => new Limits(provider.GetService<TimeProvider>() ?? TimeProvider.System));
server.RemoveMiddleware("contoso", "limits");
```

`AddMiddleware`, `RemoveMiddleware` and `UseMiddleware` are on the client builder too.

For one request the order is: the blocks that match its context, in the order declared, then every registration that no
matching block placed, in the order registered. The host does not start when a block names something that is not
registered or does not handle its context, when a middleware would run twice, or when one handles no context the host
knows. A middleware is one instance for all connections, so make it safe for concurrent use.

The order of connection, login and command is that of the protocol and cannot be changed.

### How a middleware refuses

- Returning without calling `next` refuses. So does a throw or a time limit before `next`.
- Always await `next`, and pass it the context you were given. A second call throws.
- A throw after `next` returned is only logged.

A server gives a middleware of a request, a forwarding, an attach or an SFTP path 30 seconds,
`SshServerOptions.MiddlewareTimeLimit`, not counting the time inside `next`:

```csharp
server.UpdateServerOptions("my-app", options => options.MiddlewareTimeLimit = TimeSpan.FromSeconds(10));
```

A connection middleware has `HandshakeTimeout` and a login middleware the time limit of authentication. A client has no
limit of its own: the cancellation token of the call bounds its middleware.

On the server, `next` of a command or a shell returns once the program has started, not when it ends. A login middleware
has nothing behind it, so its `next` does nothing. With [operating system accounts](accounts.md) the middleware run in
the server's process, and for a request that the network process serves, `next` returns when the server's process
accepts it.

### What a refusal looks like

The server records `policy-decision` Denied, or `connection` Denied for a connection, with the property `middleware`
naming which one refused. The client of that server sees what any refusal looks like: a closed connection, a failed
login, a failed request, `SshChannelOpenException` with `AdministrativelyProhibited` or an SFTP permission error. A
refused attach leaves the held session.

A client middleware's refusal is recorded as the Denied event of what was asked, with the same property:

| Refused | The caller gets |
|---|---|
| a connect | `SshClientMiddlewareRefusedException`, not retried by the pool or a resumable session |
| an operation | `SshChannelOpenException`, `AdministrativelyProhibited`, with that exception inside |
| an SFTP operation | `SshSftpException`, `PermissionDenied`, with that exception inside |
| an SFTP transfer | `SshSftpTransferException` around the `SshSftpException` |

### What middleware do not see

- ⚠️ An interactive shell is judged when it starts, not command by command. The bytes of channels, forwardings included,
  are not filtered.
- There is no middleware for the identification line, key exchange, the host key check or packets.
- SFTP reads, writes and close on an open file are not asked. The open is.
- On the client, the agent and X11 requests of a session, what connection hooks, keepalive and host key rotation send,
  and a `streamlocal` listen request sent by hand without a registered forwarding protocol are not asked. A forwarding of
  a Unix socket is reported as `Other`, not as its own kind.
- A session that resume attaches again asks the connect middleware for its new connection and no operation middleware.
- ⚠️ A separated server without operating system accounts, a mode for tests, runs no SFTP middleware and none for agent,
  X11 or another forwarding that a session asks for.

## Checking a plug-in

`Ssh.Testing` holds contract scenario sets: the checks every implementation of a contract passes. Each scenario has a
`Name`, the `Clause` it checks and `RunAsync`, so any test framework can run them.

| Set | Subject |
|---|---|
| `SshCipherContractScenarios.All` | an `ISshCipherAlgorithm` |
| `SshMacContractScenarios.All` | an `ISshMacAlgorithm` |
| `SshKeyExchangeContractScenarios.All` | an `ISshKeyExchangeAlgorithm`, run with both sides in memory |
| `SshAuditSinkContractScenarios.All` | an `ISshAuditSink`, through an `ISshAuditSinkContractHarness` |

```csharp
foreach (SshContractScenario<ISshCipherAlgorithm> scenario in SshCipherContractScenarios.All)
{
    await scenario.RunAsync(new SampleCipherAlgorithm(), cancellationToken);
}
```

A scenario that does not apply to what it is given passes. The scenarios cannot tell whether a cipher or MAC computes
what its specification says: check that with the specification's test vectors.

`Ssh.Testing` also has test doubles: `SshFakeServer` answers commands and password logins from a script and is reached in
memory, `SshFakeClient` sends the messages a test gives it, and `SshTestLink` is an in-memory connection that can
fragment, delay or cut.

`SshFakeServer.StartAsync` takes an optional `configure` that adds to the server, such as middleware under test:

```csharp
await using SshFakeServer server = await SshFakeServer.StartAsync(
    configure: builder => builder.AddMiddleware("tests", "guard", new CommandGuard()),
    cancellationToken: cancellationToken);
```

It comes before the cancellation token, so pass the token by name.
