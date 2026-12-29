# TLS carrier

The TLS carrier runs SSH inside TLS, for networks that pass TLS and nothing else. No RFC defines this: the arrangement is
GoldBull design. The requirements are in [the operations requirements](spec/operations.md) and
[the forwarding requirements](spec/forwarding.md), the cases in [the carrier cases](test-cases/carriers-00001.md).
`GoldBull.Ssh.Carriers.Tls` holds both sides.

## Arrangement

TLS sits between the connection and SSH:

| Layer | Who provides it |
|---|---|
| SSH | unchanged |
| TLS | `SshTlsCarrierConnector` on a client, `SshTlsCarrierLayer` on a server |
| Bytes | TCP (`SshTcpCarrierConnector`, the default) or another carrier, such as a proxy tunnel |

- The SSH byte stream is the TLS application data, as it would be on TCP. There is no framing of our own, and record
  boundaries mean nothing.
- Nothing is negotiated for SSH inside TLS: no ALPN name and no extension. Any endpoint that ends TLS and passes the
  bytes on unchanged can be the far end.
- The TLS handshake and the certificate checks are done before SSH sends its first byte.
- The TLS versions and cipher suites are those of .NET and the operating system.

## What TLS does not replace

The client verifies the server's host key, and the server authenticates the user, exactly as without TLS. A trusted
certificate says nothing about the host key. A client certificate only lets a client past TLS and names no SSH user.

## What a client checks

The certificate of the server has to:

- name the server: `SshTlsClientOptions.TargetHost`, or without it the host name or address that was dialled. An address
  has to be in the certificate as an address. A target that gives no name fails before anything is opened.
- be in its validity period and be a certificate for servers;
- chain to a root of the system, or, when `TrustedRoots` is not empty, to one of those and no other;
- not be revoked. The check is online by default and also refuses a certificate whose status cannot be found out. A
  private authority that publishes no revocation information needs `RevocationMode` set to `NoCheck`.

No setting accepts any certificate, and there is no validation callback to do it with. `ClientCertificates` holds what
the client presents when the server asks.

## What a server checks

The server presents `SshTlsServerOptions.Certificate`, which needs its private key, together with what chains it to its
root. Put the intermediate certificates that came with it in `IntermediateCertificates`, without their private keys and
without the root; what is not there is looked for in the stores of the system, and nothing is downloaded for it. A client
that lacks an intermediate certificate refuses the server.

A client certificate is asked for only with `RequireClientCertificate`. It has to chain to one of `ClientTrustedRoots`,
which have to be named: a layer that requires a certificate without them is refused when it is made, since the roots of
the system include public authorities whose certificates anyone can get. Revocation is checked online by default, and no
certificate is downloaded on behalf of the client.

In TLS 1.3 a client finishes its handshake before the server has judged the client certificate (RFC 8446 section 2). A
refusal can therefore reach the client as a lost connection on its first read.

A hosted server takes the layer with `AddCarrierLayer` and sets it up on every connection it accepts, before SSH runs
on it. The TLS layer keeps the address of the client, so the limit of unauthenticated connections for one source holds
during the handshake. Where a relay sends a [PROXY protocol header](proxy-protocol.md) ahead of TLS, add the PROXY layer
first.

## Stacking

The connector takes the carrier under it as a parameter. With an HTTP CONNECT or SOCKS5 proxy connector there, the proxy
tunnel is opened first and TLS runs through it to the server:

```csharp
SshTlsCarrierConnector connector = new(
    new SshTlsClientOptions(),
    new SshHttpConnectCarrierConnector(new SshHttpConnectProxyOptions { Proxy = new DnsEndPoint("proxy.example", 3128) }));
```

The name that is checked is still the server's, not the proxy's.

The other way round, a proxy connector takes what carries its own connection. A proxy credential is not encrypted by HTTP
`Basic` or by SOCKS5: over plain TCP, the default, it can be read on the way, and the connector logs one warning (event
18903). Give the proxy connector a TLS connector to protect it, where the proxy takes TLS.

## Time limit and failures

- The handshake has 30 seconds (`HandshakeTimeout`), counted from when the carrier under TLS is open. Opening that
  carrier has its own limits and ends with the cancellation token.
- A failure of TLS is an `SshCarrierException` whose layer is `tls`. A refused certificate has an
  `AuthenticationException` as its inner exception.
- A failure of a carrier under TLS keeps its own layer, such as `tcp` or `http-connect`.
- There is no fallback to a connection without TLS.

## Ending

`CompleteWritesAsync` sends `close_notify`, then ends the sending side of the carrier under TLS; reading goes on. In TLS
1.3 `close_notify` closes one direction only, and it is what tells the receiver that nothing was cut off (RFC 8446 section
6.1). Disposal closes the connection without a `close_notify`. A connection that the other side closes without one can
read as an end of file. SSH ends with its own disconnect message and takes an end of file before that as a lost
connection, and its packets are authenticated, so a cut connection cannot pass for a complete session.

## Logging

| Event | Level | What it says |
|---|---|---|
| 18800 | Debug | TLS is set up, and the protocol version |
| 18801 | Warning | TLS could not be set up, and the type of the error |

No certificate, key, host name or address is logged.
