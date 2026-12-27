# Test cases: server

Clause ids are requirements and gaps of the specification digest, indexed from [the SSH developer read-me](../README.md); "GoldBull design" marks behaviour of our own. Tests use a controlled time provider and in-memory or loopback carriers. Cases of authentication and authorization are in [server authentication](server-auth-00001.md), those of request handlers in [server handlers](server-handlers-00001.md) and those of telemetry in [server telemetry](server-telemetry-00001.md).

## TC-SERVER-001 Accept and run a session

- Clause: TRN-76 (RFC 4253 section 10); GoldBull design
- Preconditions: A server with authentication and a session handler.
- Input: A client connects and runs a command.
- Expected: The handler runs once with the user, address and session identifier.

## TC-SERVER-002 Listener survives a bad peer

- Clause: GoldBull design
- Preconditions: A server listening on a loopback carrier with no handler unless stated.
- Input: Peers that send garbage, close early or stall, then a good client.
- Expected: Each bad peer is dropped; the good one succeeds.

## TC-SERVER-003 Accept failure

- Clause: GoldBull design
- Preconditions: A listener double whose accept throws once.
- Input: Two connection attempts.
- Expected: The listener keeps accepting and logs the fault.

## TC-SERVER-004 Stop the server

- Clause: GoldBull design; OPS-51 (RFC 4253 section 11.1)
- Preconditions: Active sessions.
- Input: The server is stopped; the token of the stop is cancelled after a drain time.
- Expected: No new connections; sessions get the drain time, then disconnect with BY_APPLICATION; all tasks end.

## TC-SERVER-005 Connection limits

- Clause: OPS-42 (GoldBull design); GoldBull design
- Preconditions: Small total and per address limits.
- Input: Connections above each limit.
- Expected: Excess connections are dropped before key exchange; others keep working.

## TC-SERVER-006 Address deny list

- Clause: OPS-44 (GoldBull design)
- Preconditions: An address on both the allow and the deny list; a carrier without an address.
- Input: Connect.
- Expected: Refused before key exchange. Without an address the carrier is served only where there is no list.

## TC-SERVER-007 Unauthenticated channel request

- Clause: AUT-18 (RFC 4252 section 6)
- Preconditions: A server listening on a loopback carrier with no handler unless stated.
- Input: CHANNEL_OPEN before authentication.
- Expected: Disconnect; no handler is called.

## TC-SERVER-020 Limits per connection

- Clause: OPS-46 (GoldBull design); CON-50 (CON-G5); OPS-G10 (OPS-46)
- Preconditions: Default limits.
- Input: A 101st channel open; a 65th pending global request.
- Expected: The open gets RESOURCE_SHORTAGE; the request ends the connection with PROTOCOL_ERROR. The bound on unread
  data is in [the limit cases](limits-00001.md).

## TC-SERVER-021 Login grace and failure lockout

- Clause: OPS-43 (GoldBull design); AUT-5 (RFC 4252 section 4)
- Preconditions: The default lockout policy and a controlled clock.
- Input: A peer that finishes key exchange and never authenticates; 10 failures from one address within 10 minutes.
- Expected: The idle peer is disconnected when the authentication timeout passes. The address is refused for 15 minutes,
  with HOST_NOT_ALLOWED_TO_CONNECT before key exchange, and admitted afterwards. The bound on tracked addresses is in
  [the defence cases](defence-00001.md).

## TC-SERVER-022 Host keys offered

- Clause: TRN-43 (RFC 4253 section 7.1); ALG-11 (RFC 5656 section 4); GoldBull design
- Preconditions: A server with two host keys.
- Input: Clients preferring each algorithm.
- Expected: Each gets the matching key and can verify it.

## TC-SERVER-023 No host key configured

- Clause: GoldBull design
- Preconditions: A server without host keys and without a key exchange method that runs without one.
- Input: Start.
- Expected: Start fails with an options validation error that names the missing host key.

## TC-SERVER-024 Replaceable listener

- Clause: GoldBull design
- Preconditions: A consumer listener double.
- Input: Start and connect.
- Expected: Connections come from it; nothing binds a socket.

## TC-SERVER-025 Dependency injection hosting

- Clause: GoldBull design
- Preconditions: A generic host with the server registered and a consumer handler.
- Input: Start and stop the host.
- Expected: The server starts and drains with the host; a configuration error fails the start with an options
  validation error that names the option.

## TC-SERVER-028 Built-in listener

- Clause: GoldBull design
- Preconditions: The built-in listener on the loopback address and port 0; then a port outside the range.
- Input: A TCP client connects and sends bytes; then the listener is disposed; then listening is asked for again with the bad port.
- Expected: The listener reports the port it got, the carrier delivers the bytes and both addresses, a disposed listener
  throws from accept, and the bad port is refused.

## TC-SERVER-029 Connections are listed and ended

- Clause: OPS-47 (GoldBull design)
- Preconditions: Two authenticated connections of different users, one with an open channel.
- Input: The connections are listed; one is disconnected; an unknown identifier is disconnected.
- Expected: Each entry has its identifier, user, source address, start time and channels. The disconnected client gets
  BY_APPLICATION and leaves the list, the other is unaffected, and the unknown identifier is reported as not found.
