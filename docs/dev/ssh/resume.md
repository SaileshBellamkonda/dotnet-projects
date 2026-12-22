# Session resume

Resume keeps the programs of a session running when the network is lost, and attaches the client to them again on a new
connection. It is our own private extension. The requirements are in
[the operations requirements](spec/operations.md) and the cases in [the resume cases](test-cases/resume-00001.md).
`GoldBull.Ssh.Resume` holds both sides.

## Threat model

| Party | What it can do |
|---|---|
| Network attacker | Cut, delay, record and replay traffic; cannot break the encryption. |
| Thief of a resume secret | Holds a secret, their own valid account, or both. |
| Lying peer | A server or client that states wrong offsets. |

A secret alone attaches nothing: resume needs a new key exchange, host key check and authentication as the same user.

## Name

The extension and its channel type share one name, `SshResumeNames.EXTENSION`.

**The domain in the name is a placeholder.** The project has not yet chosen the domain of its private extensions, so the
name ends in `.invalid`, which RFC 2606 keeps free of real use. The name changes before the first release; nothing may
depend on its value.

## Negotiation

Off by default. A side that enabled it sends the extension with the value `1` in `SSH_MSG_EXT_INFO` (RFC 8308). Resume
is used only when both sent it: a client opens the channel type below only then, and a server answers it with
`SSH_OPEN_UNKNOWN_CHANNEL_TYPE` otherwise.

## The channel

A resumable session is a channel whose type is the extension name. It takes the requests of a `session` channel
(RFC 4254 section 6). Its open data and confirmation data are:

| Message | Fields |
|---|---|
| Open, new session | byte 0 |
| Confirmation of a new session | string secret |
| Open, attach | byte 1, string secret, uint64 bytes the client has received |
| Confirmation of an attach | string new secret, uint64 bytes the server has received |

The received counts are the bytes of channel data and extended data together, over the whole life of the session.

- The secret is 32 random bytes, sent only inside the encrypted connection, usable once, and bound to the user. Each
  attach replaces it.
- An unknown, used or expired secret, another user's secret and a session the policy now refuses all get one same
  `SSH_OPEN_ADMINISTRATIVELY_PROHIBITED` with one same description. Each counts as a failed authentication attempt and
  leaves a held session as it was, except that a policy refusal ends it.
- An attach whose offset the server cannot serve (more than it sent, or older than its buffer) gets
  `SSH_OPEN_CONNECT_FAILED`, and the session and its program end. No data is sent.

## Replay

Each side keeps the last bytes it sent on the channel, 1 MiB by default. Window adjustments acknowledge data: a side
never has more unacknowledged data outstanding than its buffer holds, so an honest peer can always be served. After an
attach each side sends from the offset the other stated, then goes on. A program that writes while its session is held is
stopped by the window, as for a slow reader.

## Host key

The client remembers the host key it verified for the first connection. When the new connection shows another one, also a
trusted one, the client fails the resume and sends no secret.

## Held sessions

| Event | Outcome |
|---|---|
| The connection is lost | The session is held for 5 minutes by default, then its programs end. |
| The client disconnects with `SSH_DISCONNECT_BY_APPLICATION` | Nothing is held. |
| A limit of the user is reached | A further session is refused; a further held session ends at once. |
| An administrator ends it | Its programs end and the secret is refused. |

Held sessions are listed with the connections of the server, marked as held. Only session channels survive: forwarding
channels and listeners end with the connection.

A client that asked to resume and finds no support reports it. It never starts a new shell or command in place of the old
one.
