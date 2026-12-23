# Session resume

Resume keeps the programs of a session running when the network is lost, and attaches the client to them again on a new
connection. It is our own design: no RFC or Internet-Draft specifies it, and it works only between our own client and
server. It uses the extension points of SSH: a `name@domain` name (RFC 4251 section 6), the extension message
(RFC 8308) and a channel type of its own (RFC 4254 section 5). The requirements are in
[the operations requirements](spec/operations.md) and the cases in [the resume cases](test-cases/resume-00001.md).
`GoldBull.Ssh.Resume` holds both sides. It is off by default.

## Threat model

| Party | What it can do |
|---|---|
| Network attacker | Cuts, delays, records, changes and replays traffic. Cannot break the encryption. |
| Unauthenticated peer | Connects and sends anything before it authenticates. |
| Other user | Authenticates as themselves and may have got hold of a secret. |
| Thief of a secret | Holds a secret and a lesser credential of the same user, such as a restricted key. |
| Lying peer | A client or server that states wrong counts or sizes, or ignores flow control. |

Out of scope: whoever can read the memory of the client or the server, and whoever holds both the current secret and
the credential that started the session. To the server, the latter is the client.

Turning resume on has a cost that no control removes: a program runs on with nobody attached for as long as the session
is held. An account that is disabled or a key that is revoked in that time cannot attach, but the program runs until
the time is over or an administrator ends it.

## Threats and controls

| Threat | Control |
|---|---|
| Attaching with a stolen secret | A full new [authentication of the same kind](#who-may-attach) |
| Reaching more than the attaching key allows | The [same credential and restrictions](#who-may-attach), and the policy is asked again |
| Replaying a secret or recorded traffic | A [secret](#secrets) is valid once; SSH protects the traffic |
| Hiding the feature to weaken it | [Negotiation](#negotiation) is protected; there is no weaker form |
| Sending the client to another server | The [same host key](#which-server-the-client-attaches-to) |
| Taking over a session that is still connected | Only by [passing every check](#a-session-that-still-looks-connected); it is audited |
| Guessing a secret | 256 bits, and refusals count as failed attempts |
| Learning from a refusal whether a secret exists | [One same refusal](#refusals) |
| Passing the policy by under another channel type | It [is a session channel](#the-channel) to every rule |
| Filling the memory of the server | [Limits](#limits) on sizes, counts and time |
| An unauthenticated peer making the server hold state | [Nothing is held for it](#what-an-unauthenticated-peer-can-make-the-server-hold) |
| Losing or repeating data | [Counts and replay buffers](#data-and-replay) |

## Name

The extension and its channel type share one name, `SshResumeNames.EXTENSION`.

**The domain in the name is a placeholder.** The project has not yet chosen the domain of its private extensions, so the
name ends in `.invalid`, which RFC 2606 keeps free of real use. The name changes before the first release; nothing may
depend on its value.

## Negotiation

A side that enabled resume sends the extension with the value `1` in `SSH_MSG_EXT_INFO` (RFC 8308); another value
counts as no support. Resume is used only when both sides sent it and the connection has flow control. A connection
with `no-flow-control` (RFC 8308 section 3.3) cannot resume, because the sizes below would bound nothing. A client
opens the channel type only then, and a server otherwise answers it with `SSH_OPEN_UNKNOWN_CHANNEL_TYPE`.

The extension message is encrypted. Removing it takes dropping packets at the start of the encrypted stream, which
strict key exchange stops and which is on by default. An attacker who does hide it gets a session that cannot be
resumed, never a weaker resume. The session tells its caller whether it can be resumed. A client that asked to resume
and finds no support reports it, and never starts a new shell or command in place of the old one.

## The channel

A resumable session is a channel whose type is the extension name. Its open data and confirmation data are:

| Message | Fields |
|---|---|
| Open, new session | byte 0, uint32 replay size |
| Confirmation of a new session | string secret |
| Open, attach | byte 1, string secret, string next secret, uint64 bytes the client has read |
| Confirmation of an attach | uint64 bytes the server has read |

- The session takes the requests of a `session` channel (RFC 4254 section 6) and starts one shell or command. A
  subsystem is refused. After an attach only `window-change`, `signal` and `break` are accepted.
- To the authorization policy, the audit and the session recorder it is a `session` channel. Every rule that a server
  has for sessions applies to it, forced commands and recording included.
- There is one stream each way. What the program writes to standard error is sent as ordinary channel data, as with a
  terminal. No extended data is sent, and a side drops any that arrives. One count can then name a position exactly,
  which two streams read on their own could not.
- The replay size is chosen by the client. Both sides give the channel a window of that size and keep that much of what
  they sent. A server refuses a new session with a size under 32 KiB or over its own setting, with
  `SSH_OPEN_RESOURCE_SHORTAGE`.

## Secrets

- A secret is 32 bytes from the cryptographic generator of the platform. The server chooses the first one and the
  client each next one. It travels only inside the encrypted connection, and only to a server that passed the host key
  check.
- The server keeps only the SHA-256 digest of the current secret of a session, and looks a secret up only among the
  sessions of the authenticated user. The client holds it in memory and clears it on disposal; it is never written to
  disk, so a session does not outlive the client process. Neither side logs, audits or records a secret.
- A secret serves one attach. The server replaces it with the next secret of that attach before it answers. Attaches of
  one session are handled one at a time.
- An answer can be lost, and the client then does not know whether the server has switched. It sends the same two
  secrets again until an attach is answered. The server attaches when either of them is the current one: the first if
  the earlier attempt never arrived, the second if it did. So exactly one secret is valid at any time, and a network
  cut in the middle of an attach does not lose the session. An attach whose two secrets are equal is refused.

## Who may attach

All of these have to hold:

1. The connection has had a key exchange, host key check and user authentication of its own. A channel opened before
   that is a protocol violation and disconnects with `PROTOCOL_ERROR`, as for any channel (RFC 4252 section 6).
2. The authentication equals the one that started the session: the same user name, the same methods, the same key
   fingerprints and the same key options. Without this, a restricted key of the user and a stolen secret would reach an
   unrestricted shell.
3. One of the two secrets is the current one.
4. The policy allows the attaching connection to open a session and to make the request that started the program, with
   the same command.

### Refusals

An attach is refused as follows.

| Case | Answer | The held session |
|---|---|---|
| Unknown, used or expired secret, another user, another kind of authentication, malformed data | prohibited | Stays |
| The policy refuses | prohibited | Ends |
| The policy cannot answer | prohibited | Stays |
| A count that the server cannot serve | connect failed | Ends; no data is sent |

"Prohibited" is `SSH_OPEN_ADMINISTRATIVELY_PROHIBITED` with one same description in every case, and each one counts as
a failed authentication attempt. "Connect failed" is `SSH_OPEN_CONNECT_FAILED` (RFC 4254 section 5.1).

## Which server the client attaches to

The client remembers the host key it verified for the first connection, and compares the key itself, not only whether
the new one is trusted. It does so during the key exchange, so before it sends a credential or a secret. With another
key the resume fails and the session can still be resumed on the right server.

## A session that still looks connected

A server can take minutes to notice that a connection is lost. An attach that passes every check takes the session over:
the server stops reading the old channel, answers with its count and ends the old connection. Other resumable sessions
of that connection are held as after any loss.

## Data and replay

A count is the number of bytes of channel data that a side has read from the channel and passed on, over the whole life
of the session. A side stops reading the old channel before it states its count. What had arrived and was not read is
dropped, and the peer sends it again.

A side writes to the channel in pieces of at most 32 KiB. It keeps the last bytes that were completely sent, as many as
the replay size, and the piece being written. A receiver grants window only as data is read (RFC 4254 section 5.2), so
what was completely sent is never further ahead of the count of the peer than the replay size. An honest peer can
always be served, and no acknowledgement message is needed. A peer that grants more window than it reads can only make
its own resume fail.

After an attach each side sends from the count that the other stated, then what is new, then the end of file if it had
sent one. A count cannot be served when it is above what was given to the channel, or more than the replay size below
what was completely sent.

While the session is held, a write takes data until 32 KiB are unsent and then waits, and a read waits. The program
sees neither an error nor an end of input. The server keeps no input for replay; the client keeps it.

## Held sessions

| Event | Outcome |
|---|---|
| The connection ends in any way not listed below | The session is held for 5 minutes by default, then ends. |
| The client disconnects with `SSH_DISCONNECT_BY_APPLICATION` | Nothing is held. |
| The client closes the channel | The session ends. |
| The client disposes of a session whose connection is lost | Nothing reaches the server; the time runs out. |
| The program ends while held | Exit status and unsent output are kept for the next attach. |
| An administrator ends it | Its programs end and the secret is refused. |
| The server stops or drains | Every held session ends. |

The time starts when the connection is lost and stops at an attach. Held sessions are listed with the connections of the
server, marked as held; the list shows no secret.

Only session channels survive. Forwarding channels, listeners, agent forwarding and X11 forwarding end with the
connection and are not set up again, so an agent socket that a program was given stays dead. A signal or window change
that was sent while the connection was lost is not repeated.

## Limits

| Limit | Value |
|---|---|
| Replay size of a session | 1 MiB by default; 32 KiB up to the setting of the server, at most 16 MiB |
| Data not yet sent, also while held | 32 KiB for each direction |
| Resumable sessions of one user, connected and held | 10 by default |
| Held sessions of one user | 5 by default |
| Held sessions on the server | 100 by default |
| Time a session is held | 5 minutes by default, at most 24 hours |

A new session over the limit of the user is refused with `SSH_OPEN_RESOURCE_SHORTAGE`. When holding a session would
pass the limit of the user or of the server, the session whose connection was just lost ends at once, and held sessions
are left as they are. With the defaults the replay buffers of all held sessions stay near 100 MiB, whatever the clients
send; the programs themselves need their own memory. A setting out of range stops the server at start.

## What an unauthenticated peer can make the server hold

Nothing that resume adds. No state is made or looked up before authentication, and a secret is read only from a channel
open, which comes after it. The connection limits before authentication stay as they are. Only an authenticated user
creates held sessions, within the limits above, or presents a secret at all.

## Audit

The server writes an event when a session is held, attached (with the old and the new connection id), refused, and ended
while held, with the cause. No event holds a secret or session data. A recorded session stays one recording across its
connections.

## What the server has to offer

`GoldBull.Ssh.Resume` uses public contracts only. The server side therefore needs public contracts to:

- run a session whose channel outlives its connection, under the policy, audit and recorder of a `session` channel;
- read the authenticated user of the connection that opens a channel, with methods, fingerprints and key options;
- ask the authorization policy, and count a failed authentication attempt;
- list and end held sessions with the connections of the server, and audit the events above.
