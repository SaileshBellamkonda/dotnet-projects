# Call home

A device behind a firewall or a changing address opens the TCP connection to the program that manages it. Only the roles
of TCP are turned around: the device is still the SSH server, and the manager the SSH client. RFC 8071 defines this for
NETCONF and RESTCONF, and says in section 1.3 that any other use of it with SSH needs its own assessment of the risks,
which is [below](#risks). `GoldBull.Ssh.Carriers.CallHome` has both ends. The requirements are in
[the forwarding requirements](spec/forwarding.md#call-home), the cases in
[the call home cases](test-cases/call-home-00001.md).

## The manager

```csharp
SshCallHomeListenerOptions options = new();
options.Servers.Add(new SshConnectionIdentity
{
    HostName = "device-17",
    UserName = "manager",
    HostTrust = new SshHostTrust { Verifier = verifier },
    Credentials = credentials,
});

await using SshCallHomeListener listener = new(
    options,
    provider.GetRequiredService<ISshCarrierClient>(),
    new SshCallHomeTcpCarrierListener(new IPEndPoint(address, port)));
await listener.StartAsync(cancellationToken);
SshCallHomeConnection called = await listener.AcceptAsync(cancellationToken);
```

- A caller is known by its host key and never by its address. After the key exchange the entries are asked in their
  order, each with its own name and port, and the first whose verifier trusts the key is the caller. Only that entry's
  user name and credentials are offered to it.
- Every entry needs its own host trust and credentials. Methods registered with the client are not offered.
- An unknown key is never accepted: neither an entry's `UnknownKeys` nor a policy registered with the client is asked.
- A verifier backed by a known-hosts store answers that the key changed when it holds another key under the name it was
  asked about. An unknown caller then fails as a changed key, named after the first such entry.
- `AcceptAsync` also throws for a caller that proved a key and got no connection: an unknown or refused key, a verifier
  that failed, refused credentials. Call it again for the next one. A caller that never proved a key is only logged.
- Call home has no default port: the listener is given its address and port, and the device its `Port`. The registered
  call home ports belong to NETCONF and RESTCONF.
- An entry's `Port` is not that one. With `HostName` it is the name the host key is looked up under, and it is 22 when it
  is not set, as in the example.

## The device

```csharp
services.AddSshServer()
    .UpdateListenOptions(owner, static listen =>
    {
        listen.Addresses.Add("127.0.0.1");
        listen.Port = 0;
    })
    .AddHostKey(owner, "device", hostKey);

await using SshCallHomeCaller caller = new(
    new SshCallHomeCallerOptions { Host = "manager.example", Port = 7422 },
    provider.GetRequiredService<ISshCarrierServer>().ServeAsync);
await caller.StartAsync(cancellationToken);
```

- A separated server takes sockets only: give the caller a `SshTcpSocketCarrierConnector` as its connector, and the
  accepted connection runs in a network process of its own.
- The server has to be running, which includes its listener. A device that takes no inbound connections has it listen on
  loopback on a free port, as above, or selects a listener of its own.
- A served connection is like any other of the server: its methods, policies, limits, address lists and connection list
  apply, with the manager's address as the client's.
- Opening the connection can take 30 seconds. The manager then has 2 minutes to authenticate, and the server's own
  authentication timeout applies too.
- A keepalive goes out every 30 seconds. After 3 intervals without an answer the connection is closed.
- The caller calls again when a connection ends or a call fails, after 1 second at first, then twice as long each time up
  to 30 seconds, plus a random part of the wait. A connection that authenticated starts the delays again.
- The host key is what the manager knows the device by, so each device needs a key of its own.

## The contracts beneath

| Contract | What it does |
|---|---|
| `ISshCarrierClient.HandshakeAsync` | Runs the key exchange on a given carrier and finds the server among the given ones by its key. Nothing about a user is sent. |
| `ISshServerHandshake.AuthenticateAsync` | Authenticates with the credentials of the server that was found. |
| `ISshCarrierServer.ServeAsync` | Serves a given carrier and returns the connection once its client has authenticated. |

The server has to sign the key exchange with its host key. A key exchange that proves the server in another way, such as
with GSS-API, does not show that the other end holds the key that picks the credentials, so it is refused here.

## Limits

| Limit | Default |
|---|---|
| Callers pending at once | 100 |
| Callers pending at once from one address | 10 |
| Connections a second from one address | 10 |
| Time for the key exchange | 30 seconds |
| Time to authenticate after it | 1 minute |

One address is one IPv4 address, or the first 64 bits of an IPv6 one (`IPv6SourcePrefixLength`). Connections without an
IP address, from a listener of your own, are one source together.

A caller is pending from the accept until it has authenticated and its result has room to wait for `AcceptAsync`, which
holds as many results as there can be pending callers. A connection beyond a limit is closed with nothing sent on it.

## Risks

| Risk | What answers it | What is left |
|---|---|---|
| Anyone who reaches the port can connect. | Limits before any work, a time limit for the key exchange, no credential before the key is matched. | Each caller costs a key exchange and a lookup in every entry. Restrict who reaches the port in the network where that is possible. |
| A flood takes every pending place. | The limit for one address, so that one source takes a tenth of the places. | A source with many addresses or many IPv6 prefixes can take them all and keep devices out while it lasts. |
| A stolen device key is used from elsewhere. | The verifier's revocation, and credentials that are different for each device. | Until the key is revoked the thief is that device and gets its credentials. |
| The manager's credential reaches the wrong device. | One entry, one credential, chosen by the proved key. | A password shared by several devices is learned by any of them. Use public keys, or one secret for each device. |
| Someone answers in the manager's place. | The device's SSH server authenticates its client as for any connection, with its attempt limits. | It learns that the device calls and its host key, which is public, and it can try to log in. |
