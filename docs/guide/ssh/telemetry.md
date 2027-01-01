# SSH telemetry and logs

The SSH libraries report spans and metrics through `System.Diagnostics` activity sources and meters, and write logs
through `Microsoft.Extensions.Logging`. They are under development and no package is published yet, so these names can
still change.

## Sources and meters

Each package that reports spans or metrics has an activity source and a meter with its own name:

| Source and meter | What it reports |
|------------------|-----------------|
| `GoldBull.Ssh.Protocol` | handshakes, key re-exchanges and channels, on either side |
| `GoldBull.Ssh.Client` | connects, authentication, channel and program requests |
| `GoldBull.Ssh.Server` | accepted connections, authentication, channel and program requests |
| `GoldBull.Ssh.Sftp.Client` | file transfers |
| `GoldBull.Ssh.Sftp.Server` | SFTP sessions, requests and file transfers |
| `GoldBull.Ssh.Tunnels.Tcp` | TCP port forwarding |
| `GoldBull.Ssh.Tunnels.Socks5` | SOCKS forwarding |
| `GoldBull.Ssh.Tunnels.HttpConnect` | HTTP CONNECT forwarding |
| `GoldBull.Ssh.Tunnels.X11` | X11 forwarding |

The OpenTelemetry SDK takes a wildcard, which covers all of them:

```csharp
tracing.AddSource("GoldBull.Ssh.*");
metrics.AddMeter("GoldBull.Ssh.*");
```

## What is never reported

- No password, passphrase, prompt answer, private key or channel data is in a log record, a span or a metric.
- No user, host, address, path, command or session identifier is a metric tag.
- A channel type, request or method that a peer made up appears in a metric as `other`.
- In spans and metrics a failure is named by the type of its exception, in `error.type`, never by its message.

Logs are less strict than metrics. They can hold the address of a peer, and at `Debug` the transport writes what the
peer says of its software and of a disconnect, cut short and escaped.

The server also writes the authenticated user name at `Debug` (event 18214). The name is classified as
`Taxonomy.Identifier`, so it is [redacted](../compliance/index.md) before any logging provider sees it: by default all
but a tail of a quarter of its length, at most four characters, is masked. An application that wants the name in another
form registers an `IRedactorProvider` of its own. A secret that a user types as the user name still leaves that tail in
the server's debug log.

The agent writes the comment of a key at `Debug` (events 17700 and 17701), which often names a user and a host. It is
classified and redacted the same way; set `SshAgentOptions.Redactors` to change how.

## Filter the text of a peer

A peer chooses what its software version, disconnect description, service name and debug messages say. A library or an
application can rewrite or drop that text before it is logged. The record, its event id and its reason code stay.

```csharp
services.AddSshClient("devices").ConfigureObservability(observability => observability
	.AddPeerTextFilter("my-app", "no-description", new NoDescription()));

internal sealed class NoDescription : ISshPeerTextFilter
{
	public string? Filter(SshPeerTextKind kind, string text) => kind == SshPeerTextKind.DisconnectDescription ? null : text;
}
```

A server takes the same call on `AddSshServer()`. A filter belongs to the client or server it is added to. Several
filters run in the order they were added, each on what the one before returned; `null` drops the text. The result is cut
and escaped as before; the log text of a debug message is escaped and not cut. A filter that throws drops the text, the
connection goes on and event 18009 names the type of the error, once per connection.

A [separated server](accounts.md) reads the peer in its network process, so add the filter in the registration method
that the network process runs too.

| Text | Where it is logged |
|------|--------------------|
| `SoftwareVersion` | event 18000 |
| `DisconnectDescription` | event 18005 |
| `ServiceName` | events 18007 and 18008, on a server |
| `DebugMessage` | `SshDebugMessage.LogText`, which a debug listener logs |

Spans, metrics and audit events of a client hold none of these texts. The filter does not change what the caller is
given: exception messages and properties, `SshDebugMessage.TerminalText`, banners and prompts. Log records of a server
about its users are [redacted](../compliance/index.md), not filtered. An application that sets up a transport itself
sets `PeerTextFilters` on its options.

## Protocol

| Span | Tags |
|------|------|
| `ssh.handshake` | `ssh.kex.algorithm`, `ssh.host_key.algorithm`, `ssh.cipher.send`, `ssh.cipher.receive`, or `ssh.disconnect.reason` |
| `ssh.rekey` | the same |

| Instrument | Kind | Tags |
|------------|------|------|
| `ssh.protocol.handshake.duration` | histogram, seconds | `ssh.role`, `ssh.kex.algorithm` or `error.type` and `ssh.disconnect.reason` |
| `ssh.protocol.rekey.duration` | histogram, seconds | the same |
| `ssh.protocol.channels` | up-down counter | `ssh.role`, `ssh.channel.type` |
| `ssh.protocol.channels.refused` | counter | `ssh.role`, `ssh.channel.type`, `ssh.channel.failure_reason` |

`ssh.role` is `client` or `server`. The channel counts are those of one side: a connection between a client and a server
in one process adds one for each.

## Client

| Span | Tags |
|------|------|
| `ssh.connect` | `network.protocol.name`, `network.protocol.version`, `network.transport`, `error.type`, `ssh.disconnect.reason` |
| `ssh.authenticate` | `ssh.auth.method` or `error.type` |
| `ssh.channel.open` | `ssh.channel.type`, `error.type` |
| `ssh.session.start` | `ssh.session.request`, `error.type` |

`network.transport` is set when the built-in TCP connector opens the carrier. A failed span of the client can also
carry `ssh.disconnect.reason`.

| Instrument | Kind | Tags |
|------------|------|------|
| `ssh.client.connect.duration` | histogram, seconds | `error.type` |
| `ssh.client.authentication.duration` | histogram, seconds | `ssh.auth.method` or `error.type` |
| `ssh.client.connections` | up-down counter | none |
| `ssh.client.channels` | counter | `ssh.channel.type`, `error.type` |
| `ssh.client.sessions` | counter | `ssh.session.request`, `error.type` |
| `ssh.client.reconnect.attempts` | counter | `error.type` |

## Server

| Span | Tags |
|------|------|
| `ssh.accept` | `network.protocol.name`, `network.protocol.version`, `error.type`, `ssh.disconnect.reason` |
| `ssh.authenticate` | `ssh.auth.method`, or `error.type` |
| `ssh.channel.open` | `ssh.channel.type`, `error.type` |
| `ssh.session.start` | `ssh.session.request`, `error.type` |

| Instrument | Kind | Tags |
|------------|------|------|
| `ssh.server.connections` | up-down counter | none |
| `ssh.server.connections.refused` | counter | `ssh.disconnect.reason` |
| `ssh.server.accept.duration` | histogram, seconds | `error.type` |
| `ssh.server.authentication.attempts` | counter | `ssh.auth.method`, `ssh.auth.result` |
| `ssh.server.key_exchanges` | counter | `ssh.kex.algorithm` |
| `ssh.server.channels` | counter | `ssh.channel.type`, `error.type` |
| `ssh.server.sessions` | counter | `ssh.session.request`, `error.type` |

An accepted connection starts a trace of its own.

## SFTP client

One span, `ssh.sftp.transfer`, for each file that is uploaded or downloaded, also as part of a folder. Its tags are
`ssh.sftp.transfer.direction`, `ssh.sftp.transfer.bytes` and `error.type`.

| Instrument | Kind | Tags |
|------------|------|------|
| `ssh.sftp.client.transfer.duration` | histogram, seconds | `ssh.sftp.transfer.direction`, `error.type` |
| `ssh.sftp.client.transfer.io` | counter, bytes | `ssh.sftp.transfer.direction` |

The direction is `upload` or `download`. The bytes are those the transfer put in place: what a resumed transfer found
already there is not counted.

## SFTP server

One span, `ssh.sftp.transfer`, for each open file that is read or written, from the first such request until the file is
closed. Its tags are `ssh.sftp.transfer.direction`, `ssh.sftp.transfer.bytes` and `error.type`.

| Instrument | Kind | Tags |
|------------|------|------|
| `ssh.sftp.server.sessions` | up-down counter | none |
| `ssh.sftp.server.requests` | counter | `ssh.sftp.request`, `ssh.sftp.status` |
| `ssh.sftp.server.transfer.duration` | histogram, seconds | `ssh.sftp.transfer.direction`, `error.type` |
| `ssh.sftp.server.transfer.io` | counter, bytes | `ssh.sftp.transfer.direction` |

The direction is seen from the client: `download` for a file that is read, `upload` for one that is written, `both` for
one that is both. `error.type` is `abandoned` when the session ends while the file is still open.

## Forwarding

The four forwarding packages share the instrument names `ssh.forwarding.connections`, the connections that are open,
and `ssh.forwarding.attempts`. Each reports a span `ssh.forwarding.open`; TCP forwarding also reports
`ssh.forwarding.connect` for a connect to a target.

| Source and meter | Tags of the instruments |
|------------------|-------------------------|
| `GoldBull.Ssh.Tunnels.Tcp` | `ssh.forwarding.side` (`listener` or `target`), `error.type` on attempts |
| `GoldBull.Ssh.Tunnels.Socks5` | `ssh.socks.reply` on attempts |
| `GoldBull.Ssh.Tunnels.HttpConnect` | `http.response.status_code` on attempts |
| `GoldBull.Ssh.Tunnels.X11` | `ssh.forwarding.side`, `error.type` on attempts |

A connection that a server accepts for a remote forwarding is not reported by the server.

## Log records

The carrier packages and the audit trail write log records but have no spans or metrics. The event ids are these; see
[event id ranges](../logging.md#13-event-id-ranges) for the other libraries of this repository.

| Event ids | Package | Category |
|-----------|---------|----------|
| 17000-17099 | `Ssh.Certificates`: 17000 a user certificate was refused, 17001 one could not be read, 17002 a host certificate was not accepted, 17003 one could not be read | the logger the caller sets |
| 17100-17199 | `Ssh.Algorithms.Experimental`: 17100 the platform lacks what an algorithm needs, so its names are not offered; `Ssh.Authentication.Kem.Server`: 17150 the platform cannot encapsulate | `GoldBull.Ssh.Algorithms.Experimental`; 17150: `GoldBull.Ssh.Authentication.Kem.Server` |
| 17200-17299 | `Ssh.Tunnels.X11`: 17200 an X program was closed for its cookie, 17204 a server could not listen | `GoldBull.Ssh.Tunnels.X11` |
| 17300-17399 | `Ssh.PublicKeys`: 17300 a request failed, 17301 the access policy failed | `GoldBull.Ssh.PublicKeys` |
| 17400-17449 | `Ssh.HostKeys.Dns` | the logger the caller sets |
| 17450-17499 | `Ssh.HostKeys.Rotation`: 17450 new host keys were recorded, 17451 a server did not prove its keys, 17452 an advertisement was ignored, 17453 the known hosts could not be updated, 17454 a proof could not be signed | `GoldBull.Ssh.HostKeys.Rotation` |
| 17500-17599 | `Ssh.Certificates.X509` | the logger the caller sets |
| 17600-17699 | `Ssh.Audit` and `Ssh.Audit.Syslog`: 17600 a sink failed, 17601 a sink is behind, 17602 the syslog collector cannot be reached, 17603 the trail stopped with events lost, 17604 the syslog exporter stopped with events dropped; `Ssh.Recording`: 17650 the recording directory is open to other accounts | `GoldBull.Ssh.Audit`; 17650: `GoldBull.Ssh.Recording` |
| 17700-17799 | `Ssh.Agent` | the logger the caller sets; forwarding: `GoldBull.Ssh.Agent.SshAgentListenerFactory` |
| 17800-17899 | `Ssh.Carriers.CallHome` | the logger the caller sets |
| 17900-17999 | `Ssh.Carriers.WebSocket` | the logger the caller sets |
| 18000-18099 | `Ssh.Protocol`, transport | that of the client or server that uses it |
| 18100-18199 | `Ssh.Protocol`, connection, middleware and audit sinks: 18160 a middleware failed before `next`, 18161 one failed after it, 18162 one took too long | that of the client or server that uses it; 18150: `GoldBull.Ssh.Protocol`; 18160-18162: `GoldBull.Ssh.Server.Features.SshServerMiddlewarePipelines` or `GoldBull.Ssh.Client.Features.SshClientMiddlewarePipelines` |
| 18200-18299 | `Ssh.Server`: 18229 a reload dropped middleware; `Ssh.Server.Terminal`: 18250 a program could not be started | `GoldBull.Ssh.Server`; 18250: `GoldBull.Ssh.Server.Terminal` |
| 18300-18399 | `Ssh.Client`; `Ssh.Automation`: 18390 a step sends its answer, 18391 a step failed | `GoldBull.Ssh.Client`; 18390 and 18391: the logger the caller sets |
| 18400-18499 | `Ssh.Tunnels.Tcp` | the logger the caller sets |
| 18500-18599 | `Ssh.Tunnels.Socks5` | the logger the caller sets |
| 18600-18699 | `Ssh.Tunnels.HttpConnect` | the logger the caller sets |
| 18700-18799 | `Ssh.Sftp.Server` | `GoldBull.Ssh.Sftp.Server` |
| 18800-18899 | `Ssh.Carriers.Tls` | the logger the caller sets |
| 18900-18999 | `Ssh.Carriers.Proxy` | the logger the caller sets |
