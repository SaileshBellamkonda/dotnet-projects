# SSH server

`Ssh.Server` hosts an SSH server inside a .NET host. `AddSshServer` registers it as an `IHostedService`, so it starts
and stops with the host. Stopping accepts no further connection, waits for the open ones until the stop token is
cancelled and then disconnects them.

## A server with public key login

```csharp
ISshPrivateKey hostKey = SshPrivateKeyFile.Parse(keyText, registry, passphrase);

services.AddSshServer()
    .AddHostKey("my-app", "host", hostKey)
    .UpdateListenOptions("my-app", options => options.Port = 2222)
    .ConfigureAuthentication(authentication => authentication.UseAuthorizedKeyStore(
        "my-app",
        new SshAuthorizedKeysFile("/etc/my-app/authorized_keys")))
    .AddAccessPolicy("my-app", "rules", options => options.Sessions.Add(new SshSessionAccessRule
    {
        Effect = SshAccessRuleEffect.Allow,
        Kind = SshSessionAccessKind.Login,
        UserName = "deploy",
    }))
    .UseTerminalHandler("my-app");
```

`"my-app"` is the owner that each verb records, so that a mistake can be traced to who made it. `registry` is the
`ISshRegistry` of a container that called `AddSsh`. Without a `UpdateListenOptions` call the server listens on port 22
of every address of the host.

`AddHostKeyFile("my-app", "host", "/etc/my-app/host_key", passphrase)` adds a host key from a private key file in place
of a signer you read yourself; the passphrase is left out for an unencrypted file. A server with
[operating system accounts](accounts.md#files-that-root-alone-may-change) checks the owner, the rights and the folders
of such a file before it starts.

The server refuses whatever nothing allows:

- A server lets nobody log in until an authorization policy allows it. Every registered policy is asked, and a denial
  wins.
- Without an authentication policy, one method that passes is enough, and a method passes only when its verifier
  accepts the credential. `UsePublicKeyVerifier`, `UsePasswordVerifier`, `UseHostBasedVerifier` and
  `UseInteractiveAuthenticator` select the verifiers.
- Root and members of the administrators cannot log in unless `SshServerOptions.AllowAdministratorLogin` is set.
  Set it with `UpdateServerOptions`.

## What a session can run

| Verb | Selects |
|---|---|
| `UseTerminalHandler` | the built-in handler: shells and commands as processes of the server's account, or of the user's [operating system account](accounts.md) |
| `UseShellHandler` | what starts shells |
| `UseCommandHandler` | what starts commands |
| `ConfigureChannels` with `AddSubsystem` | a subsystem |

`Ssh.Server.Terminal` holds the built-in handler. A process gets the variables named in `SshTerminalOptions` and those
that authorization let the client set, and nothing else of the server's environment. The server's separated mode
has run on Windows in CI only; [operating system accounts](accounts.md#windows) turn it on.

SFTP is added with [its own verbs](sftp.md), and forwarding with [the forwarding verbs](tunnels.md). Policies,
brute-force protection, administration and recording are in [SSH operations](operations.md).

## Middleware

[Middleware](extensibility.md#middleware) of your own run after the built-in checks of a connection, a login, a request or
a forwarding, and can refuse it or observe it.

## Users as operating system accounts

On Linux and Windows, `Ssh.Server.Accounts` makes the users of the server the accounts of the system: the system checks
their passwords (PAM on Linux), login keys are read from their home or profile folders, and every program runs as the
account that logged in. See [SSH server with operating system accounts](accounts.md). Windows support is
[new](accounts.md#windows).
