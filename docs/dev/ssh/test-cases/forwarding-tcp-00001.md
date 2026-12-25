# Test cases: TCP forwarding and jump hosts

Clause ids are requirements and gaps of [the forwarding requirements](../spec/forwarding.md) and the other digest pages; "GoldBull design" marks behaviour of our own. Tests use loopback or in-memory carriers and a controlled time provider.

## TC-FWD-001 Local forwarding

- Clause: FWD-10 (GoldBull design); CON-4 (RFC 4254 section 5)
- Preconditions: An authenticated client and server; the server policy allows the destinations and bind addresses used.
- Input: The client listens locally and a connection is made to the listener.
- Expected: One `direct-tcpip` channel carries bytes both ways to the destination.

## TC-FWD-002 Direct open carries the addresses

- Clause: FWD-80 (RFC 4254 section 7.2)
- Preconditions: An authenticated client and server; the server policy allows the destinations and bind addresses used.
- Input: A local connection from a known address and port.
- Expected: The open holds the destination host and port and that originator address and port.

## TC-FWD-003 Remote forwarding

- Clause: FWD-8 (RFC 4254 section 7.2); RFC 4254 section 7.1
- Preconditions: An authenticated client and server; the server policy allows the destinations and bind addresses used.
- Input: `tcpip-forward` for a fixed port, then a connection to the server listener.
- Expected: REQUEST_SUCCESS, then one `forwarded-tcpip` channel with the connected address, port and originator.

## TC-FWD-004 Bind address all families

- Clause: FWD-1 (RFC 4254 section 7.1)
- Preconditions: An authenticated client and server; the server policy allows the destinations and bind addresses used. The server host has IPv4 and IPv6.
- Input: `tcpip-forward` with the empty address.
- Expected: Connections over IPv4 and over IPv6 are both accepted.

## TC-FWD-005 Bind address one family

- Clause: FWD-1 (RFC 4254 section 7.1)
- Preconditions: An authenticated client and server; the server policy allows the destinations and bind addresses used. The server host has IPv4 and IPv6.
- Input: `0.0.0.0`, then on a second run `::`.
- Expected: The first run accepts only IPv4, the second only IPv6.

## TC-FWD-006 Bind to loopback names

- Clause: FWD-2 (RFC 4254 section 7.1)
- Preconditions: An authenticated client and server; the server policy allows the destinations and bind addresses used. The server host has IPv4 and IPv6.
- Input: `localhost`, `127.0.0.1` and `::1`, one run each.
- Expected: `localhost` accepts on both loopbacks, each address only on its own; none accepts from another host.

## TC-FWD-007 Client refuses forwarding requests

- Clause: FWD-3 (RFC 4254 sections 7.1 and 7.2); GoldBull design
- Preconditions: A client.
- Input: The server double sends `tcpip-forward`, then opens `direct-tcpip`.
- Expected: REQUEST_FAILURE for the first and OPEN_FAILURE reason 1 for the second; nothing listens or connects.

## TC-FWD-008 Privileged port refused

- Clause: FWD-4 (RFC 4254 section 7.1); GoldBull design
- Preconditions: A user without the privileged forwarding grant.
- Input: `tcpip-forward` for port 80.
- Expected: REQUEST_FAILURE and no listener.

## TC-FWD-009 Privileged port allowed

- Clause: FWD-4 (RFC 4254 section 7.1)
- Preconditions: A user with the grant and a server process that may bind the port.
- Input: `tcpip-forward` for a port below 1024.
- Expected: REQUEST_SUCCESS.

## TC-FWD-010 Allocated port returned

- Clause: FWD-5 (RFC 4254 section 7.1)
- Preconditions: An authenticated client and server; the server policy allows the destinations and bind addresses used.
- Input: `tcpip-forward` with port 0 and a reply wanted.
- Expected: REQUEST_SUCCESS carries the port the listener has.

## TC-FWD-011 Client always wants a reply for port 0

- Clause: FWD-50 (FWD-G1)
- Preconditions: A client.
- Input: The caller asks for a remote forwarding on port 0.
- Expected: The request has `want reply` true.

## TC-FWD-012 Opens accepted until cancel is answered

- Clause: FWD-6 (RFC 4254 section 7.1)
- Preconditions: A forwarding in use; the server double delays the cancel reply.
- Input: `cancel-tcpip-forward`, then a `forwarded-tcpip` open before the reply.
- Expected: The open is accepted.

## TC-FWD-013 Open after cancel is answered

- Clause: FWD-7 (RFC 4254 section 7.2); GoldBull design
- Preconditions: A cancelled forwarding whose reply has arrived.
- Input: The server double opens `forwarded-tcpip` for that port.
- Expected: OPEN_FAILURE reason 1.

## TC-FWD-014 Unsolicited forwarded channel

- Clause: FWD-7 (RFC 4254 section 7.2); GoldBull design
- Preconditions: A client that asked for no forwarding.
- Input: The server double opens `forwarded-tcpip`.
- Expected: OPEN_FAILURE reason 1 and no local connection is made.

## TC-FWD-015 Forwarded open matched on address and port

- Clause: FWD-7 (RFC 4254 section 7.2); FWD-G2 (RFC 4254 section 7.2); GoldBull design
- Preconditions: A forwarding requested for `localhost` and port 8022.
- Input: Opens naming another port, then another address.
- Expected: OPEN_FAILURE reason 1 for each.

## TC-FWD-016 Cancel a forwarding requested with port 0

- Clause: FWD-G3 (RFC 4254 section 7.1)
- Preconditions: A forwarding with an allocated port.
- Input: Cancel by the caller.
- Expected: `cancel-tcpip-forward` names the allocated port and the listener closes.

## TC-FWD-017 Cancel of another connection's forwarding

- Clause: GoldBull design
- Preconditions: Two connections, the first holding a listener.
- Input: The second sends `cancel-tcpip-forward` for it.
- Expected: REQUEST_FAILURE and the listener stays.

## TC-FWD-018 Forwarding without a session channel

- Clause: FWD-8 (RFC 4254 section 7.2)
- Preconditions: A connection with no session channel.
- Input: A remote forwarding is requested and used.
- Expected: The forwarded channel carries data both ways.

## TC-FWD-019 Forwarded channel outlives a session

- Clause: FWD-8 (RFC 4254 section 7.2)
- Preconditions: A session channel and an open forwarded channel.
- Input: The session channel closes.
- Expected: The forwarded channel keeps carrying data.

## TC-FWD-020 Local listener is loopback by default

- Clause: FWD-9 (GoldBull design)
- Preconditions: Default client settings.
- Input: A local forwarding is started; a connection comes from another host.
- Expected: The listener is bound to loopback and the connection is not accepted.

## TC-FWD-021 Wider local bind is explicit

- Clause: FWD-9 (GoldBull design)
- Preconditions: A local forwarding configured with a wildcard address.
- Input: A connection from another host.
- Expected: It is accepted.

## TC-FWD-022 Destination denied by default

- Clause: FWD-10 (GoldBull design); FWD-56 (RFC 4254 section 5.1); OPS-34 (NISTIR 7966 section 5.1.1); GoldBull design
- Preconditions: A server with no forwarding policy.
- Input: `direct-tcpip` to any destination.
- Expected: OPEN_FAILURE reason 1 and no connection is attempted.

## TC-FWD-023 Bind denied by default

- Clause: FWD-10 (GoldBull design); OPS-34 (NISTIR 7966 section 5.1.1)
- Preconditions: A server with no forwarding policy.
- Input: `tcpip-forward`.
- Expected: REQUEST_FAILURE and no listener.

## TC-FWD-024 Policy judges the requested name

- Clause: FWD-10 (GoldBull design); OPS-34 (NISTIR 7966 section 5.1.1); GoldBull design
- Preconditions: A policy that allows `db.example.com` port 5432.
- Input: Opens for another port, and for the address that name resolves to.
- Expected: OPEN_FAILURE reason 1 for each.

## TC-FWD-025 Unreachable destination

- Clause: FWD-56 (RFC 4254 section 5.1)
- Preconditions: An authenticated client and server; the server policy allows the destinations and bind addresses used.
- Input: `direct-tcpip` to a closed port.
- Expected: OPEN_FAILURE reason 2 with no internal detail in the description.

## TC-FWD-026 Destination connect timeout

- Clause: FWD-57 (GoldBull design)
- Preconditions: An authenticated client and server; the server policy allows the destinations and bind addresses used. The destination never answers.
- Input: Time advances 30 seconds.
- Expected: OPEN_FAILURE reason 2 and the connect attempt is cancelled.

## TC-FWD-027 Jump through one host

- Clause: FWD-52 (RFC 4254 section 7.2 for `direct-tcpip`, the rest GoldBull design)
- Preconditions: Two servers; the target is reachable only from the first.
- Input: Connect to the target with the first as jump host.
- Expected: A session on the target; the jump host sees only the ciphertext of the inner connection.

## TC-FWD-028 Each hop verifies its host key

- Clause: FWD-52 (RFC 4254 section 7.2 for `direct-tcpip`, the rest GoldBull design); KEY-63 (RFC 4251 sections 4.1 and 9.3.4)
- Preconditions: A target whose key is unknown, behind a trusted jump host.
- Input: Connect.
- Expected: The connect fails on the target's key and no credential is sent to the target.

## TC-FWD-029 Each hop uses its own credentials

- Clause: FWD-52 (RFC 4254 section 7.2 for `direct-tcpip`, the rest GoldBull design)
- Preconditions: Different credentials for jump host and target.
- Input: Connect.
- Expected: Each server receives only its own credential; no agent channel is opened on the jump host.

## TC-FWD-030 Hop limit

- Clause: FWD-53 (GoldBull design)
- Preconditions: Default settings.
- Input: A route of 9 hops.
- Expected: Refused before any connection is made.

## TC-FWD-031 Failure at a middle hop

- Clause: FWD-53 (GoldBull design)
- Preconditions: Three hops, the second refusing authentication.
- Input: Connect.
- Expected: The error names hop 2 and the connection to hop 1 is closed.

## TC-FWD-032 Listeners close with the connection

- Clause: FWD-54 (GoldBull design)
- Preconditions: Local and remote forwardings in use.
- Input: The connection drops.
- Expected: Both listeners are closed and a new bind of each port by the test succeeds.

## TC-FWD-033 Listener limit

- Clause: FWD-55 (GoldBull design)
- Preconditions: Default settings and 16 remote forwardings.
- Input: A 17th `tcpip-forward`.
- Expected: REQUEST_FAILURE; the 16 stay.

## TC-FWD-034 Close passes pending data

- Clause: CON-18 (RFC 4254 section 5.3)
- Preconditions: A forwarded channel with data in flight.
- Input: The destination closes its socket.
- Expected: The data arrives at the other end, then the channel closes.

## TC-FWD-035 Back pressure

- Clause: CON-9 (RFC 4254 section 5.2); OPS-46 (GoldBull design)
- Preconditions: A destination that does not read.
- Input: The local side writes without end.
- Expected: The window is not replenished and buffered data stays within 16 MiB.

## TC-FWD-036 Private channel type

- Clause: FWD-15 (RFC 4251 section 6)
- Preconditions: A consumer registers `tunnel@example.com` with its policy.
- Input: Open, data, close.
- Expected: The channel carries the data.

## TC-FWD-037 Unknown private channel type

- Clause: FWD-16 (RFC 4254 sections 4 and 5.1)
- Preconditions: A peer without that type.
- Input: An open of `tunnel@example.com`, then a global request of that name with a reply wanted.
- Expected: OPEN_FAILURE reason 3, then REQUEST_FAILURE.

## TC-FWD-038 Private type without a domain

- Clause: FWD-15 (RFC 4251 section 6); GoldBull design
- Preconditions: A server builder.
- Input: A consumer adds a channel type named `tunnel`.
- Expected: The host does not start.

## TC-FWD-039 No excluded forwarding

- Clause: FWD-G9 (RFC 4254 section 7); FWD-16 (RFC 4254 sections 4 and 5.1)
- Preconditions: An authenticated client and server; the server policy allows the destinations and bind addresses used.
- Input: A `direct-streamlocal@example.com` open with no such type added.
- Expected: OPEN_FAILURE reason 3.

## TC-FWD-040 Privileged port grant of the client of one name

- Clause: GoldBull design; RFC 4254 section 7.1
- Preconditions: A server and a client of one name, registered in both orders; only the client lists the user for
  privileged ports.
- Input: The user asks the server to listen on port 80.
- Expected: REQUEST_FAILURE.

## TC-FWD-041 Privileged port grant for both sides

- Clause: GoldBull design; RFC 4254 section 7.1
- Preconditions: The user listed for privileged ports on a builder for both sides, and a server of that name whose policy
  allows the binding.
- Input: The user asks the server to listen on port 80.
- Expected: REQUEST_SUCCESS.

## TC-FWD-042 Relay whose side fails

- Clause: GoldBull design; RFC 4254 section 7.2
- Preconditions: A relay between a side that sends nothing and a side whose read fails at once.
- Input: The relay is started many times.
- Expected: Every relay ends.
