# PROXY protocol

A relay in front of a server, such as a load balancer, takes the client's connection and opens its own to the server. The
PROXY protocol has the relay write the client's address ahead of the client's bytes, so that the server's lists, limits,
lockout and logs see the client and not the relay. `GoldBull.Ssh.Carriers.ProxyProtocol` reads that header, versions 1
and 2, as [the published specification](https://www.haproxy.org/download/1.8/doc/proxy-protocol.txt) gives it. It only
receives. The requirements are in [the forwarding requirements](spec/forwarding.md), the cases in
[the carrier cases](test-cases/carriers-00001.md).

## Setting it up

```csharp
SshProxyProtocolOptions options = new();
options.TrustedRelays.Add(IPNetwork.Parse("10.0.0.1/32"));

builder.ConfigureTransport(transport => transport.AddCarrierLayer(
    owner, SshProxyProtocolCarrierLayer.LAYER_NAME, new SshProxyProtocolCarrierLayer(options)));
```

- The layer is for a listener that only relays connect to. A header is never guessed at: every connection has to bring
  one.
- A connection from any other address is closed before anything it sent is read.
- At least one relay has to be named, and a network of every address (`/0`) is refused. A server whose layer cannot be
  made does not start.
- With more layers, add this one first: the header comes before TLS or anything else on the wire.

## What the server does with it

The server sets its carrier layers up before SSH, in the order they were added. Until the header has arrived, the
connection counts among the unauthenticated connections and their rate, against no source, and nothing is sent to it.
Then the address lists, the limit for one source, the address policies, the attempt guard, authentication and the
connection list all use the address of the header. The relay's own address is not looked up in the lists.

The lists, the limit for one source and the address policies are asked as soon as the last layer that replaces the
address is up, and before any layer that follows it, such as TLS. Where no layer replaces the address, they are asked
before the first layer. A client that is refused while layers are still to come is closed with nothing sent.

One handshake timeout (`SshLimits.HandshakeTimeout`) bounds all layers together; the header has its own limit of 5
seconds by default, never below 3.

A layer says whether it replaces the address of the client (`ISshCarrierLayer.ReplacesRemoteEndPoint`, `false` by
default). The PROXY layer does. While it is being set up the limit for one source cannot apply, since the source is not
known yet; only relays get that far. Where no layer of a server replaces the address, as with TLS alone, the limit applies
to the peer that connected from the start, so one peer cannot take every place while its layers come up. A layer of your
own that replaces the address has to say so, or all clients behind one relay share the relay's limit.

## What is accepted

| Header | Addresses of the connection |
|---|---|
| Version 1, `TCP4` or `TCP6` | those of the line |
| Version 1, `UNKNOWN` | those of the relay's connection |
| Version 2, `PROXY` command, TCP over IPv4 or IPv6 | those of the header |
| Version 2, `PROXY` command, another assigned family or protocol | those of the relay's connection |
| Version 2, `LOCAL` command | those of the relay's connection |

Everything else closes the connection: no header, a line that does not have the exact form, a line of more than 107
octets, an unassigned command, family or protocol, a length above `MaximumHeaderLength` (4096 by default), a stream that
ends inside the header, a type-length-value vector that runs past the header, a checksum that does not match and a header
that does not arrive in time. The header is read once; a second one is the client's own bytes.

## Checksum byte order

A version 2 header can carry a CRC32C of itself (type `0x03`). The specification calls it a 32-bit number and states no
byte order for it. It is read in network byte order: that is our reading, taken because every other number of the header
is in that order. The specification refers to RFC 4960 appendix B for the calculation, and the appendix has a mapping of
its own from the CRC to the octets of an SCTP packet, so a sender may write the four octets in another order. Such a
header is refused with `ChecksumMismatch`. If a relay's headers are all refused that way, this is the first thing to
check.

## Failures

A refused connection is an `SshProxyProtocolException`, an `SshCarrierException` whose layer is `proxy-protocol`, with
the reason in `Reason`. It holds nothing of what was sent. The server logs it as event 18218 at Debug level, with the
relay's address, the layer and the type of the error.
