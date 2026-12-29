# SSH operations and library design requirements

Requirements for audit, session recording, access policy, defences, administration, the connection broker, session
resume, per-user execution and the carriers. Sources are RFC 5424, 5425 and 5426 (syslog), Ecma-48 (5th edition, control functions),
NIST SP 800-92 (log management) and NISTIR 7966 (SSH access management). Single rows also cite RFC 4251, 4252,
4253, 4254, 8308 and 9987 and the PROXY protocol specification. Most of these features have no protocol
specification: they are our own design. Such features interoperate only between peers built from these libraries and are off unless stated.

Strength "Design" marks a GoldBull design choice: its source column names the section or gap that supports
or explains it, or says "GoldBull design" when no document does. A rule the source states without a keyword is
listed as MUST, and advice worded without a keyword as SHOULD.

## Audit events

| Id | Strength | Requirement | Source |
|---|---|---|---|
| OPS-1 | Design | Emit a structured event for connection, the result of each key exchange (on a server, re-exchanges included), each authentication attempt, channel, command, subsystem, forwarding, file operation, policy decision, change of a user's own authorized keys or certificates, admin action and disconnect. | NIST SP 800-92 section 4.2 |
| OPS-2 | Design | An authentication event names user, method, source address, result and, for keys, the SHA-256 fingerprint. | NISTIR 7966 section 5.1.2, NIST SP 800-92 section 4.2 |
| OPS-3 | Design | Never record passwords, passphrases, private keys, one-time codes or channel data in an event. | NIST SP 800-92 section 5.1.3 |
| OPS-4 | Design | Each event carries a UTC time, a sequence number and a connection identifier. | RFC 5424 sections 6.2.3 and 7.3.1 |
| OPS-5 | Design | Events are chained: each holds a digest of its predecessor, so removal or change is detected. The chain head can be exported. | NIST SP 800-92 section 5.1.3 |
| OPS-6 | Design | Audit sinks are public contracts; several may run together. | GoldBull design |
| OPS-7 | Design | When a sink fails, a configurable policy either refuses the operation or continues and counts the loss. | NIST SP 800-92 section 5.1.3 |
| OPS-8 | Design | Queues are bounded; dropped events are counted and reported. | NIST SP 800-92 sections 4.4 and 5.1.1 |
| OPS-67 | Design | The chain digest is SHA-256 over a canonical encoding of the event, its sequence number and the previous digest. | GoldBull design |
| OPS-68 | Design | A verifier names the first event that breaks the chain. Loss of the newest events shows only against a head exported earlier. | GoldBull design |
| OPS-69 | Design | Several writers and a restart extend one chain without a fork. | GoldBull design |

## Telemetry

| Id | Strength | Requirement | Source |
|---|---|---|---|
| OPS-70 | Design | Logs, traces and metrics cover connections, authentication, channels, forwarding and transfers, under an activity source and a meter named `GoldBull.Ssh.<area>`. | GoldBull design |
| OPS-71 | Design | No password, passphrase, prompt answer, private key or channel data appears in a log, span or metric at any level. | GoldBull design |
| OPS-72 | Design | No user, host, address, path, command or session identifier is a metric tag; an algorithm or channel name from a peer maps to a known value or `other`. | GoldBull design |

## Syslog export

| Id | Strength | Requirement | Source |
|---|---|---|---|
| OPS-9 | MUST | A message is `<PRI>1 SP TIMESTAMP SP HOSTNAME SP APP-NAME SP PROCID SP MSGID SP STRUCTURED-DATA [SP MSG]`; PRI is facility times 8 plus severity. | RFC 5424 sections 6 and 6.2.1 |
| OPS-10 | MUST | Field limits: host name 255, application 48, process 128, message id 32 printable ASCII characters; `-` when absent. | RFC 5424 section 6 |
| OPS-11 | MUST | Timestamps use upper-case `T` and `Z`, at most 6 fraction digits and no leap seconds. | RFC 5424 section 6.2.3 |
| OPS-12 | MUST | Own SD-IDs are `name@<private enterprise number>`, unique within a message, names at most 32 characters. | RFC 5424 sections 6 and 6.3.2 |
| OPS-13 | MUST | Parameter values are UTF-8 with `"`, `\` and `]` escaped by a backslash. | RFC 5424 section 6.3.3 |
| OPS-14 | MUST | A UTF-8 MSG starts with the byte order mark, in shortest form. | RFC 5424 section 6.4 |
| OPS-15 | SHOULD | Keep control characters out of MSG by escaping peer-supplied text (TRN-21). | RFC 5424 sections 6.4 and 8.2 |
| OPS-16 | SHOULD | The `meta` element's `sequenceId` starts at 1 and lets a collector see loss. | RFC 5424 section 7.3.1 |
| OPS-17 | MUST | Over TLS each message is framed as `length SP message`; the sender is the TLS client, default port 6514. | RFC 5425 sections 4.1 and 4.3 |
| OPS-18 | MUST | TLS authentication supports certificate path validation and certificate fingerprints. | RFC 5425 sections 4.2.1 and 4.2.2 |
| OPS-19 | MUST | Send `close_notify` before closing a TLS connection. | RFC 5425 section 4.4 |
| OPS-20 | MUST | A receiver processes messages of up to 2048 octets. | RFC 5425 section 4.3.1 |
| OPS-66 | SHOULD | A receiver processes messages of up to 8192 octets; the exporter keeps events within that. | RFC 5425 section 4.3.1 |
| OPS-21 | MUST | Over UDP one datagram holds one message; default port 514; checksums stay on. | RFC 5426 sections 3.1, 3.3 and 3.6 |
| OPS-22 | SHOULD | Use TLS; UDP only on a provisioned network, as it loses and reorders messages without notice. | RFC 5426 sections 4.3, 4.4 and 5 |

The TLS 1.2 cipher suite RFC 5425 section 4.2 requires is an old one; see OPS-G2.

## Session recording

| Id | Strength | Requirement | Source |
|---|---|---|---|
| OPS-23 | Design | Recording is off by default. It stores output, resize and exit with timing in a replayable format of our own, with a version number. | GoldBull design |
| OPS-24 | Design | Input is recorded only when asked for, since it can hold passwords. | NIST SP 800-92 section 5.1.3 |
| OPS-25 | Design | A recording is chained or signed, written append-only and readable only by those allowed. | NIST SP 800-92 section 5.1.3 |
| OPS-26 | Design | Retention, size limits, rotation and the behaviour when storage is full are configurable. | NIST SP 800-92 sections 4.2 and 5.1.2 |
| OPS-73 | Design | A reader refuses a recording with an unknown format version or a broken chain, and says where it broke. | GoldBull design |

## Terminal control sequences

Needed to turn terminal output into text for search, automation prompts and safe display. Table references are those
of Ecma-48.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| OPS-27 | MUST | A control sequence is CSI, parameter bytes 0x30 to 0x3F, intermediate bytes 0x20 to 0x2F, a final byte 0x40 to 0x7E. CSI is `ESC [` or 0x9B. | Ecma-48 section 5.4 |
| OPS-28 | MUST | Parameters are separated by `;`, empty ones take the default; a first byte 0x3C to 0x3F marks private use. | Ecma-48 sections 5.4.1 and 5.4.2 |
| OPS-29 | MUST | C1 controls appear as `ESC` plus 0x40 to 0x5F in 7-bit form, and as 0x80 to 0x9F in 8-bit form. | Ecma-48 section 5.3 |
| OPS-30 | MUST | A control string (APC, DCS, OSC, PM, SOS) runs from its opener to ST. | Ecma-48 section 5.6 |
| OPS-31 | Design | In UTF-8 streams, decode characters first, then treat U+0080 to U+009F as C1. | GoldBull design |
| OPS-32 | Design | The parser bounds a sequence to 4096 bytes and a control string to 65536 bytes by default, and recovers from malformed input. | GoldBull design |
| OPS-33 | Design | Text from a peer shown on a terminal or written to a log has its control characters escaped (TRN-21). | RFC 5424 section 8.2 |
| OPS-74 | Design | Automation matches text with the control sequences removed, also when a sequence is split across reads. | Ecma-48 section 5.4 |
| OPS-75 | Design | Every wait for a prompt has a time limit, a buffer limit and a match time limit, by default 30 seconds, 64 KiB and 1 second. | GoldBull design |
| OPS-76 | Design | An answer marked secret is sent once for its step, and the side that sends it never logs it, records it or puts it in an error. | GoldBull design |
| OPS-94 | Design | Automation reads output in pieces of at most 4096 bytes. Before it sends, it takes what has already arrived, and fails the step when that is more than 16 times the buffer limit. In its transcript the first 4 or more characters of a secret at the end of the output count as the secret showing again. | GoldBull design |

## Access policy and provisioning

| Id | Strength | Requirement | Source |
|---|---|---|---|
| OPS-34 | Design | A replaceable policy decides on login, shell, command, subsystem, forwarding target, bind address and file path; no answer means deny. | NISTIR 7966 section 5.1.1 |
| OPS-35 | Design | A key can be limited to commands and source addresses; automated keys should be. | NISTIR 7966 section 5.1.2 |
| OPS-36 | Design | Root or administrator login and forwarding are off unless enabled. | NISTIR 7966 section 5.1.1 |
| OPS-37 | Design | Authorized keys can live where the account owner cannot write them. | NISTIR 7966 section 5.1.2 |
| OPS-38 | Design | Keys can carry an expiry and an owner; last use is recorded so unused keys can be reviewed. | NISTIR 7966 sections 5.1.2 and 5.2 |
| OPS-39 | Design | Policy can hold a request until an approver accepts it, with a time limit; no answer denies. | NISTIR 7966 section 5.2 |
| OPS-40 | Design | Idle sessions and channels end after configurable times. | NISTIR 7966 section 5.1.1 |
| OPS-77 | Design | A deny rule wins over an allow rule, and what no rule allows is denied. | GoldBull design |
| OPS-78 | Design | A command rule compares the exact string the handler receives; no shell parsing is assumed. | GoldBull design |
| OPS-79 | Design | A forwarding rule is checked against the address that is then connected to, and a path rule against the normalised path that is then used. A path rule names operations, and making a file, folder or link, or renaming into a folder, is Create, which a rule for Write alone does not cover. | GoldBull design |
| OPS-93 | Design | A server, a client and the broker can mask the secrets of a command line before they store it; when that fails, none of the line is stored. | GoldBull design |
| OPS-80 | Design | An approval is bound to one user, action and session and used once; the requester cannot give it. | NISTIR 7966 section 5.2 |

## Defences

| Id | Strength | Requirement | Source |
|---|---|---|---|
| OPS-41 | Design | Limit attempts and time before authentication as the authentication requirements say. | RFC 4252 section 4 |
| OPS-42 | Design | Rate limit connections; by default 100 new ones a second (20 from one source address) and 100 unauthenticated in total, 10 per source address. | GoldBull design |
| OPS-43 | Design | Repeated failures lock out a source or account, by default 10 in 10 minutes for 15 minutes, with state for at most 10000 entries. | GoldBull design |
| OPS-44 | Design | Allow and deny lists of address ranges, checked before key exchange; deny wins. | GoldBull design |
| OPS-45 | Design | Behind a relay, limits use the address from a trusted PROXY header. | PROXY protocol section 2 |
| OPS-46 | Design | Bound, per connection and by default: 100 channels, 64 global requests and 16 channel opens pending, 16 MiB buffered (`MaximumBufferedBytes`; without flow control see CON-52) and 1 MiB of handshake memory. Also: 128 requests of one channel waiting for an answer (`MaximumPendingChannelRequests`), 1 MiB of waiting request data, global and channel together (`MaximumPendingRequestBytes`; a request on its own is taken whatever its size) and 4096 answers to the peer waiting to be sent (`MaximumQueuedReplies`), each ending the connection with PROTOCOL_ERROR beyond it; and 256 environment variables a channel (`MaximumChannelEnvironmentVariables`), a further one answered with CHANNEL_FAILURE. | GoldBull design |
| OPS-81 | Design | An IPv4-mapped IPv6 address counts as its IPv4 address in lists, limits and lockout. | GoldBull design |
| OPS-82 | Design | Failures for one account never block it for every source. Over a threshold for the account, by default 100 in 10 minutes, each answer for it is delayed 2 seconds and an event is raised. | GoldBull design |

## Administration

| Id | Strength | Requirement | Source |
|---|---|---|---|
| OPS-47 | Design | Administrators can list, watch and end sessions, reload configuration and drain before shutdown. | GoldBull design |
| OPS-48 | Design | The administration interface is local only unless an authenticated transport is configured. | GoldBull design |
| OPS-49 | Design | Watching a session is an audited action; policy decides who may do it and whether the user is told. | NIST SP 800-92 section 4.2 |
| OPS-50 | Design | A reload applies to new connections; an invalid configuration leaves the old one in force. | GoldBull design |
| OPS-51 | Design | Draining stops accepting, waits a time limit, then disconnects with reason BY_APPLICATION. | RFC 4253 section 11.1 |
| OPS-83 | Design | Every administration action needs an authorised principal and is audited; with no authoriser configured, all are refused. | GoldBull design |
| OPS-84 | Design | A watcher reads output only, through a bounded buffer; a slow or failed watcher never delays the watched session, and lost output is marked. | GoldBull design |

## Connection broker

| Id | Strength | Requirement | Source |
|---|---|---|---|
| OPS-52 | Design | A local broker lets processes share one authenticated connection by opening channels on it; the protocol is our own. | RFC 4254 section 5 |
| OPS-53 | Design | The endpoint is a Unix domain socket or named pipe only its owner can reach, and the peer identity is checked. | RFC 9987 section 10 |
| OPS-54 | Design | The broker shares a connection only between requests for the same host, port, user, credentials and policy. A request is given an open connection only when the credentials resolved for it are those that opened it; credentials that cannot be compared without reading a secret or signing are never shared. | GoldBull design |
| OPS-55 | Design | Credentials and keys never leave the broker; sharing is off by default and a connection idle for 10 minutes, configurable, ends. | GoldBull design |
| OPS-85 | Design | Broker messages carry a protocol version and are at most 256 KiB; another version or a longer message closes that client. | GoldBull design |
| OPS-86 | Design | A broker client reaches only the channels it opened and never reads keys, credentials or session secrets; losing it closes only its channels. | GoldBull design |
| OPS-87 | Design | A broker replaces only a stale endpoint of its own user; an endpoint owned by another user is refused by broker and client. | GoldBull design |

## Session resume

| Id | Strength | Requirement | Source |
|---|---|---|---|
| OPS-56 | Design | Resume is a private extension under `name@domain` names, used only when both peers advertise it; it is off by default. | RFC 4251 section 6, RFC 8308 section 2.5 |
| OPS-57 | Design | A resumed connection runs a new key exchange and full host and user authentication before anything is attached again. | GoldBull design |
| OPS-58 | Design | A session is bound to a secret of at least 256 bits known only inside the encrypted connection, usable once, and to the same user. | GoldBull design |
| OPS-59 | Design | Both sides keep replay buffers with byte offsets, 1 MiB per channel and direction by default; what cannot be replayed fails the resume. | GoldBull design |
| OPS-60 | Design | A held session expires after a configurable time and counts against the user's limits; admins see and can end it. | GoldBull design |
| OPS-88 | Design | The resume secret is replaced at each resume. A used, expired or unknown secret, or another user, gets one same refusal, which counts as an attempt and leaves the held session. | GoldBull design |
| OPS-89 | Design | A client resumes only when the server shows the host key it verified for the first connection. | GoldBull design |
| OPS-90 | Design | Session channels are resumed; forwarding channels and listeners end when the connection is lost. | GoldBull design |
| OPS-91 | Design | A client that asked to resume and finds no support reports it; it never starts a new session in place of the old one unasked. | GoldBull design |

## Per-user execution

A server that uses operating system accounts runs each session as the account that logged in, and reads network bytes
only in an unprivileged process of one connection. The part that holds the keys and takes the decisions is the
authority; the part that reads the network is the protocol side. The authority runs in the server's own process, the
default, or in a separate privileged monitor process. These rules are our own design; the clauses of RFC 4252 and
RFC 4253 they rest on are named in the source column.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| OPS-95 | Design | With operating system accounts, shells, commands, SFTP, agent forwarding and port forwarding run as the account that logged in, on Linux and Windows. | GoldBull design |
| OPS-96 | Design | With operating system accounts, network bytes are parsed only in an unprivileged process that serves one connection. That process drops or restricts its identity, and checks that it did, before it handles a byte. | GoldBull design |
| OPS-97 | Design | A failed precondition of separation or of accounts stops the server at start or closes the connection. Nothing falls back to the server's own identity. | GoldBull design |
| OPS-98 | Design | A host that does not use operating system accounts keeps the behaviour it has when the authority runs in its own process. | GoldBull design |
| OPS-99 | Design | The authority builds the server's KEXINIT, the random cookie included, negotiates from both lists itself, runs the server side of the key exchange method, computes the exchange hash and signs it with the host key. | RFC 4253 sections 7.1 and 8; GoldBull design |
| OPS-100 | Design | The exchange hash of the first key exchange is the session identifier and stays it for the connection. The authority keeps the one it computed and accepts none from the protocol side. | RFC 4253 section 7.2 |
| OPS-101 | Design | The authority offers no operation that signs bytes chosen by the protocol side. A host key signs only the exchange hash of a key exchange the authority ran, and the proof of host keys over data the authority built. | RFC 4253 section 8; GoldBull design |
| OPS-102 | Design | For `publickey` and `hostbased` the authority assembles the signed data from its own session identifier and the fields of the request, looks up the key and verifies the signature. A key query without a signature is its own operation and logs nobody in. | RFC 4252 sections 7 and 9 |
| OPS-103 | Design | Passwords, keyboard-interactive answers, GSS-API tokens and custom methods are checked in the authority. It holds the GSS-API context and verifies the MIC over its own session identifier. | RFC 4252 section 8, RFC 4256 section 3, RFC 4462 section 3 |
| OPS-104 | Design | Only the authority marks a connection logged in, after every required method, the account checks and the audit of the login have succeeded. The login record (user, methods, key fingerprints, key restrictions) is the authority's state and never an argument from the protocol side. | RFC 4252 section 5.1; GoldBull design |
| OPS-105 | Design | A change of user name or service discards partial success. The authority counts attempts and user names and times the login. | RFC 4252 sections 4 and 5 |
| OPS-106 | Design | Each request to the authority is valid in one of three states: before login, logged in, closing. After login no request carries a user name. | RFC 4252 section 5.3; GoldBull design |
| OPS-107 | Design | Programs and streams belong to the authority and are named by identifiers it issues. A request with any other identifier is refused. A connection can be attached to and detached from them. | GoldBull design |
| OPS-108 | Design | A monitor treats every message of a network process as hostile. An unknown, oversized, malformed, out-of-state or too frequent request ends that process and is audited. | GoldBull design |
| OPS-109 | Design | The monitor's audit events are authoritative. Events of a network process are marked as reported. No password, token or environment value is recorded. | NIST SP 800-92 section 5.1.3 |
| OPS-110 | Design | To the authority a connection is a byte stream and a reported address, not a socket. | GoldBull design |

## Carriers

A carrier is the byte stream under SSH. SSH itself is unchanged by any of them.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| OPS-61 | Design | A carrier is any ordered, reliable, two-way byte stream, and is replaceable. | RFC 4253 section 4 (byte transparent stream); GoldBull design (ordered and reliable) |
| OPS-62 | Design | TLS carrier: SSH inside TLS, with certificate validation on by default. Host key verification still applies. | GoldBull design |
| OPS-63 | Design | WebSocket carrier: SSH bytes in binary messages whose boundaries carry no meaning. | GoldBull design |
| OPS-64 | Design | Proxy carriers and the PROXY protocol follow the forwarding requirements; call home likewise. | GoldBull design |
| OPS-65 | Design | Carriers can be stacked, for example TLS inside an HTTP CONNECT tunnel. | GoldBull design |

## Spec gaps

| Id | Source | Readings | Choice and reason |
|---|---|---|---|
| OPS-G1 | RFC 5424 section 6.3.2 | An SD-ID needs a private enterprise number, and we have none. | A required setting of the syslog exporter; only tests use the example number 32473 of the RFC. |
| OPS-G2 | RFC 5425 section 4.2 | It requires TLS_RSA_WITH_AES_128_CBC_SHA, an old suite on which platform defaults differ. | The exporter sets no cipher suite policy of its own; the .NET and operating system configuration decides whether the suite is offered. |
| OPS-G3 | RFC 5424 section 6.1 | Over-long messages may be truncated or discarded. | Shorten variable values before sending and mark the event. |
| OPS-G4 | RFC 5424 section 8.4 and 8.7 | Syslog gives no replay or integrity protection. | OPS-5 chaining inside the event. |
| OPS-G5 | RFC 5426 section 3.2 | Safe datagram size depends on the path. | Default 1180 octets for UDP. |
| OPS-G6 | Ecma-48 section 5.6 | An OSC ended by BEL instead of ST is outside the standard. | Treat BEL as ending an OSC when reading, so one missing ST does not swallow the following output. |
| OPS-G7 | Ecma-48 section 5.4 | Longer or endless sequences are allowed. | Cap them (OPS-32). |
| OPS-G8 | NISTIR 7966 section 5 | It gives organisational practice, not library behaviour. | Only what a library can enforce or record is taken. |
| OPS-G9 | NIST SP 800-92 section 4.2 | No retention periods or event list is prescribed. | Both are configuration; OPS-1 is our default list. |
| OPS-G10 | OPS-46 | No reason code for more than 64 pending global requests, more than 16 pending channel opens or handshake memory over 1 MiB. | PROTOCOL_ERROR for the requests; OPEN_FAILURE with RESOURCE_SHORTAGE for an open; KEY_EXCHANGE_FAILED for the memory. |
| OPS-G11 | OPS-7, OPS-8 | No default queue size or failure policy. | 10000 events per sink. By default an operation is refused when a sink fails or its queue is full; the other setting carries it out. Both count the loss. |
| OPS-G12 | OPS-26 | No default size limit or behaviour when storage is full. | 100 MiB for one recording file, then a new part; no retention limit. When storage fails, the recorded session ends and new ones are refused, unless configured to continue unrecorded with an audit event. |
| OPS-G13 | OPS-39, OPS-40 | No default times. | An approval times out after 5 minutes; no idle limit is set. |
| OPS-G14 | OPS-44, OPS-43, OPS-42 | No reason code for a refused connection. | Deny list and lockout: HOST_NOT_ALLOWED_TO_CONNECT. Rate and concurrency limits: TOO_MANY_CONNECTIONS (TRN-G34). Both follow the server identification, with no KEXINIT. |
| OPS-G15 | OPS-42, OPS-43 | What one IPv6 source is. | IPv6 sources are counted by their /64 prefix by default. |
| OPS-G16 | OPS-50, OPS-51, OPS-84 | The drain time, what a reload does to existing sessions and the watcher buffer size. | Drain waits 30 seconds by default. Sessions set up before a reload keep their configuration; limits on new connections and attempts apply at once, and counted failures are kept. A reload keeps the listener and the audit trail. A watcher buffer holds 1 MiB by default. |
| OPS-G17 | OPS-60 | No default lifetime for a held session. | 5 minutes. |
| OPS-G18 | RFC 4252 section 7 | The signed data names a session identifier but not who computes it when authentication runs in another process than the transport. | The process that verifies computes it, from a key exchange it ran itself, so a signature made for another connection does not verify. |
