# Session resume

Resume keeps the programs of a session running when the network is lost, and attaches the client to them again on a new
connection. It is our own design: no RFC or Internet-Draft specifies it, and it works only between our own client and
server. It uses the extension points of SSH: a `name@domain` name (RFC 4251 section 6), the extension message
(RFC 8308) and a channel type of its own (RFC 4254 section 5). The requirements are in
[the operations requirements](spec/operations.md) and the cases in [the resume cases](test-cases/resume-00001.md).
`GoldBull.Ssh.Resume` holds the client half and what both sides share, and `GoldBull.Ssh.Resume.Server` the server half,
so that a client brings in nothing of a server. It is off by default, and each side enables its own half.

## Threat model

| Party | What it can do |
|---|---|
| Network attacker | Cuts, delays, records, changes and replays traffic. Cannot break the encryption. |
| Unauthenticated peer | Connects and sends anything before it authenticates. |
| Other user | Authenticates as themselves and may have got hold of a secret. |
| Another person on the same account | Logs in to it with a credential of their own and holds a secret. |
| Thief of a secret | Holds a secret and a lesser credential of the same user, such as a restricted key. |
| Lying peer | A client or server that states wrong counts or sizes, or ignores flow control. |

Out of scope: whoever can read the memory of the client or the server, and whoever holds both a current secret and the
credential that started the session. To the server, the latter is the client. People who share a password or a private
key are one user to the server.

Turning resume on has costs that no control removes. A program runs on with nobody attached for as long as the session
is held: an account that is disabled or a key that is revoked in that time cannot attach, but the program runs until
the time is over or an administrator ends it. And someone on the network can still end a session, for example by
corrupting traffic, which ends a connection with a message and not by a loss.

## Threats and controls

| Threat | Control |
|---|---|
| Attaching with a stolen secret | A full new [authentication of the same kind](#who-may-attach) |
| Reaching more than the attaching key allows | The [same credential and restrictions](#who-may-attach), and the policy is asked again |
| Another person on the account taking a session | Only [logins that name a credential](#which-sessions-can-be-resumed) resume |
| Keeping what the server ended on purpose | Only [a lost transport](#held-sessions) holds a session |
| Replaying a secret or recorded traffic | A [secret](#secrets) is valid once; SSH protects the traffic |
| Hiding the feature to weaken it | [Strict key exchange](#negotiation), and there is no weaker form |
| Sending the client to another server | The [same proven host key](#which-server-the-client-attaches-to) |
| Taking over a session that is still connected | Only by [passing every check](#a-session-that-still-looks-connected); it is audited |
| Guessing a secret | 256 bits, and refusals count as failed attempts |
| Learning from a refusal whether a secret exists | [One same refusal](#refusals) |
| Passing the policy by under another channel type | It [is a session channel](#the-channel) to every rule |
| Filling the memory of the server | [Limits](#limits) on sizes, counts and time |
| An unauthenticated peer making the server hold state | [Nothing is held for it](#what-an-unauthenticated-peer-can-make-the-server-hold) |
| Losing or repeating data | [Counts and replay buffers](#data-and-replay) |

## Name

The extension and its channel type share one name, `SshResumeNames.EXTENSION`.

The domain, `gold-bull.in`, is the one the project uses for its private names (RFC 4251 section 6).

## Negotiation

A side that enabled resume sends the extension with the value `1` in `SSH_MSG_EXT_INFO`; another value counts as no
support. A side may send that message because its peer put `ext-info-c` or `ext-info-s` into its first `SSH_MSG_KEXINIT`
(RFC 8308 section 2.1). Resume is used only when both sides sent the extension and the connection has flow control. A
connection with `no-flow-control` (RFC 8308 section 3.3) cannot resume, because the sizes below would bound nothing. A
client opens the channel type only then, and a server otherwise answers it with `SSH_OPEN_UNKNOWN_CHANNEL_TYPE`.

The key exchange covers the markers, and the extension message is encrypted. Removing that message takes dropping
packets at the start of the encrypted stream, which strict key exchange stops (draft-ietf-sshm-strict-kex-03,
experimental in this library). That an attacker cannot hide the extension, and so weaken a session, holds only when
strict key exchange, a feature of that Internet-Draft and not of an RFC, is negotiated; it is on by default. There is no
weaker form of resume: a session whose extension was hidden cannot be resumed at all.

The session tells its caller whether it can be resumed. A client that asked to resume and finds no support reports it,
and never starts a new shell or command in place of the old one.

## Which sessions can be resumed

- **A host key was proven.** A key exchange with a GSS-API method proves no host key, so the client cannot tell later
  that it reached the same server. On such a connection it opens an ordinary `session` channel and sends no secret.
- **The login names a credential.** It passed `publickey`, or it was `password` alone. GSS-API and host-based
  authentication let several people into one account, and the server does not keep who they were. The same holds for
  `keyboard-interactive` without a key, for `none` and for the methods of plug-ins. For such a login the server
  confirms the channel with an empty secret, keeps nothing for it and never holds it.
- **A program runs.** A channel with no shell or command is never held.

## The channel

A resumable session is a channel whose type is the extension name. Its open data and confirmation data are:

| Message | Fields |
|---|---|
| Open, new session | byte 0, uint32 replay size |
| Confirmation of a new session | string secret, empty when the session cannot be resumed |
| Open, attach | byte 1, uint32 n, n times string secret, string next secret, uint64 bytes the client has read |
| Confirmation of an attach | uint64 bytes the server has read |

- The session takes the requests of a `session` channel (RFC 4254 section 6) and starts one shell or command. A
  subsystem is refused. After an attach only `window-change`, `signal` and `break` (RFC 4335) are accepted, also where
  a consumer serves a request of its own on session channels.
- A request handler that a consumer puts in the place of `shell` or `exec` runs on the channel itself. Its session has
  no program that could move and is never held.
- To the authorization policy, the audit and the session recorder it is a `session` channel. Every rule that a server
  has for sessions applies to it, forced commands and recording included.
- There is one stream each way. What the program writes to standard error is sent as ordinary channel data, as with a
  terminal. No extended data is sent, and a side drops any that arrives. One count can then name a position exactly,
  which two streams read on their own could not.
- The replay size is chosen by the client. Both sides give the channel a window of that size and keep that much of what
  they sent. A server accepts 32 KiB up to its own `ReplayBufferSize`, 1 MiB by default, and refuses a new session
  outside that with `SSH_OPEN_RESOURCE_SHORTAGE`.

## Secrets

- A secret is 32 bytes from the cryptographic generator of the platform. The server chooses the first one and the
  client each next one. It travels only inside the encrypted connection, and only to a server that passed the host key
  check.
- The server keeps only the SHA-256 digest of the current secret of a session, and looks a secret up only among the
  sessions of the authenticated user. The client holds secrets in memory and clears them on disposal; they are never
  written to disk, so a session does not outlive the client process. Neither side logs, audits or records one.
- A secret serves one attach. When the server attaches, it installs the next secret of that attach before it answers.
  A refused attach never changes the secret.
- Every attempt carries a fresh next secret. Its candidates are the last secret that the client knows the server to
  have, which is the first one or that of the last successful attach, and the next secrets of all later attempts that
  got no answer, because the server may have acted on any one of them. The server attaches when one candidate is the
  current secret. It refuses a list of none or more than 16, and a next secret that is also a candidate.
- A used secret is so never valid again. A copy of an attach, or an older attempt that arrives after a newer one
  succeeded, does not hold the secret of that success. A network cut in the middle of an attach does not lose the
  session. A client that would need more than 16 candidates gives the session up.

## Who may attach

All of these have to hold:

1. The connection has had a key exchange, host key check and user authentication of its own. A channel opened before
   that is a protocol violation and disconnects with `PROTOCOL_ERROR`, as for any channel (RFC 4252 section 6).
2. The authentication equals the one that started the session: the same user name, the same methods, the same key
   fingerprints and the same key options. Without this, a restricted key of the user and a stolen secret would reach an
   unrestricted shell.
3. One candidate is the current secret.
4. The policy allows it, asked anew for the attaching connection: to open a session, and to make the request that
   started the program. Where a forced command runs in place of that request, the policy is asked about the command
   that runs.
5. Where the policy holds any of this for approval, an approver gives a new one. An approval is for one request of one
   session, so none that was given earlier counts.
6. The attach is written to the audit trail, once the server has accepted the channel. Where that fails, the server
   drops the new connection before any data of the session goes over it, and holds the session again. The secret has
   then been replaced by the next one of that attach.

The server checks the secret and the authentication first, so that nobody else can cause an approval to be asked. It
checks the session and the secret again when it switches, and the switch is atomic. An approval that is pending is
cancelled when the attaching connection ends, and the time of a held session goes on running meanwhile.

### Refusals

An attach is refused as follows.

| Case | Answer | Failed attempt | The held session |
|---|---|---|---|
| Unknown, used or expired secret, another user, another authentication, malformed data | prohibited | Yes | Stays |
| The policy refuses | prohibited | No | Ends |
| An approval is not given | prohibited | No | Stays |
| The policy cannot answer | try later | No | Stays |
| The attach cannot be audited | the new connection is dropped | No | Stays |
| A count that the server cannot serve | connect failed | No | Ends; no data is sent |
| The right secret while no program runs yet, or from the connection that has the session | try later | No | Stays |

"Prohibited" is `SSH_OPEN_ADMINISTRATIVELY_PROHIBITED` with one same description in every case. "Try later" is
`SSH_OPEN_RESOURCE_SHORTAGE`, and "connect failed" is `SSH_OPEN_CONNECT_FAILED` (RFC 4254 section 5.1). Only a caller
with the current secret and the right authentication can get one of those two, so they tell a guesser nothing. A policy
hold is not a refusal.

After "prohibited" or "connect failed" the client gives the session up: it clears its secrets and never presents them
again, so the first refusal that reaches it is the last attempt for that session. A client with many ended sessions on
one server still adds a failed attempt for each, and can reach the lockout of its own address. After "try later" it may
try again.

## Which server the client attaches to

The client remembers the host key it verified for the first connection, and compares the key itself, not only whether
the new one is trusted. It does so during the key exchange, so before it sends a credential or a secret. With another
key, or with a key exchange that proves none, the resume fails and the session can still be resumed on the right
server.

## A session that still looks connected

A server can take minutes to notice that a connection is lost. An attach that passes every check takes the session over:
the server stops reading the old channel and answers with its count. It drops the old connection without a disconnect
message and treats it as lost, so other resumable sessions of that connection are held.

A client that gives up a connection before it has attached drops it without a disconnect message. A message that
arrived would end the session.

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

A session is held only when its transport is lost and neither side announced an end: the carrier ends or fails, or the
peer stops answering. Its program has to run, and the login has to be one that can resume. The client asks for a
program only after it has the confirmation of the channel, so a held session is one whose secret the client received.

| Event | Outcome |
|---|---|
| The transport is lost without a disconnect message | The session is held for 5 minutes by default, then ends. |
| Either side sends `SSH_MSG_DISCONNECT` | The session ends. |
| The server ends the connection or the channel on purpose | The session ends. |
| The client closes the channel | The session ends. |
| The program ends | The server closes the channel; the session ends when the client answers the close. |
| The connection is lost before that answer | Held, with the exit status and unsent output. |
| The client disposes of a session whose connection is lost | Nothing reaches the server; the time runs out. |
| An administrator ends a held session | Its programs end and the secret is refused. |
| The server stops or drains | Every held session ends. |

"On purpose" covers an administrator, an idle or time limit, a protocol error, the policy, and an audit event or a
recording that cannot be written. A client that sees the server close the channel does not resume the session.

A client that receives `SSH_MSG_DISCONNECT` from the server completes the session with that message and attempts no
resume. A transport that ends without one leaves the session open, to be resumed. Where the message of the server does
not arrive, the client learns from the refusal of its resume that the session ended.

The time starts when the connection is lost and stops at an attach. Held sessions are listed with the connections of the
server, marked as held; the list shows no secret.

Only session channels survive. Forwarding channels, listeners, agent forwarding and X11 forwarding end with the
connection and are not set up again, so an agent socket that a program was given stays dead.

The client keeps the last window size it was given and sends it after every attach, so a change made while the
connection was lost, or lost with it, reaches the program. A signal is not kept: one that arrived after an attach could
hit something else than it was meant for, so sending one fails while the connection is lost.

## Limits

| Limit | Value |
|---|---|
| Replay size of a session | 32 KiB up to the server's `ReplayBufferSize`: 1 MiB by default, at most 16 MiB |
| Data not yet sent, also while held | 32 KiB for each direction |
| Resumable sessions of one user, connected and held | 10 by default |
| Held sessions of one user | 5 by default |
| Resumable sessions on the server, connected and held | 256 by default |
| Held sessions on the server | 100 by default |
| Time a session is held | 5 minutes by default, at most 24 hours |
| Candidate secrets of one attach | 16 |

A session that cannot be resumed counts against none of these, as an ordinary session does not.

A new session over the limit of the user or of the server is refused with `SSH_OPEN_RESOURCE_SHORTAGE`. When holding a
session would pass a limit on held sessions, the session whose connection was just lost ends at once, and held sessions
are left as they are. A setting out of range stops the server at start.

For replay the server keeps at most the replay size and 32 KiB of output for each of 256 sessions: about 264 MiB with
the defaults, and about 4 GiB with a replay size of 16 MiB. A held session keeps no input. A connected one can also hold
input that its program has not read, at most one replay size and within the buffered limit of its connection, so the
defaults allow about 520 MiB in all. The programs themselves need their own memory.

## What an unauthenticated peer can make the server hold

Nothing that resume adds. No state is made or looked up before authentication, and a secret is read only from a channel
open, which comes after it. The connection limits before authentication stay as they are. Only an authenticated user
creates held sessions, within the limits above, or presents a secret at all.

## A server with a network process of its own

Where a server runs the network side of each connection in a separate process, that process only reads the channel open
and carries the bytes of the channel. The privileged process keeps the secrets, the logins, the counts and the replay,
judges every attach by its own record of both logins, and holds a session only when the network process says that its
transport was lost. It takes the next bytes of a session only once it has passed the last on, so the sizes above hold
there too. A program runs on in the process of the account that started it, which stays while a held session needs it.
Sessions that a handler of a consumer hosts itself are not kept there.

## Audit

The server writes an event when a session is held (`session-held`), attached (`session-attached`, with the old and the
new connection id), refused (`session-attach-refused`), and ended while held (`session-ended`, with the cause). No event
holds a secret or session data. An attach that cannot be written is refused, and a
session whose hold cannot be written is not held. A recorded session stays one recording across its connections.

## What the libraries have to offer

`GoldBull.Ssh.Resume` and `GoldBull.Ssh.Resume.Server` use public contracts only. Those that resume needs, and that any
other extension can use:

| Contract | What it gives |
|---|---|
| `SshChannelOptions.IsSession`, `IsProgramRunning` | A channel of another type name is a session channel to every rule; one that takes over a program starts none |
| `ISshDroppableConnection` | Whether a connection has ended or has flow control, what ended it, and dropping it without a disconnect message |
| `ISshServerSessionChannelHandler`, `ISshServerSessionOpenRequest`, `ISshServerHostedSession` | Running a session over a channel of the handler, moving it to another connection under its policy, audit and recorder, the authenticated user, whether the transport was lost, and counting a failed attempt |
| `ISshServerDetachableSessions`, `ISshServerDetachableSession` | Listing and ending held sessions with the connections of the server |
| `ISshServerResumeStore`, `ISshServerSessionOpenRequest.ResumeStore` | Reading a channel open in one process and keeping the sessions in another |
| `ISshServerKeySource`, `SshConnectionIdentity.ExpectedHostKey` | The host key that the key exchange of a connection proved, and requiring one |

The client drops, without a disconnect message, a connection whose peer stops answering its keepalives. A server sends
none of its own, so it notices a lost connection when the transport fails, or when an attach takes the session over.
