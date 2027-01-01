# SSH tunnels

Forwarding is off until it is added, on each side. What a client's builder adds serves the client only, and what a
server's adds serves the server only.

```csharp
client.ConfigureForwarding(forwarding => forwarding.AddTcpForwarding("my-app"));
```

A server also needs a forwarding policy (`AddForwardingPolicy`, or the [access policy](operations.md#policies-and-defence)).
Every policy is asked: a denial refuses, and when no policy allows, the operation is refused.

## TCP forwarding

`Ssh.Tunnels.Tcp` adds these to a connection:

| Method | What it does |
|---|---|
| `ForwardLocalTcpAsync` | listens on this side and connects through the server to a target |
| `ForwardRemoteTcpAsync` | has the server listen and connects each connection to a target on this side |
| `OpenTcpConnectionAsync` | opens one `direct-tcpip` channel to a target |

```csharp
await using SshTcpForwarding forwarding = await connection.ForwardLocalTcpAsync(
    new SshForwardingEndpoint("db.internal", 5432),
    cancellationToken: cancellationToken);
```

Listening on a port below 1024 needs the server's `PrivilegedPortUsers` to name the user.

## Approval, audit and middleware

Agent and X11 forwarding are judged by the forwarding policies of the server, as TCP forwarding is: a rule can hold one
for approval, and the decision is recorded. A channel request handler of your own that listens for a session implements
`ISshServerForwardingRequestHandler`, so that the server judges it; it asks no policy itself.
[Middleware](extensibility.md#middleware) can refuse a forwarding on either side.

## Jump hosts

`ConnectThroughAsync` reaches a target through one jump host after another. Each later connection runs inside a
`direct-tcpip` channel of the one before, so a jump host carries only what is encrypted to the next server, and each
server is offered only the credentials of its own identity.

```csharp
ISshConnection target = await client.ConnectThroughAsync([jumpHost], targetIdentity, cancellationToken: cancellationToken);
```

## SOCKS5 and HTTP CONNECT

`ForwardDynamicSocks5Async` (`Ssh.Tunnels.Socks5`) listens as a SOCKS5 server and serves `CONNECT` only.
`ForwardHttpConnectAsync` (`Ssh.Tunnels.HttpConnect`) listens as an HTTP proxy and serves `CONNECT` only. Both listen on
loopback unless the binding says otherwise. ⚠️ Every program of the machine can then use the connection, unless an
authenticator is set.

## X11

`Ssh.Tunnels.X11` adds `AddX11Forwarding` to the server and `RequestX11ForwardingAsync` to a session channel. The server
gets a random cookie of its own, never the display's. The known limits:

- ⚠️ A display reached by TCP, which includes every display of Windows, has no peer check: while the X server is not
  running, another account of the computer can listen on its port and is then sent the display's secret.
- On Linux, a display socket is checked: its listener has to run as this user, as root or as a trusted user id. Other
  systems rely on the rights of the socket and its directory.
- Without [operating system accounts](accounts.md), the libraries read and write no X authority file: the program that
  starts the X clients puts the forwarded cookie into the file they read. A client's application always gives the client
  the display's secret.

## Your own forwarding protocol

A forwarding protocol of your own has its own name, connector and listener, added with `AddForwardingProtocol`,
`AddForwardingConnector` and `AddForwardingListenerFactory`. [Extending SSH](extensibility.md) has a sample.
