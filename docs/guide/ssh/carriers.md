# SSH carriers

A carrier is the byte stream that SSH runs on. By default it is TCP. A client selects a connector
(`ISshCarrierConnector`) and a server adds layers (`ISshCarrierLayer`) to an accepted carrier; both are transport verbs
(`ConfigureTransport`), and one connection can have its own connector in `SshConnectionIdentity.CarrierConnector`. SSH
runs unchanged over any of them and still verifies the host key.

| Need | Client | Server |
|---|---|---|
| An outbound SOCKS5 proxy | `SshSocks5CarrierConnector` | nothing |
| An outbound HTTP proxy with `CONNECT` | `SshHttpConnectCarrierConnector` | nothing |
| Networks that pass TLS only | `SshTlsCarrierConnector` | `SshTlsCarrierLayer` |
| Networks that pass HTTP or HTTPS only | `SshWebSocketCarrierConnector` | `SshWebSocketCarrier` behind a web server |
| A relay in front of the server | nothing | `SshProxyProtocolCarrierLayer` |
| A server that opens the connection | `SshCallHomeListener` | the call home caller |

```csharp
client.ConfigureTransport(transport => transport.UseCarrierConnector(
    "my-app",
    new SshTlsCarrierConnector()));
```

- A failing proxy fails the connect: the server is never reached directly. A server given by name is sent to the proxy by
  name.
- The TLS connector checks the certificate before SSH sends a byte. The TLS versions and cipher suites are those of .NET
  and the operating system.
- The PROXY protocol layer reads version 1 or 2 from relays you name as trusted, and nothing is sent to the client before
  a complete and valid header. Add it only to a listener that a relay connects to.
- With call home only the TCP roles are turned around: the server still presents its host key, and the client checks it
  before it offers a credential. There is no default port.

⚠️ SSH inside TLS and SSH inside a WebSocket are our own arrangements. No RFC defines them, so they work between peers
that follow them. Call home follows RFC 8071, which defines it for NETCONF and RESTCONF, and its own section 1.3 asks
for a separate assessment of risk for other uses; the contributor documentation (`docs/dev/ssh/call-home.md`) has it.
