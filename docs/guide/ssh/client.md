# SSH client connections

`Ssh.Client` connects, pools connections and can make a lost one again. The package is under development and not
published yet.

## Connect and run a command

```csharp
services.AddSshClient()
    .ConfigureAuthentication(authentication => authentication.UseKnownHostStore(
        "my-app",
        new SshKnownHostsFile("/var/lib/my-app/known_hosts")));
```

```csharp
SshConnectionIdentity identity = new()
{
    HostName = "server.example.com",
    UserName = "deploy",
    Credentials = new SshCredentialSet { Methods = [new SshPublicKeyAuthenticationMethod(key)] },
};

await using ISshConnection connection = await client.ConnectAsync(identity, cancellationToken);
await using ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: cancellationToken);
await using ISshRemoteProgram program = await sessions.StartCommandAsync(channel, "uptime", cancellationToken: cancellationToken);

using StreamReader reader = new(channel.Stream);
string output = await reader.ReadToEndAsync(cancellationToken);
SshSessionExit exit = await program.Completion;
```

`client` is the `ISshClient`, `sessions` the `ISshSessionClient` and `key` an `ISshSigner`, such as a
[private key](identity.md#key-files). A server's errors arrive on the channel's extended data stream. The port is 22 unless
`Port` says otherwise. The host key has to be trusted: see [host key trust](identity.md#host-key-trust).

`ISshConnectionPool` rents connections (`RentAsync`) or opens a channel on a pooled one (`OpenChannelAsync`), and
`UseReconnectPolicy` and `UsePoolPolicy` change its behaviour. Three points about the pool are easy to read more into than
it does.

A connection of the client also has `ISshServerKeySource`, the host key the server proved, and
`ISshServerIdentificationSource`, the identification line the server sent, such as `SSH-2.0-product_1.0`:

```csharp
string? banner = (connection as ISshServerIdentificationSource)?.ServerIdentification;
```

The server chooses that line, so it proves nothing about the server.

## Middleware

[Middleware](extensibility.md#middleware) of your own run before a connect and before a command, shell, subsystem, channel
or forwarding is sent, and can refuse it. A few points differ by how the connection is made:

- With [jump hosts](tunnels.md#jump-hosts), each hop is a connect of its own, and the channel to the next hop is a
  forwarding of the connection that carries it.
- On call home, connect middleware run after the server proved its key and before any credential is sent.
- The pool and a resumable session do not retry a connect that a middleware refused.
- A [broker](operations.md#our-own-designs) makes its connections itself, so a client name that is brokered and has
  middleware stops the host at start. Register them on the broker's own client.

## Revoked host keys

A pooled connection was verified when it was made. Before it is used again, the pool asks the host key verifier of its
identity about the same key once more, so an entry that revokes the key takes effect at the next lease or channel. The
policy for unknown keys is not asked, and a key that such a policy accepted stays usable. Listing another key for the
host does not end a connection: only revoking the key it was made with does, or a verifier that rejects it.

- A revoked or rejected key disconnects the connection. Channels and leases still open on it fail at once, with whatever
  they were running. The caller that asked gets a new connection, which verifies the server anew.
- When the verifier fails, or takes longer than the handshake timeout, the call fails with an `SshException` and the
  connection stays in the pool for a later try.
- Nothing is looked up on a connection that no caller asks for. A lease held all along, and a channel that stays open,
  go on until the next key exchange of the connection, which checks the key again.
- Certificate verifiers reject a certificate whose revocation status cannot be had, so an unreachable OCSP responder can
  end a pooled connection.

`Ssh.Broker` does the same before it gives a shared connection to a client or opens a channel on it.

The broker also asks its resolver for every client, and gives an open connection only to one whose resolved credentials
are those that opened it. It can tell that for public key and host based methods, by their public keys and names. A
password, a keyboard-interactive or a GSSAPI method, and a method of your own that does not implement
`ISshComparableAuthenticationMethod`, cannot be compared, so such a connection is not shared. Clients that already have a
connection keep it after its credentials change.

## Host keys across a reconnect

While reconnecting is enabled, a connection that replaces a lost one accepts no unknown host key other than the lost
one's, whatever the policy for unknown keys says. A key that the verifier trusts is accepted as always. After an unknown
key was refused this way, the restriction holds until a connect of the same identity succeeds. The pool does not store
the key: keeping a server's key for longer is the job of a known-hosts store.

## One credential set is one identity

Connections are shared only between callers that use the same `SshCredentialSet` instance, and what its methods return
is not looked at. A method that takes its secret from a provider which answers each caller differently is still part of
one identity: callers that share the set share connections, logged in with whatever the provider gave when a connection
was made. Give each caller a set of its own to keep them apart.

## A client and a server of one name

Where one application holds a client and a server of one name, as a jump host does, each side has its own settings of
forwarding:

- `AddAgentForwarding`: what a client passes to its agent and how many agent channels it serves do not change what the
  server does, and the other way round.
- `AddTcpForwarding`: only the server's `PrivilegedPortUsers` lets a user listen on a port below 1024.

Set them in the delegate of the side that uses them; a call on a builder for both sides, as `AddSsh` returns, sets both.
Settings bound under the name of the builder alone reach neither side.
