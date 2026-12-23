# Connection broker

The broker lets several processes of one user share one authenticated SSH connection. It is our own design and protocol,
and no standard defines it. It uses the data types of RFC 4251 section 5 and the channel rules of RFC 4254. The
requirements are in [the operations requirements](spec/operations.md) and the cases in
[the broker cases](test-cases/broker-00001.md). `GoldBull.Ssh.Broker` holds the broker and its client.

## Threat model

| Party | Trust |
|---|---|
| Other local users and their processes | Hostile. They must not reach the endpoint, and a client must not talk to an endpoint of theirs. |
| Processes of the same user | May use a shared connection. Must never obtain its keys, credentials or session secrets, or reach another client's channels. |
| SSH server | May be hostile. It must not reach a broker client with a channel nobody asked for. |

Out of scope: an administrator of the machine, and code that reads the memory of the user's processes.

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
| A false broker impersonates the client that connects to it (Windows) | The client does not allow the other end to impersonate it. |
| The endpoint is swapped or is a link to something else | [Owned directory, no links followed, the connected end checked](#who-may-connect) |
| Stale socket of a broker that was killed | [Replaced only by the holder of the lock](#taking-the-name) |
| Two brokers start at once and one removes the other's socket | [The lock](#taking-the-name) |
| A client reads or writes another client's channel | [Numbers belong to one client](#channels) |
| A client asks for keys, passwords or session secrets | [No message carries them](#what-a-client-never-gets) |
| Sharing gives a process a forwarding another one asked for | [Forwarding is never shared](#what-is-shared) |
| Requests that differ in user, key or policy share a connection | [All of the target must be equal](#what-is-shared) |
| A client sends large, partial, unknown or many messages | [Limits](#limits) |
| A client stops reading | [Flow control for each channel](#flow-control) |
| The server opens a channel or floods requests | [The broker refuses or drops them](#what-a-client-never-gets) |
| A command runs twice after a failure | [Nothing is sent again](#lifetime-and-loss) |

## Parts

- **Broker** (`SshBroker`): a long-lived process of the user. It holds the connections and, through an
  `ISshBrokerTargetResolver`, the credentials. A client names a target; it never sends a credential. The broker cannot
  ask a client anything, so the credentials and the host key policy of a target must work without a question.
- **Client** (`SshBrokerClient`): gives an `ISshConnection` whose channels the broker carries.

Sharing is off by default. A client with sharing off makes its own connection with the same resolver and never looks for
an endpoint; a broker with sharing off creates none. A client never starts a broker. With sharing on and no broker at
the endpoint, the client fails; it does not connect on its own instead.

## Who may connect

Processes of the user that runs the broker, on the same machine.

### Linux

The endpoint is a Unix domain socket of mode 0600 in a directory of mode 0700, both owned by the user. The broker
creates a missing directory. It does not start when an existing one is owned by another user or open to group or others.
An abstract socket name is not accepted, since it has no rights. Links are not followed.

The default is `goldbull-ssh/broker.sock` in the directory `XDG_RUNTIME_DIR` names, or `.goldbull-ssh/broker.sock` in
the home directory when it is not set. The default is never in a directory that others can write to. A path too long
for a socket stops the start.

### Windows

The endpoint is a named pipe whose owner is the user, whose access list grants that user only, and which refuses remote
clients. The default name holds the user's SID. The owner is set explicitly, as an elevated process would otherwise
give it to the administrators group. Run the broker without elevation: every process of the user can use what it holds.

### Peer checks

Both sides ask the operating system about the other end (`ISshBrokerIdentityCheck`). A check that fails or throws is a
refusal.

- The broker checks the user of each peer before it reads a byte. Another user is closed with nothing sent, and the
  refusal is audited.
- The client checks that the endpoint belongs to its own user before it connects, and the user of the connected end
  before it sends a byte. The second check holds even if the name was replaced between the two.

A configured endpoint follows the same rules as the default one.

## Taking the name

While it runs, the broker holds an exclusive lock: on Linux on a file next to the socket, on Windows by creating the
pipe as its first instance. A second broker does not get it and its start fails, so a running broker is never replaced.

A socket file that is left over is removed only when all of this holds: the lock is held, the file is a socket owned by
the user, and nothing answers on it. The system releases the lock of a broker that was killed. In every other case the
start fails and nothing is removed or changed. Another user who holds the pipe name can keep the broker from starting,
but gets nothing from a client.

## What is shared

Two requests share a connection only when host, port, user, credential profile and host key policy are all equal,
compared byte for byte. The broker asks the resolver for each request, so a target the resolver now refuses is not
served from an open connection. Each new connection runs its own host key check and authentication. Requests for a
target whose connection is being made wait for it. A failed attempt is not kept.

A target that asks for forwarding (agent, X11 or remote) is never sent to the broker: the client makes a connection of
its own, so that no other process gains the forwarding.

## What a client never gets

- Passwords, private keys, passphrases, session keys and the session identifier. No message carries them.
  `ISshConnection.SessionId` of a shared connection is empty, and so is `PeerExtensions`.
- The connection itself: it cannot send a global request, start a key exchange or disconnect. Disposing its
  `ISshConnection` closes its own channels only.
- Channels of another client.
- Channels the server opens. The broker gets an `ISshClient` with no channel handler and no forwarding, so such an open
  is refused with `SSH_MSG_CHANNEL_OPEN_FAILURE`.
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
type sent in the wrong direction, fields that do not parse or leave bytes over, and a number the client was not given.
Only that client is closed. A client that receives such a message from a broker closes the endpoint.

The client chooses the request numbers of CONNECT and OPEN, and the answer repeats it. The code of FAILED is, for
CONNECT, 1 (target refused), 2 (not reached), 3 (host key refused), 4 (authentication failed) or 5 (other). For OPEN it
is the reason code of RFC 4254 section 5.1. A host or user name of more than 255 bytes, a profile or policy name of more
than 256 bytes and a port outside 1 to 65535 are answered with FAILED.

### Channels

The channel types are `session` and `direct-tcpip`; an OPEN of another type is answered with FAILED, code 3. The open
data is empty for a session and, for `direct-tcpip`, the fields of RFC 4254 section 7.2.

A client may send these requests: `pty-req`, `env`, `shell`, `exec`, `subsystem`, `window-change`, `signal` and
`break`. Any other, forwarding requests included, is not passed on and is answered with a failed REPLY when one is
wanted. The replies of one channel come in the order of its requests (RFC 4254 section 5.4). A request from the server
never asks the client for a reply.

Connection and channel numbers are the broker's own. A number is used once in the life of the broker, and a client may
name only the numbers it was given, so no client can name what belongs to another.

A channel closes as RFC 4254 section 5.3 describes: each side sends CLOSE once, and the number is gone when both have.
Until the client's CLOSE arrives, the broker drops what the client still sends for a channel the broker closed. The
broker sends CLOSE after the data and requests that came before the server's close.

### Flow control

No DATA is sent without window. Each direction of a new channel starts with none, and each side grants it with WINDOW,
as RFC 4254 section 5.2 does with `SSH_MSG_CHANNEL_WINDOW_ADJUST`. More data than was granted, or a grant that takes a
window above 4294967295, closes the client. So both ends can always read the stream, and a stalled channel holds up no
other.

The broker reads a channel's data from the server only while the client has window for it, so a client that stops
reading stops the server's window. It opens each channel with a window of a 64th of `MaximumBufferedBytes`, and a
connection carries at most 64 channels. A stalled channel holds only its own share, and one connection never holds more
than `MaximumBufferedBytes` of undelivered server data. Towards the server, the broker grants a client at most 64 KiB
for a channel and grants more as the server takes it.

## Limits

| Limit | Value |
|---|---|
| Length of a message | 262144 bytes |
| Time for a message to arrive after its first byte | 30 seconds |
| Clients connected at once | 64 |
| CONNECT, OPEN and REQUEST of one client not yet answered or passed on | 64 |
| Channels of one shared connection | 64 |
| Undelivered server data of one connection | `MaximumBufferedBytes`, 16 MiB by default, at least 2 MiB |
| Client data held for one channel | 64 KiB |
| Time a connection without channels stays | `IdleTimeout`, 10 minutes by default |

A client beyond the client limit is closed when it connects. Passing the length, time or waiting limit closes the
client. An OPEN on a connection with 64 channels is answered with FAILED, code 4 (resource shortage). The broker does
not start with a `MaximumBufferedBytes` below the least value. All but the two settings are fixed.

## Lifetime and loss

The broker runs until it is disposed or its process ends. It writes no credential and no state to disk.

A shared connection lasts while it has a channel, and then for the idle time. That time also runs for a connection on
which no channel was ever opened. When a connection ends, for that reason or because the server or the network ends it,
the broker sends DISCONNECTED to every client that was given it, with the reason code of RFC 4253 section 11.1 or 0, and
then CLOSE for each of its channels. An OPEN for an ended connection is answered with FAILED, code 2.

- A client that goes away has its channels closed, and what it was still waiting for is given up. The other clients
  and the connection go on.
- When the broker goes away, its clients' calls fail with a lost connection. A client never sends a command a second
  time and does not reconnect on its own.
