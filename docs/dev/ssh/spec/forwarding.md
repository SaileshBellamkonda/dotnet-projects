# SSH forwarding, proxy and call home requirements

Requirements for TCP/IP and X11 forwarding, private channel types, SOCKS, HTTP CONNECT, the PROXY protocol and call
home. Paraphrased from RFC 4254 (sections 6.3 and 7), RFC 1928 and 1929 (SOCKS), RFC 9110, 9112 and 7617 (HTTP),
RFC 8071 (call home), RFC 4251 (private names) and the published PROXY protocol specification (versions 1 and 2). Each requirement has an id, a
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

## Spec gaps

| Id | Source | Readings | Choice and reason |
|---|---|---|---|
| FWD-G1 | RFC 4254 section 7.1 | Port 0 without a reply wanted leaves the client not knowing the port. | The client always asks for a reply. |
| FWD-G2 | RFC 4254 section 7.2 | Which address and port a `forwarded-tcpip` open is matched against. | The requested bind address and port, or the allocated port. |
| FWD-G3 | RFC 4254 section 7.1 | How cancel matches a forwarding requested with port 0. | By the allocated port. |
| FWD-G4 | RFC 4254 section 6.3 | No layout for `x11` display connection data beyond the channel. | The bytes of the X11 connection, unchanged except for the cookie. |
| FWD-G5 | RFC 1928 section 3 | GSS-API is mandatory (RFC 1961, not in our sources). | Not offered; the method list is open to a plugged-in method. |
| FWD-G6 | RFC 1928 section 3, RFC 1929 section 2 | No timeouts or limits during the handshake. | Caller-set limits. |
| FWD-G7 | RFC 9110 section 9.3.6 | No limit on the response header section. | Caller-set limit; fail beyond it. |
| FWD-G8 | PROXY protocol section 2.2 | Header length is up to 65535 plus 16. | Caller-set limit, default 4 KiB. |
| FWD-G9 | RFC 4254 section 7 | No forwarding of Unix domain sockets; widely used private names exist, but no specification we may read defines them. | Not offered. |
