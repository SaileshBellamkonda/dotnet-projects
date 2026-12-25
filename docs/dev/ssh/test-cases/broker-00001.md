# Test cases: connection broker

Clause ids are requirements of [the operations requirements](../spec/operations.md) (OPS). The broker is our own
design. The cases assume this threat model: other local users and their processes are hostile; processes of the same
user are trusted to use the shared connection but never to obtain its keys or credentials; the SSH server may be
hostile. Unless a case says otherwise, sharing is turned on and two client processes of one user run beside the broker,
against a server that counts connections and authentications.

## TC-BROKER-001 Sharing is off by default

- Clause: OPS-53 (GoldBull design)
- Preconditions: Default settings.
- Input: Two processes connect to the same target.
- Expected: Two SSH connections are made and no broker endpoint exists.

## TC-BROKER-002 One connection, two processes

- Clause: OPS-52 (RFC 4254 section 5)
- Preconditions: Sharing on.
- Input: Each process runs a command.
- Expected: One connection and one authentication; each command has its own session channel and gets its own output
  and exit status.

## TC-BROKER-003 Endpoint rights on Linux

- Clause: OPS-53 (RFC 9987 section 10); GoldBull design: the modes
- Preconditions: Linux.
- Input: Inspect the endpoint.
- Expected: A Unix domain socket of mode 0600 in a directory of mode 0700 owned by the user.

## TC-BROKER-004 Endpoint rights on Windows

- Clause: OPS-53 (RFC 9987 section 10)
- Preconditions: Windows.
- Input: Inspect the pipe.
- Expected: Its security grants access to the current user only and refuses remote pipe clients.

## TC-BROKER-005 Another local user connects

- Clause: OPS-53 (RFC 9987 section 10)
- Preconditions: A test where the peer identity check reports another user.
- Input: That peer connects and asks for a channel.
- Expected: The broker closes it before reading a request and audits the refusal.

## TC-BROKER-006 Client checks the broker

- Clause: OPS-87 (GoldBull design)
- Preconditions: An endpoint at the expected name owned by another user.
- Input: A client tries to use sharing.
- Expected: It refuses the endpoint, sends nothing to it and reports an error.

## TC-BROKER-007 Stale endpoint

- Clause: OPS-87 (GoldBull design)
- Preconditions: A socket file of the current user left by a broker that was killed.
- Input: Start a broker.
- Expected: It confirms nothing answers, replaces the file and serves.

## TC-BROKER-008 Name already taken

- Clause: OPS-87 (GoldBull design)
- Preconditions: The endpoint name is held by another user's file or pipe.
- Input: Start a broker.
- Expected: The start fails and the other object is not removed or changed.

## TC-BROKER-009 Live broker is not replaced

- Clause: OPS-87 (GoldBull design)
- Preconditions: A running broker of the same user.
- Input: Start a second one on the same endpoint.
- Expected: The second start fails and the first keeps serving.

## TC-BROKER-010 Different target or credential

- Clause: OPS-54 (GoldBull design)
- Preconditions: A shared connection for `alice` with one key and policy.
- Input: Ask with another host, port, user, credential and host key policy, one at a time.
- Expected: Each gets its own connection with its own authentication and host key check.

## TC-BROKER-011 No keys or credentials on the wire

- Clause: OPS-55 (GoldBull design); OPS-86 (GoldBull design)
- Preconditions: Canary password and key; the test records all broker traffic.
- Input: Every request the protocol has, including unknown ones.
- Expected: No reply holds the password, private key, session keys or session identifier.

## TC-BROKER-012 Channels of another client

- Clause: OPS-86 (GoldBull design); GoldBull design: the offending client is closed
- Preconditions: Both clients have one channel each.
- Input: The first sends data, window, request and close messages naming the channel of the second.
- Expected: The broker refuses each, closes the first client and leaves the second channel untouched.

## TC-BROKER-013 Client dies

- Clause: OPS-86 (GoldBull design)
- Preconditions: Both clients are running commands.
- Input: Kill the first process.
- Expected: Its channel is closed and its program ended; the second command and the connection continue.

## TC-BROKER-014 Broker dies

- Clause: OPS-86 (GoldBull design); GoldBull design
- Preconditions: A client with a running command.
- Input: Kill the broker.
- Expected: The client call fails with a connection lost error and does not replay the command.

## TC-BROKER-015 Message version and size

- Clause: OPS-85 (GoldBull design)
- Preconditions: Raw clients of the current user.
- Input: A message of another version, one of 262144 bytes, one with a length of 262145 and a truncated one.
- Expected: The message of 262144 bytes is processed; each of the others closes its client only.

## TC-BROKER-016 Back pressure

- Clause: OPS-86 (GoldBull design); OPS-46 (GoldBull design); GoldBull design
- Preconditions: One client stops reading a large output.
- Input: The other client runs a transfer.
- Expected: The broker buffers at most 16 MiB for the connection and the second transfer completes.

## TC-BROKER-017 Idle end

- Clause: OPS-53 (GoldBull design)
- Preconditions: Default idle time of 10 minutes and a controlled clock.
- Input: The last channel closes; move the clock.
- Expected: The connection ends at 10 minutes and not before.

## TC-BROKER-018 Hostile server channel

- Clause: OPS-86 (GoldBull design); GoldBull design
- Preconditions: A server that opens a forwarding or agent channel nobody asked for.
- Input: The channel open arrives on the shared connection.
- Expected: CHANNEL_OPEN_FAILURE; no broker client receives it.

## TC-BROKER-019 Policy applies per request

- Clause: OPS-54 (GoldBull design); GoldBull design
- Preconditions: A shared connection without agent forwarding.
- Input: A second process with the same key and policy asks for agent forwarding, which its settings allow.
- Expected: The request is served on its own connection, so the first process gains no forwarding.

## TC-BROKER-020 Revocation is looked up before a shared connection is used again

- Clause: KEY-62 (RFC 4251 section 4.1); GoldBull design
- Preconditions: A shared connection, and a verifier whose answer about the server's key can be changed.
- Input: A further CONNECT and a further OPEN while the answer is revoked, rejected or an error.
- Expected: A revoked or rejected key ends the connection for every client with HOST_KEY_NOT_VERIFIABLE; the OPEN fails
  and the CONNECT is served by a new connection, which verifies the key anew. While the lookup fails, neither is served
  and the connection is kept.

## TC-BROKER-021 Changed credentials

- Clause: OPS-54 (GoldBull design)
- Preconditions: A shared connection.
- Input: The resolver answers the same target with another key, another version of a secret, another user name or a
  required host key; also while the first connection is still being made.
- Expected: The request gets a new connection with its own authentication, which later requests with the same answer
  share. Whoever has the old connection keeps it, and it ends when its last client has left, at once when it has none.

## TC-BROKER-022 Credentials that cannot be compared

- Clause: OPS-54 (GoldBull design)
- Preconditions: A resolver that answers with a password method.
- Input: Two requests for the same target.
- Expected: Each gets its own connection, which ends when its client has left.

## TC-BROKER-023 What a method says of its credential

- Clause: OPS-54 (GoldBull design); OPS-55 (GoldBull design)
- Preconditions: Public key and host based methods.
- Input: Their credential identities for the same and for other keys and names.
- Expected: Equal for the same key and names, different otherwise. Password and keyboard-interactive methods give none.

## TC-BROKER-024 The flag against following a link does not hold

- Clause: OPS-53 (GoldBull design)
- Preconditions: Linux.
- Input: Probe the flag of the processor, and a value that does not keep a link from being followed, on a link to a file.
- Expected: The first holds. The second is refused, as at the start of the broker.
