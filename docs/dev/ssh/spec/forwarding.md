# SSH forwarding, proxy and call home requirements

Requirements for TCP/IP and X11 forwarding, private channel types, SOCKS, HTTP CONNECT, the PROXY protocol and call
home. Paraphrased from RFC 4254 (sections 6.3 and 7), RFC 1928 and 1929 (SOCKS), RFC 9110, 9112 and 7617 (HTTP),
RFC 8071 (call home), RFC 4251 (private names), the published PROXY protocol specification (versions 1 and 2) and, for
the layout of the X11 connection setup only, the X.Org X Window System Protocol. Each requirement has an id, a
strength (the source's RFC 2119 keyword) and a source. Agent forwarding is in the
key requirements.

Strength "Design" marks a GoldBull design choice: its source column names the section or gap that supports
or explains it, or says "GoldBull design" when no document does. A rule the source states without a keyword is
listed as MUST, and advice worded without a keyword as SHOULD.

## TCP/IP forwarding

| Message | Name | Data | Source |
|---|---|---|---|
| Global request | `tcpip-forward` | `string address to bind`, `uint32 port` | RFC 4254 section 7.1 |
| Global request | `cancel-tcpip-forward` | `string address to bind`, `uint32 port` | RFC 4254 section 7.1 |
| Channel open | `forwarded-tcpip` | `string connected address`, `uint32 port`, `string originator`, `uint32 port` | RFC 4254 section 7.2 |
| Channel open | `direct-tcpip` | `string host`, `uint32 port`, `string originator`, `uint32 port` | RFC 4254 section 7.2 |

| Id | Strength | Requirement | Source |
|---|---|---|---|
| FWD-1 | MUST | Bind address `""` is all address families, `0.0.0.0` all IPv4, `::` all IPv6. | RFC 4254 section 7.1 |
| FWD-2 | MUST | `localhost` is loopback on all families, `127.0.0.1` and `::1` loopback on one. | RFC 4254 section 7.1 |
| FWD-3 | SHOULD | A client rejects `tcpip-forward` and `direct-tcpip` from the server. | RFC 4254 sections 7.1 and 7.2 |
| FWD-4 | SHOULD | Privileged ports are forwarded only for privileged users. | RFC 4254 section 7.1 |
| FWD-5 | MUST | For port 0 with a reply wanted, REQUEST_SUCCESS carries the allocated port. | RFC 4254 section 7.1 |
| FWD-6 | MUST | A client accepts `forwarded-tcpip` opens until the reply to the cancel request arrives. | RFC 4254 section 7.1 |
| FWD-7 | MUST | Reject `forwarded-tcpip` for a port that no forwarding was requested for. | RFC 4254 section 7.2 |
| FWD-8 | MUST | Forwarded channels do not depend on any session channel. | RFC 4254 section 7.2 |
| FWD-50 | Design | A client asks for forwarding of port 0 only with a reply wanted. | FWD-G1 |
| FWD-9 | Design | Local listeners bind loopback by default; a wider bind is an explicit option. | GoldBull design |
| FWD-10 | Design | A server permits no forwarding until policy allows the destination or bind address and port. | GoldBull design |

## Jump hosts and listener lifetime

| Id | Strength | Requirement | Source |
|---|---|---|---|
| FWD-52 | Design | A target behind jump hosts is reached by opening `direct-tcpip` on each hop and running a separate SSH connection inside it; every hop verifies its own host key and authenticates with its own credentials. | RFC 4254 section 7.2 for `direct-tcpip`, the rest GoldBull design |
| FWD-53 | Design | At most 8 hops by default, configurable. A failure at one hop closes the hops before it and names the hop that failed. | GoldBull design |
| FWD-54 | Design | A forwarding listener closes when its forwarding is cancelled or its connection ends, on both sides. | GoldBull design |
| FWD-55 | Design | A server holds at most 16 remote forwarding listeners per connection by default, configurable; a further request gets REQUEST_FAILURE. | GoldBull design |
| FWD-56 | Design | A forwarded open refused by policy gets reason 1; a destination that cannot be connected gets reason 2, except for `x11` (FWD-86). | RFC 4254 section 5.1 |
| FWD-57 | Design | Connecting to a forwarding destination times out after 30 seconds by default, configurable, with reason 2. | GoldBull design |

## X11 forwarding

`x11-req` on a session channel carries `boolean single connection`, `string authentication protocol`,
`string authentication cookie`, `uint32 screen`. An incoming display connection is a channel of type `x11` with
`string originator address`, `uint32 originator port` (RFC 4254 section 6.3).

| Id | Strength | Requirement | Source |
|---|---|---|---|
| FWD-11 | MUST | The cookie is encoded in hexadecimal. | RFC 4254 section 6.3.1 |
| FWD-12 | RECOMMENDED | Send a random fake cookie, check it on each connection and put the real one in its place. | RFC 4254 section 6.3.1 |
| FWD-13 | SHOULD | Forwarding stops when the session channel closes; open forwarded channels stay. | RFC 4254 section 6.3.1 |
| FWD-14 | MUST | Reject `x11` opens when X11 forwarding was not requested. | RFC 4254 section 6.3.2 |

## X11 connection setup

The cookie is in the first message an X client sends on a display connection. Its layout is that of the
[X Window System Protocol](https://www.x.org/releases/current/doc/xproto/x11protocol.html), X Version 11, Release 7.7, Appendix B
"Protocol Encoding", sections "Syntactic Conventions" and "Connection Setup". Nothing else of that document is used.

| Octets | Content |
|---|---|
| 1 | byte order: `0x42` most significant first, `0x6C` least significant first |
| 1 | unused |
| 2 | protocol major version |
| 2 | protocol minor version |
| 2 | n, the length of the authorization protocol name |
| 2 | d, the length of the authorization protocol data |
| 2 | unused |
| n | authorization protocol name |
| pad(n) | unused |
| d | authorization protocol data |
| pad(d) | unused |

pad(E) is (4 - (E mod 4)) mod 4. Every two-octet value has the byte order that the first octet names.

## X11 forwarding defaults

| Id | Strength | Requirement | Source |
|---|---|---|---|
| FWD-58 | Design | The fake cookie is 16 random octets per session from the .NET cryptographic random generator. A connection with another cookie is closed, and the display is not connected for it. Neither cookie appears in a log, event or error. | GoldBull design |
| FWD-59 | Design | With `single connection` true, `x11` opens after the first are refused. | RFC 4254 section 6.3.1 |
| FWD-84 | Design | A server listens for X programs on the IPv4 loopback address only, at the first free display from 10 up by default, and only where a forwarding policy allows it. | GoldBull design |
| FWD-85 | Design | The sessions of one connection that forward X11 forward one display. | GoldBull design |
| FWD-86 | Design | A client connects to the display only once a program has shown the substitute cookie. The cookie is data of the channel, so the `x11` open is confirmed first, and a display that cannot be reached closes the channel: the reason 2 of FWD-56 and FWD-57 does not apply. A program has the FWD-57 time to send its setup, and the connection to the display as long again. | GoldBull design |
| FWD-87 | Design | On Linux a client writes to a Unix display socket only when its listener runs as the client's own user, as root or as a user the application names. A display reached by TCP has no such check. | GoldBull design |
| FWD-88 | Design | A server tries at most 1000 display numbers, from the first. | GoldBull design |
| FWD-89 | Design | A server accepts an `x11-req` with an authentication protocol name of 1 to 64 visible ASCII characters, a cookie of 1 to 512 octets in hexadecimal and a screen of at most 65535. | GoldBull design |
| FWD-90 | Design | The cookie of a client's display is 1 to 512 octets. | GoldBull design |
| FWD-91 | Design | With operating system accounts, the port of a display stays bound until the programs of the login are ended and closes every connection after its forwarding ended. A login has at most 16 displays. | GoldBull design |
| FWD-92 | Design | A Windows server takes a connection to the display of an account only from a process of that account. | GoldBull design |
| FWD-93 | Design | A Windows server writes the authority file of a display itself: one entry, family 65535 (any address), empty address, the display number, the protocol and the cookie, each behind its length, numbers in two octets with the most significant first. | X.Org libXau source (FWD-G13) |

## Private channel and request types

| Id | Strength | Requirement | Source |
|---|---|---|---|
| FWD-15 | MUST | A channel type or request of our own or a consumer's uses `name@domain`. | RFC 4251 section 6 |
| FWD-16 | MUST | A peer that does not know it answers OPEN_FAILURE reason 3, or REQUEST_FAILURE. | RFC 4254 sections 4 and 5.1 |

### What an extension contract must express

A plugged-in forwarding type must express: the channel type, its open data, the global requests that set it up with
their reply data, and the accept or reject decision with a failure reason.

## SOCKS

Used by dynamic forwarding (a local SOCKS server that opens `direct-tcpip`) and to reach a server through a SOCKS
proxy. All integers are in network byte order; the version octet is 5.

| Step | Layout | Source |
|---|---|---|
| Method offer | `VER, NMETHODS, METHODS[1..255]` | RFC 1928 section 3 |
| Method choice | `VER, METHOD`; 0 none, 1 GSS-API, 2 user name and password, 0x80 to 0xFE private, 0xFF none | RFC 1928 section 3 |
| User name request | `VER=1, ULEN, UNAME, PLEN, PASSWD` | RFC 1929 section 2 |
| User name reply | `VER, STATUS`; 0 is success | RFC 1929 section 2 |
| Request | `VER, CMD, RSV=0, ATYP, DST.ADDR, DST.PORT`; CMD 1 CONNECT, 2 BIND, 3 UDP ASSOCIATE | RFC 1928 section 4 |
| Reply | `VER, REP, RSV=0, ATYP, BND.ADDR, BND.PORT` | RFC 1928 section 6 |

`ATYP` 1 is 4 octets of IPv4, 3 a name with a one-octet length, 4 is 16 octets of IPv6 (RFC 1928 section 5). `REP`:
0 success, 1 general failure, 2 not allowed, 3 network unreachable, 4 host unreachable, 5 refused, 6 TTL expired,
7 command not supported, 8 address type not supported (section 6).

| Id | Strength | Requirement | Source |
|---|---|---|---|
| FWD-17 | MUST | A client that receives method 0xFF, no acceptable method, closes the connection. | RFC 1928 section 3 |
| FWD-18 | MUST | A server closes the connection within 10 seconds of a failure reply. | RFC 1928 section 6 |
| FWD-19 | MUST | A server closes the connection after a failed password. | RFC 1929 section 2 |
| FWD-20 | SHOULD | Support user name and password. It sends the password in clear text. | RFC 1928 section 3, RFC 1929 section 3 |
| FWD-21 | Design | The local SOCKS server supports CONNECT; BIND and UDP ASSOCIATE get reply 7. | RFC 1928 section 6 |
| FWD-22 | Design | Domain names are passed unresolved to `direct-tcpip`, so the SSH server resolves them. | GoldBull design |

## SOCKS defaults

| Id | Strength | Requirement | Source |
|---|---|---|---|
| FWD-60 | Design | A SOCKS listener bound beyond loopback requires user name and password; a configuration without them stops at start. | GoldBull design |
| FWD-61 | Design | The SOCKS handshake times out after 30 seconds by default, configurable. | FWD-G6 |
| FWD-62 | Design | A wrong version, a method count of 0 or a reserved octet other than 0 closes the connection without a reply; an unknown address type gets reply 8. | GoldBull design, RFC 1928 section 6 for reply 8 |
| FWD-63 | Design | A domain name that is empty or has an octet outside printable US-ASCII gets reply 1 and no channel is opened. | GoldBull design |
| FWD-64 | Design | A SOCKS client offers user name and password only when credentials are configured, and never writes them to a log. | GoldBull design |

## HTTP CONNECT

| Id | Strength | Requirement | Source |
|---|---|---|---|
| FWD-23 | MUST | The request target is `host:port` with an explicit port, and `Host` is sent. | RFC 9110 section 9.3.6, RFC 9112 section 3.2.3 |
| FWD-24 | MUST | A server rejects an empty or invalid port, typically with 400. | RFC 9110 section 9.3.6 |
| FWD-25 | MUST | Any 2xx starts the tunnel right after the header section; other statuses do not. | RFC 9110 section 9.3.6 |
| FWD-26 | MUST | A client ignores `Content-Length` and `Transfer-Encoding` in a 2xx answer; a server sends neither. | RFC 9110 section 9.3.6 |
| FWD-27 | MUST | A 407 carries `Proxy-Authenticate`; the client may retry with `Proxy-Authorization`. | RFC 9110 sections 11.7.1, 11.7.2 and 15.5.8 |
| FWD-28 | MUST | When one side closes, pass on the pending data, then close both and drop the rest. | RFC 9110 section 9.3.6 |
| FWD-29 | SHOULD | A CONNECT server limits the allowed targets. | RFC 9110 section 9.3.6 |
| FWD-30 | MUST | Never generate a bare CR; a response that contains one fails the request. | RFC 9112 section 2.2 |
| FWD-31 | MUST | For `Basic`, no control characters in either part and no colon in the user name. | RFC 7617 section 2 |

`Basic` credentials are base64 of `user:password` (RFC 7617 section 2). A status line is
`HTTP-version SP code SP [reason]`, and the reason is ignored (RFC 9112 section 4).

## HTTP CONNECT defaults

| Id | Strength | Requirement | Source |
|---|---|---|---|
| FWD-65 | Design | A target host that holds a control character or a space is refused before any request is written. | GoldBull design |
| FWD-66 | Design | The response header section is at most 16 KiB and the proxy handshake at most 30 seconds by default, both configurable. | FWD-G7 |
| FWD-67 | Design | No tunnel byte is sent before a 2xx answer; bytes received after the header section belong to the tunnel. | RFC 9110 section 9.3.6 for bytes after the header section, the rest GoldBull design |
| FWD-68 | Design | Proxy credentials go only to the configured proxy, in at most one authenticated retry, and never to a log. | GoldBull design |
| FWD-77 | Design | The local HTTP CONNECT endpoint, when bound beyond loopback, requires authentication by `Basic` or a consumer's authenticator and answers 407 without valid credentials; a configuration without authentication stops at start. | RFC 9110 sections 11.7.1 and 15.5.8, RFC 7617 section 2 |

## PROXY protocol

The header tells a server the original client address when a connection passed through a relay. Section numbers
below are those of the PROXY protocol specification.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| FWD-32 | MUST | The header comes first, sent at once; the receiver processes nothing, including sending the SSH identification, before it has a complete valid header. | section 2 |
| FWD-33 | MUST | A receiver expects the header only where configured to, never guessing whether it is present. | section 2 |
| FWD-34 | SHOULD | Accept the header only from trusted relays. | section 2 |
| FWD-35 | MAY | Abort after a short timeout of at least 3 seconds without a header. | section 2 |
| FWD-36 | MUST | A version 2 receiver implements the binary format. | section 2 |
| FWD-51 | RECOMMENDED | A version 2 receiver also accepts version 1. | section 2 |
| FWD-37 | MUST | Version 1 is `PROXY TCP4\|TCP6\|UNKNOWN src dst sport dport` with single spaces and CRLF, at most 107 bytes. | section 2.1 |
| FWD-38 | MUST | Version 1 numbers have no leading zeros, and only CR LF ends the line: a lone CR or LF does not. | section 2.1 |
| FWD-39 | MUST | With `UNKNOWN`, ignore the rest of the line and use the real addresses. | section 2.1 |
| FWD-40 | MUST | Version 2 starts with `0D 0A 0D 0A 00 0D 0A 51 55 49 54 0A`, then version 2 and command, family and protocol, and a 16-bit length. | section 2.2 |
| FWD-41 | MUST | Command 0 (LOCAL) uses the real addresses and 1 (PROXY) those of the header; any other command closes the connection. | section 2.2 |
| FWD-42 | MUST | Skip exactly the stated length, unknown families and TLVs included. | section 2.2 |
| FWD-43 | MUST | Reject unassigned family or protocol values and partial headers. | section 2.2 |
| FWD-44 | MUST | A supported CRC32C TLV (type 0x03) that does not match makes the connection invalid. | section 2.2.3 |

Address blocks are 12 bytes for IPv4, 36 for IPv6 and 216 for Unix sockets: source address, destination address,
then source and destination ports. A TLV is `type`, 16-bit length, value; types 0xE0 to 0xEF are for applications.

## Trust and timeouts of the PROXY header

| Id | Strength | Requirement | Source |
|---|---|---|---|
| FWD-69 | Design | A connection from an address that is not a trusted relay, on a listener that expects the header, is closed. | FWD-34 |
| FWD-70 | Design | A listener that expects the header waits 5 seconds for it by default, configurable and never below 3. | FWD-35 |

## Call home

RFC 8071 defines call home for NETCONF and RESTCONF only, and says any other use of it with SSH needs its own risk
assessment (section 1.3). What applies to SSH alone is the layering: only the TCP roles are reversed.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| FWD-45 | Design | The SSH server opens the TCP connection; SSH client and server roles, and so the protocol, do not change. | RFC 8071 sections 1 and 1.4 |
| FWD-46 | Design | The listening SSH client validates the host key against a certificate chain or a pinned value before authenticating. | RFC 8071 sections 3.1 and 5 |
| FWD-47 | Design | The client offers only credentials already associated with that host key. | RFC 8071 section 3.1 (C7) |
| FWD-48 | Design | The server closes a connection whose client does not authenticate in time. | RFC 8071 section 4.1 (S5) |
| FWD-49 | Design | A persistent caller sends keepalives (an unknown global request with a reply wanted) and reconnects with backoff. | RFC 8071 section 4.1 (S7) |

The identity of a caller comes from its host key or certificate, never from its source address. Our design of
reconnection, registration and limits is separate from the RFC. Ports 4334 to 4336 belong to NETCONF and RESTCONF and
are not defaults of this library.

## Carriers

Carriers are listed in [the operations requirements](operations.md); these rows give their failure behaviour.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| FWD-71 | Design | A TLS carrier whose certificate is expired, names another host or does not chain to a trusted root fails the connection before any SSH byte is sent. | OPS-62 |
| FWD-72 | Design | A WebSocket carrier closes on a text message; fragmented binary messages are one byte stream and a close frame ends it. | OPS-63 for binary boundaries, the text and close rules GoldBull design |
| FWD-73 | Design | A carrier delivers every byte in order across partial reads and writes; one that ends inside a packet ends the connection as lost. | OPS-61 |
| FWD-74 | Design | A failure in any carrier layer fails the connection and names the layer; there is no fallback to a direct connection. | GoldBull design |
| FWD-75 | Design | A call home listener holds at most 100 unauthenticated callers by default, configurable, and closes further ones. | GoldBull design |
| FWD-76 | Design | A persistent caller waits 1 second before reconnecting, doubling to at most 30 seconds, each with random jitter; both values are configurable. | FWD-49, the values GoldBull design |

## Protocol data and further limits

| Id | Strength | Requirement | Source |
|---|---|---|---|
| FWD-78 | MUST | A SOCKS server answers method 0xFF when it accepts none of the offered methods. | RFC 1928 section 3 |
| FWD-79 | Design | A side buffers at most 1 KiB of X11 setup data while looking for the cookie and closes the channel beyond it. | GoldBull design |
| FWD-80 | MUST | A `direct-tcpip` or `forwarded-tcpip` open carries the host or connected address, the port and the originator address and port. | RFC 4254 section 7.2 |
| FWD-81 | MUST | SOCKS address type 1 is 4 octets, 3 a name of at most 255 octets behind a length octet, 4 is 16 octets. | RFC 1928 section 5 |
| FWD-82 | MUST | A SOCKS client offers methods, then sends its request, and treats a reply other than 0 as a failure. | RFC 1928 sections 3, 4 and 6 |
| FWD-83 | MUST | An HTTP client ignores the reason phrase and treats a line that is not a status line as a failure. | RFC 9112 section 4 |

## Spec gaps

| Id | Source | Readings | Choice and reason |
|---|---|---|---|
| FWD-G1 | RFC 4254 section 7.1 | Port 0 without a reply wanted leaves the client not knowing the port. | The client always asks for a reply. |
| FWD-G2 | RFC 4254 section 7.2 | Which address and port a `forwarded-tcpip` open is matched against. | The requested bind address and port, or the allocated port. |
| FWD-G3 | RFC 4254 section 7.1 | How cancel matches a forwarding requested with port 0. | By the allocated port. |
| FWD-G4 | RFC 4254 section 6.3 | No layout for `x11` display connection data beyond the channel. | The bytes of the X11 connection, unchanged except for the cookie in its [connection setup](#x11-connection-setup). |
| FWD-G5 | RFC 1928 section 3 | GSS-API is mandatory (RFC 1961, not in our sources). | Not offered; the method list is open to a plugged-in method. |
| FWD-G6 | RFC 1928 section 3, RFC 1929 section 2 | No timeouts or limits during the handshake. | Caller-set limits; FWD-61 gives the default timeout. |
| FWD-G7 | RFC 9110 section 9.3.6 | No limit on the response header section. | Caller-set limit; fail beyond it (FWD-66). |
| FWD-G8 | PROXY protocol section 2.2 | Header length is up to 65535 plus 16. | Caller-set limit, default 4 KiB. |
| FWD-G9 | RFC 4254 section 7 | No forwarding of Unix domain sockets; widely used private names exist, but no specification we may read defines them. | Not offered. |
| FWD-G10 | RFC 4254 section 6.3; [IANA registry](https://www.iana.org/assignments/service-names-port-numbers/service-names-port-numbers.xhtml) | IANA registers ports 6000 to 6063 to X; no source of ours says which display each serves. | Display N is port 6000 + N, above 63 too. |
| FWD-G11 | RFC 4254 section 6.3 | No source of ours says how a display name is written or where a local display listens. | `[host]:number[.screen]`. Without a host, or with `unix`, the display is local: on Linux the Unix socket `X<number>` in a directory the application can set, `/tmp/.X11-unix` by default; on Windows the loopback TCP port. |
| FWD-G12 | RFC 4254 section 6.3.1 | A server's X programs need the cookie in their authority file, whose format no source of ours gives. | The application is given the cookie; the library writes no file. With operating system accounts the server writes one: see FWD-G13. |
| FWD-G13 | RFC 4254 section 6.3.1; X.Org libXau 1.0.12 | No document defines the format of the X authority file. | `xauth` writes it on Linux; on Windows the server writes it from the library's source (`AuWrite.c`, `AuGetBest.c`, `Xauth.h`), by the owner's decision in the [source rules](../README.md). |
