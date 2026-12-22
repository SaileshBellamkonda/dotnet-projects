# Connection broker

The broker lets several processes of one user share one authenticated SSH connection. It is our own design and protocol.
The requirements are in [the operations requirements](spec/operations.md) and the cases in
[the broker cases](test-cases/broker-00001.md). `GoldBull.Ssh.Broker` holds the broker and its client.

## Threat model

| Party | Trust |
|---|---|
| Other local users and their processes | Hostile. They must not reach the endpoint, and a client must not talk to an endpoint of theirs. |
| Processes of the same user | May use a shared connection. Must never obtain its keys, credentials or session secrets, or reach another client's channels. |
| SSH server | May be hostile. It must not reach a broker client with a channel nobody asked for. |

Out of scope: an administrator of the machine, and code that reads the memory of the user's processes.

## Parts

- **Broker** (`SshBroker`): a long-lived process of the user. It holds the connections and, through an
  `ISshBrokerTargetResolver`, the credentials. A client names a target; it never sends a credential.
- **Client** (`SshBrokerClient`): gives an `ISshConnection` whose channels the broker carries.

Sharing is off by default. A client with sharing off makes its own connection with the same resolver and never looks for
an endpoint; a broker with sharing off creates none.

## What is shared

Two requests share a connection only when host, port, user, credential profile and host key policy are all equal. Each
new connection runs its own host key check and authentication. A target that asks for forwarding (agent, X11 or remote)
is never sent to the broker: the client makes a connection of its own, so that no other process gains the forwarding.

A connection with no channel left ends after the idle time, 10 minutes by default.

## Endpoint

- **Linux**: a Unix domain socket of mode 0600 in a directory of mode 0700, both owned by the user.
- **Windows**: a named pipe whose access list grants the current user only and which refuses remote clients.

Both sides check the other end (`ISshBrokerIdentityCheck`):

- The broker checks the identity of each peer before it reads a byte. Another user is closed and the refusal is audited.
- The client checks that the endpoint belongs to its own user before it sends a byte, and fails otherwise.
- A broker that finds the name taken replaces it only when it is its own user's and nothing answers there. It never
  removes or changes another user's object, and never replaces a broker that answers.

## Messages

Every message is a 32 bit length, then that many bytes: a version byte (1), a type byte and the fields, encoded as RFC
4251 section 5 encodes them. The length is at most 262144. Another version, a longer length, a message cut short, an
unknown type or a number the client does not own closes that client, and only that client.

| Type | Name | Direction | Fields |
|---|---|---|---|
| 1 | CONNECT | to broker | string host, uint32 port, string user, string credential profile, string host key policy |
| 2 | CONNECTED | to client | uint32 connection |
| 3 | FAILED | to client | string reason |
| 4 | OPEN | to broker | uint32 connection, string channel type, string channel open data |
| 5 | OPENED | to client | uint32 channel |
| 6 | DATA | both | uint32 channel, uint32 data type (0 data, 1 standard error), string data |
| 7 | WINDOW | both | uint32 channel, uint32 bytes |
| 8 | REQUEST | both | uint32 channel, string request name, boolean want reply, string request data |
| 9 | REPLY | both | uint32 channel, boolean success |
| 10 | EOF | both | uint32 channel |
| 11 | CLOSE | both | uint32 channel |

Channel numbers are the broker's own. The channel types are `session` and `direct-tcpip`. The requests a client may send
are `pty-req`, `env`, `shell`, `exec`, `subsystem`, `window-change`, `signal` and `break`; any other, forwarding
requests included, is answered with a failed REPLY. No message carries a password, a private key, a session key or a
session identifier, and the text of FAILED holds none either.

A channel the server opens is refused with `SSH_MSG_CHANNEL_OPEN_FAILURE`.

## Loss and back pressure

- A client that goes away has its channels closed; the other clients and the connection go on.
- When the broker goes away, its clients' calls fail with a lost connection. A client never sends a command a second
  time.
- A client that stops reading stops receiving window. The broker holds at most 16 MiB of undelivered data for one
  connection, and one client's full queue does not stop the channels of another.
