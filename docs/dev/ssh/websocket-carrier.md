# WebSocket carrier

The WebSocket carrier runs SSH inside a WebSocket ([RFC 6455](https://www.rfc-editor.org/rfc/rfc6455)), for networks
that pass only HTTP or HTTPS. How SSH maps onto a WebSocket is GoldBull design: it works between peers that follow this
page. The requirements are in [the operations requirements](spec/operations.md) and
[the forwarding requirements](spec/forwarding.md), the cases in [the carrier cases](test-cases/carriers-00001.md).
`GoldBull.Ssh.Carriers.WebSocket` holds both sides.

## Subprotocol

The subprotocol is `ssh.placeholder.invalid` (`SshWebSocketCarrier.SUB_PROTOCOL`). A client asks for it and refuses a
server that does not choose it. A server accepts an upgrade only when the client asks for it, and the carrier refuses a
socket that does not speak it.

**The domain in the name is a placeholder**, as in the names of our private extensions: the project has not chosen its
domain, so the name ends in `.invalid` (RFC 2606). It changes before the first release, and nothing may depend on it.

## Messages

The SSH bytes are the payload of binary messages. Where a message or a fragment begins and ends means nothing.

| Rule | Value |
|---|---|
| Largest message a carrier sends | 32 KiB |
| Largest message a carrier takes, all fragments together | 1 MiB; a longer one is closed with status 1009 |
| Text message | refused, closed with status 1003 |
| Extensions | none offered unless `Configure` asks for compression |

A carrier holds 16 KiB of received data at most, however long a message is.

## Closing

A WebSocket cannot end one direction on its own: its closing handshake ends both (RFC 6455 sections 5.5.1 and 7).

- `CompleteWritesAsync` therefore does nothing; each write is sent as it is made. SSH ends a connection with its own
  disconnect message.
- A close frame from the peer is the end of the stream, and is answered at once.
- `DisposeAsync` sends a close frame with status 1000 and waits up to 2 seconds for the answer. A synchronous `Dispose`
  drops the connection without one.
- A connection that ends without a close frame is a lost connection.

Cancelling a read leaves the socket usable. Cancelling a write ends the connection, since a message cannot be left half
sent.

## Client

`SshWebSocketCarrierConnector` opens the socket at `SshWebSocketClientOptions.Address`, a `ws` or `wss` URL. The URL leads
to one server, so the target of a connect does not change where the socket goes; the host key says which server answered.

- Redirects are not followed and no cookie is kept.
- The URL and headers can carry a token, so neither is logged.
- `Configure` changes the socket before it connects: headers, a proxy, client certificates, cookies and credentials.
- With `ws` there is no TLS. SSH still encrypts its own bytes, but the request and its headers travel in the clear. A
  connector that sends a credential this way logs one warning: an `Authorization` or `Proxy-Authorization` header,
  cookies, credentials of the socket, or a query or user part of the URL. A secret in a header of another name is not
  seen. Use `wss` for credentials.

With `wss` the certificate of the endpoint is checked as by [the TLS carrier](tls-carrier.md): it has to name the host of
the URL, be in its validity period and chain to a root of the system, or, when `TrustedRoots` is not empty, to one of
those and no other. Revocation is checked online by default. No setting accepts any certificate, and a `Configure` that
sets a validation callback is refused before anything is sent. A `Host` header that `Configure` sets replaces the name the
certificate has to carry.

## Server

The host of the server accepts the upgrade with its own HTTP stack, such as ASP.NET Core; the package has none. Before it
upgrades a request it asks `SshWebSocketCarrier.AcceptsUpgrade` with the subprotocols and the `Origin` header of the
request:

- the subprotocol has to be asked for;
- a request with an `Origin` header comes from a browser (RFC 6455 section 10.2), and is refused unless that origin is in
  the list of allowed ones, which is empty by default. A request without the header is taken.

`Origin` is no authentication, since any other client can send what it likes; SSH authentication is. The host then accepts
with the subprotocol, wraps the socket in `SshWebSocketCarrier` with the addresses it knows, and runs SSH on it. Address
lists and limits need the remote address.

## Time limit and failures

- Opening the socket has 30 seconds (`HandshakeTimeout`), from the TCP connect to the upgrade.
- A connect that fails is an `SshCarrierException` whose layer is `websocket`; its inner exceptions say why. There is no
  fallback to another way of reaching the server.
- On an open carrier a lost connection is an `SshDisconnectedException`. A peer that sends a text message or one that is
  too long fails the read with an `IOException`.

## Logging

| Event | Level | What it says |
|---|---|---|
| 17900 | Debug | The WebSocket is open |
| 17901 | Warning | The WebSocket could not be opened, and the type of the error |
| 17902 | Warning | A credential is sent over `ws`; once for a connector |

No URL, header, origin, host name or address is logged.
