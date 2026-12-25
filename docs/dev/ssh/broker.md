# Connection broker

The broker lets several processes of one user share one authenticated SSH connection. It is our own design and protocol,
and no standard defines it. It uses the data types of RFC 4251 section 5 and the channel rules of RFC 4254. The
requirements are in [the operations requirements](spec/operations.md) and the cases in
[the broker cases](test-cases/broker-00001.md). `GoldBull.Ssh.Broker` holds the broker and its client.

## Threat model

| Party | Trust |
|---|---|
| Other local users and their processes | Hostile. They must not reach the endpoint, and a client must not talk to an endpoint of theirs. |
| Processes of the same user | Trusted as the user. The protocol gives a client no key, credential, session secret or channel of another client. |
| SSH server | May be hostile. It must not reach a broker client with a channel nobody asked for. |

Out of scope: an administrator of the machine, code that reads the memory of the user's processes, and a hostile
process of the same user that takes over the endpoint. Such a process can replace the socket, or add an instance of the
pipe, and stand between a client and the broker, where it sees and changes what that client sends and receives.

A process that may use a shared connection can do on the server what the account can: run commands, start subsystems
and open TCP connections from the server. It needs no access to the key for that. The same holds for a key that asks for
a confirmation, which is asked when the connection is made and not for each process. Sharing is for a user who accepts
this, and is off by default.

## Threats and controls

| Threat | Control |
|---|---|
| A malicious local user connects to the broker | [Endpoint rights and the peer check](#who-may-connect) |
| A remote machine opens the pipe | The pipe refuses remote clients. |
| Socket or pipe squatting: the name is taken before the broker starts | [The broker fails, and the client sends nothing](#taking-the-name) |
| A false broker impersonates the client that connects to it (Windows) | [The client allows identification only](#peer-checks) |
| Another user swaps the endpoint, a directory above it or a link | [Owned directories and a check of the connected end](#who-may-connect) |
| Stale socket of a broker that was killed | [Replaced only by the holder of the lock](#taking-the-name) |
| Two brokers start at once and one removes the other's socket | [The lock](#taking-the-name) |
| A process has a password or key used on a server of its choice | [The resolver binds each credential](#what-a-client-may-ask-for) |
| A client of the protocol names another client's channel | [Numbers belong to one client](#channels) |
| A client of the protocol asks for keys or session secrets | [No message carries them](#what-a-client-never-gets) |
| Sharing gives a process a forwarding another one asked for | [Forwarding is never shared](#what-is-shared) |
| Requests that differ in user, key or policy share a connection | [All of the target must be equal](#what-is-shared) |
| A rotated or revoked key keeps serving new requests | [The credentials must be those that opened the connection](#what-is-shared) |
| A client sends large, partial, unknown, silent or many messages | [Limits](#limits) |
| A client stops reading | [Flow control and a bounded queue](#flow-control) |
| One client's request makes the server end the shared connection | [Requests and opens are bounded](#channels) |
| The server opens a channel or floods requests | [The broker refuses or drops them](#what-a-client-never-gets) |
| A process without elevation uses an elevated broker | [No elevated start unless set](#who-may-connect) |
| A command runs twice after a failure | [Nothing is sent again](#lifetime-and-loss) |

## Parts

- **Broker** (`SshBroker`): a long-lived process of the user. It holds the connections and, through an
  `ISshBrokerTargetResolver`, the credentials. A client names a target; it never sends a credential. The broker cannot
  ask a client anything, so the credentials and the host key policy of a target must work without a question.
- **Client** (`SshBrokerClient`): gives an `ISshConnection` whose channels the broker carries.

Sharing is off by default. A client with sharing off makes its own connection with the same resolver and never looks for
an endpoint; a broker with sharing off creates none. A client never starts a broker. With sharing on and no broker at
the endpoint, the client fails; it does not connect on its own instead.

## What a client may ask for

A client chooses the host, port, user, credential profile and host key policy of CONNECT, so these are not to be
trusted. A process could otherwise name its own server and a lenient policy, and be sent the password of a profile.

The resolver MUST bind each credential profile, the default one included, to the hosts, ports, users and host key
policies it may be used with, and return no identity for any other combination. Such a policy MUST be strict: it trusts
only keys already known for that host, never an unknown or changed one.

The broker also refuses a resolved identity, with FAILED code 1, when it has no `Credentials` or no `HostTrust` of its
own, or when its `HostTrust` has an `UnknownKeys` policy. What is registered with the client is never used in their
place. The broker cannot judge a verifier; that is the resolver's part.

## Who may connect

Processes of the user that runs the broker, on the same machine.

The broker does not start in an elevated process on Windows, or with the effective user id 0 on Linux, unless
`SshBrokerOptions.AllowElevated` is set: every process of that user can use what it holds.

### Linux

The endpoint is a Unix domain socket of mode 0600 in a directory of mode 0700, both owned by the user. Every directory
above it is owned by the user or root and is not writable by group or others. The directory, the socket and the lock
file must not be links; a link higher up is resolved, and the directories it leads to are checked the same way. An
abstract socket name is not accepted, since it has no rights.

The broker creates a missing directory and then checks it like an existing one, as another process may have made it
meanwhile. It does not start, and a client does not connect, when any of these rules does not hold.

The default is `goldbull-ssh/broker.sock` under `XDG_RUNTIME_DIR`, or `.goldbull-ssh/<machine name>/broker.sock` under
the home directory when that variable is not set. A value that is not an absolute path is an error. A path too long for
a socket stops the start.

A home directory may be on a network file system that several machines share. The machine name keeps their sockets and
locks apart. Such a file system may not allow a socket or honour a lock, and where it does not honour locks, two brokers
of one machine could remove each other's socket. Set `Endpoint` to a directory on a local file system there.

### Windows

The endpoint is a named pipe whose owner is the user, whose access list grants that user only, and which refuses remote
clients with a deny entry for the network SID. The default name holds the user's SID. The owner is set explicitly, as an
elevated process would otherwise give it to the administrators group.

### Peer checks

Both sides ask the operating system about the other end (`ISshBrokerIdentityCheck`). A check that fails or throws is a
refusal. Another user is closed with nothing sent, and the refusal is audited. A configured endpoint follows the same
rules as the default one. A process id is never used to decide who the peer is, since another process can get it.
The rules of the socket's files hold besides the check, so a replaced check cannot relax them.

On Linux:

- The broker asks for the user of the peer of the connected socket before it reads a byte.
- The client checks the directories and the socket before it connects, and the user of the peer of the connected socket
  before it sends a byte.

On Windows the system names the user of a pipe client only after the server has read from the pipe:

- The broker reads the four length bytes of the first message, impersonates the client, takes the user SID from that
  token and reverts. It parses and acts on nothing before the check has passed.
- The client connects at the identification level, so that the other end can learn who it is and cannot act as it. A
  client whose user the broker cannot read is refused.
- The client reads the owner of the pipe from the handle it has opened and sends nothing unless that is its own user.
  The name is not checked before it connects.

## Taking the name

While it runs, the broker holds an exclusive lock, so a second broker fails to start and a running one is never replaced
by another broker.

On Linux the lock is on a file next to the socket, named after it with `.lock` added: a regular file of mode 0600 owned
by the user, opened without following a link, and never deleted, since a second broker could then lock a new file of the
same name. The system releases the lock of a broker that was killed. A socket file that is left over is removed only
when all of this holds: the lock is held, the file is a socket owned by the user, and nothing answers on it. In every
other case the start fails and nothing is removed or changed.

On Windows the broker creates the pipe as its first instance and keeps one instance open until it ends, so the name is
never free while it runs. Another user who holds the name first can keep the broker from starting, but gets nothing from
a client.

## What is shared

Two requests share a connection only when host, port, user, credential profile and host key policy are all equal,
compared byte for byte. The broker asks the resolver for each request, so a target the resolver now refuses is not
served from an open connection. Each new connection runs its own host key check and authentication. Requests for a
target whose connection is being made wait for it, when their credentials are those it is being made with. A failed
attempt is not kept.

A CONNECT is served from an open connection only when the resolver answers it with the credentials that opened that
connection. Compared are the host, port and user name of the resolved identity, its `ExpectedHostKey`, and each method in
order with what it says of its credential (`ISshComparableAuthenticationMethod`):

| Method | Says |
|---|---|
| `publickey` | the public keys of its signers, a certificate included |
| `hostbased` | the public host key, the client host name and the user name on it |
| Every other method of the libraries | nothing |

A secret cannot be compared without being read, and the same method instance may give another one by now. So an identity
with a method that says nothing, a password among them, is **never shared**: each CONNECT makes a connection of its own,
which ends when its client has left. A resolver that knows which version of a secret it holds can return a method of its
own that implements the interface and says that version.

The carrier connector and the host trust of the identity are not compared. The verifier of the latest request is the one
that judges the host keys before the connection is [used again](#lifetime-and-loss).

When the credentials of a target are not those of its open connection, the broker makes a new one and gives the old one
to no further CONNECT. Clients that have the old one keep it: their channels go on, and they can open more, until they
leave or the connection has been without a channel for the idle time. An old connection that nobody has ends at once. To
cut off a key that must not be used any longer, revoke it at the server, or restart the broker.

A forwarding reaches whoever can use the connection (see RFC 9987 section 10 for the agent), so none is shared:

- A target that asks for forwarding (agent, X11 or remote) is never sent to the broker. The client makes a connection of
  its own.
- The broker requests no forwarding on a shared connection: it passes on no forwarding request and sends no global
  request.

## What a client never gets

Through the protocol, a client gets none of these:

- Passwords, private keys, passphrases, session keys and the session identifier. No message carries them.
  `ISshConnection.SessionId` of a shared connection is empty, and so is `PeerExtensions`.
- The connection itself: it cannot send a global request, start a key exchange or disconnect. Disposing its
  `ISshConnection` closes its own channels only.
- Channels of another client.
- Channels the server opens. The broker gets an `ISshClient` with no channel handler and no forwarding, so such an open
  is refused with `SSH_MSG_CHANNEL_OPEN_FAILURE`. `AddSshBroker` makes that client and refuses one with a handler or a
  forwarding; who creates `SshBroker` directly gives it such a client.
- Server requests other than `exit-status`, `exit-signal` and `xon-xoff`. The first two are passed on once for each
  channel, and of `xon-xoff` only the latest one waits for a slow client.
- Error text of the broker. A failure is a code and a fixed phrase, never the text of an exception, which may name
  files or accounts.

## Messages

Every message is a 32 bit length, then that many bytes: a version byte (1), a type byte and the fields, encoded as RFC
4251 section 5 encodes them. Names and text are UTF-8; channel, open and request data are bytes.

| Type | Name | Direction | Fields |
|---|---|---|---|
| 1 | CONNECT | to broker | uint32 request, string host, uint32 port, string user, string credential profile, string host key policy |
| 2 | CONNECTED | to client | uint32 request, uint32 connection, then the eight names of `SshNegotiatedAlgorithms` as strings |
| 3 | FAILED | to client | uint32 request, uint32 code, string text |
| 4 | OPEN | to broker | uint32 request, uint32 connection, string channel type, string channel open data |
| 5 | OPENED | to client | uint32 request, uint32 channel |
| 6 | DATA | both | uint32 channel, uint32 data type (0 data, 1 standard error), string data |
| 7 | WINDOW | both | uint32 channel, uint32 bytes |
| 8 | REQUEST | both | uint32 channel, string request name, boolean want reply, string request data |
| 9 | REPLY | to client | uint32 channel, boolean success |
| 10 | EOF | both | uint32 channel |
| 11 | CLOSE | both | uint32 channel |
| 12 | DISCONNECTED | to client | uint32 connection, uint32 reason |

The algorithm names are in the order of the properties of the record, with an empty string for no MAC.

### Version and order

The client speaks first. There is no negotiation: a message of another version closes the client, so a broker and a
client of different versions do not work together. So do a length above 262144, a message cut short, an unknown type, a
type sent in the wrong direction, fields that do not parse or leave bytes over, a DATA with no bytes, and a number the
client was not given. Only that client is closed. A client that receives such a message from a broker closes the
endpoint.

The client chooses the request numbers of CONNECT and OPEN, and the answer repeats it. The code of FAILED for CONNECT
is one of these:

| Code | Meaning |
|---|---|
| 1 | target refused |
| 2 | not reached |
| 3 | host key refused |
| 4 | authentication failed |
| 5 | other |
| 6 | too many shared connections |
| 7 | a field is out of range |

A field is out of range when the host or user name has more than 255 bytes, the profile or policy name more than 256, or
the port is outside 1 to 65535. For OPEN the code is a reason code of RFC 4254 section 5.1.

### Channels

The channel types are `session` and `direct-tcpip`; an OPEN of another type is answered with FAILED, code 3. The open
data is empty for a session and, for `direct-tcpip`, the fields of RFC 4254 section 7.2. A client sends DATA of type 0
only; standard error flows from the server.

A client may send these requests: `pty-req`, `env`, `shell`, `exec`, `subsystem`, `window-change`, `signal` and `break`
(RFC 4335). Any other, forwarding requests included, is not passed on and is answered with a failed REPLY when one is
wanted. The replies of one channel come in the order of its requests (RFC 4254 section 5.4). A request from the server
never asks the client for a reply.

An OPEN or a REQUEST whose SSH message would have a payload of more than 32768 bytes, the size every implementation has
to accept (RFC 4253 section 6.1), is not sent to the server: the OPEN is answered with FAILED, code 1, and the REQUEST
with a failed REPLY when one is wanted. A server could otherwise end the connection for all clients over it.

Connection and channel numbers are the broker's own. A connection number stands for one shared connection, and a client
that asks for it again is given the same number. A number is used once in the life of the broker, and a client may name
only the numbers it was given, so no client can name what belongs to another.

A channel closes as RFC 4254 section 5.3 describes: each side sends CLOSE once, and the number is gone when both have.
Until the client's CLOSE arrives, the broker drops what the client still sends for a channel the broker closed. DATA or
a second EOF after the client's own EOF, and anything for a channel after its own CLOSE, closes the client. The broker
sends CLOSE after the data and requests that came before the server's close.

### Flow control

No DATA is sent without window. Each direction of a new channel starts with none, and each side grants it with WINDOW,
as RFC 4254 section 5.2 does with `SSH_MSG_CHANNEL_WINDOW_ADJUST`. More data than was granted, or a grant that takes a
window above 4294967295, closes the client. So both ends can always read the stream, and a stalled channel holds up no
other.

The broker reads a channel's data from the server only while the client has window for it and the client's queue has
room, so a client that stops reading stops the server's window. When a client's window is used up, the broker still
reads one byte of each kind and holds it, since only a read says that the data ended, and no window holds that back. A connection carries at most 64 channels, and each has a
64th of `MaximumBufferedBytes`: half is the window it gives the server, half the most the broker has read and not yet
written to the client. A stalled channel holds only its own share, and one connection never holds more than
`MaximumBufferedBytes` of undelivered server data. Towards the server, the broker grants a client at most 64 KiB for a
channel and grants more as the server takes it.

What waits to be written to a client is bounded too, whatever window the client grants. A CONNECT, an OPEN and a REQUEST
that wants a reply count as unanswered until the answer has been written, so a client that stops reading and goes on
asking reaches the limit and is closed. A write that makes no progress closes the client as well.

## Limits

| Limit | Value |
|---|---|
| Length of a message | 262144 bytes |
| Time for the first message after a client connects | 10 seconds |
| Time for a message to arrive after its first byte | 30 seconds |
| Time a write to a client may make no progress | 30 seconds |
| Messages waiting to be written to one client | 2 MiB, of which channel data 1 MiB |
| Clients connected at once | 64 |
| CONNECT, OPEN and REQUEST of one client not yet answered or passed on | 64 |
| Shared connections at once | 32 |
| Channels of one client | 32 |
| Channels of one shared connection | 64 |
| SSH payload of a channel open or channel request | 32768 bytes |
| Undelivered server data of one connection | `MaximumBufferedBytes`, 16 MiB by default, at least 2 MiB |
| Client data held for one channel | 64 KiB |
| Time a connection without channels stays | `IdleTimeout`, 10 minutes by default, positive and at most 49 days |
| Time to connect to the endpoint, also when a starting broker asks whether a left-over socket still answers | 10 seconds |
| Data in one DATA message the broker sends | 32 KiB |
| Piece of a message written to a client, each under the time without progress | 32 KiB |
| Size that a message made only as it is written counts for among the waiting messages | 64 bytes |
| Links followed while the directories of a Unix endpoint are checked | 32 |

These limits are GoldBull design; no specification sets them.

The limit of 32 counts every connection the broker holds, one that is no longer shared included, so profiles that are
never shared can have 32 clients at once.

A client beyond the client limit is closed when it connects. Passing the length, a time, the waiting messages or the
unanswered limit closes the client. A CONNECT that needs one more shared connection is answered with FAILED, code 6, and
an OPEN beyond a channel limit with FAILED, code 4 (resource shortage). The broker does not start with a
`MaximumBufferedBytes` below the least value. Only `MaximumBufferedBytes` and `IdleTimeout` can be
set; their least and largest values are fixed, as are all the other limits.

## Audit

The broker audits each peer it refuses, each CONNECT with its target and outcome, and each `exec`, `shell` and
`subsystem` request and `direct-tcpip` OPEN with what it asks for. Every event names the process id of the peer, as the
system gave it, for the record only. A request whose event the audit sink does not take is refused. No event holds a
credential of the broker.

## Lifetime and loss

The broker runs until it is disposed or its process ends. It writes no credential and no state to disk.

Before the broker gives an open connection to a CONNECT, and before each OPEN on one, it asks the host key verifier
about the keys the connection trusted. A key that is revoked or rejected by now ends the connection for every client
with the reason HOST_KEY_NOT_VERIFIABLE: the OPEN fails with code 2, and the CONNECT is served by a new connection,
which verifies the server anew. A lookup that fails, or takes more than 30 seconds, gives nothing: CONNECT is answered
with code 5, OPEN with code 2, and the connection is kept.

A shared connection lasts while it has a channel, and then for the idle time. That time also runs for a connection on
which no channel was ever opened. When a connection ends, for that reason or because the server or the network ends it,
the broker sends DISCONNECTED to every client that was given it, and then CLOSE for each of its channels. The reason is
a code of RFC 4253 section 11.1, or 0, the broker's own value for no reason. An OPEN for an ended connection is answered
with FAILED, code 2.

- A client that goes away has its channels closed, and what it was still waiting for is given up. The other clients
  and the connection go on.
- When the broker goes away, its clients' calls fail with a lost connection. A client never sends a command a second
  time and does not reconnect on its own.
