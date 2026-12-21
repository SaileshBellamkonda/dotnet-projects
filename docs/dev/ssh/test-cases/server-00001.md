# Test cases: server

Clause ids are requirements and gaps of the specification digest, indexed from [the SSH developer read-me](../README.md); "GoldBull design" marks behaviour of our own. Tests use a controlled time provider and in-memory or loopback carriers.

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
- Input: Stop with a drain time.
- Expected: No new connections; sessions get the drain time, then disconnect with BY_APPLICATION; all tasks end.

## TC-SERVER-005 Connection limits

- Clause: OPS-42 (GoldBull design); GoldBull design
- Preconditions: Small total and per address limits.
- Input: Connections above each limit.
- Expected: Excess connections are dropped before key exchange; others keep working.

## TC-SERVER-006 Address deny list

- Clause: OPS-44 (GoldBull design)
- Preconditions: An address on both the allow and the deny list.
- Input: Connect from it.
- Expected: Refused before key exchange.

## TC-SERVER-007 Unauthenticated channel request

- Clause: AUT-18 (RFC 4252 section 6)
- Preconditions: A server listening on a loopback carrier with no handler unless stated.
- Input: CHANNEL_OPEN before authentication.
- Expected: Disconnect; no handler is called.

## TC-SERVER-008 No authentication handler

- Clause: GoldBull design; AUT-1 (RFC 4252 section 4)
- Preconditions: A server listening on a loopback carrier with no handler unless stated.
- Input: Any authentication attempt.
- Expected: FAILURE; nobody is admitted.

## TC-SERVER-009 Handler refuses

- Clause: GoldBull design; AUT-G4 (RFC 4252 section 4); AUT-5 (RFC 4252 section 4)
- Preconditions: A handler that returns failure.
- Input: A valid credential.
- Expected: FAILURE; the attempt counts toward the limit.

## TC-SERVER-010 Handler throws

- Clause: GoldBull design
- Preconditions: An authentication handler that throws.
- Input: An attempt.
- Expected: USERAUTH_FAILURE; the exception text is not sent to the client.

## TC-SERVER-011 Handler times out

- Clause: GoldBull design; AUT-4 (RFC 4252 section 4)
- Preconditions: A handler that never returns.
- Input: An attempt.
- Expected: The authentication timeout disconnects and cancels the handler.

## TC-SERVER-012 Client leaves during a handler

- Clause: GoldBull design
- Preconditions: A slow handler.
- Input: The client disconnects.
- Expected: The handler's token is cancelled and nothing is left.

## TC-SERVER-013 Authorization denies by default

- Clause: OPS-34 (NISTIR 7966 section 5.1.1)
- Preconditions: Authentication succeeds and no policy grants anything.
- Input: Shell, exec, subsystem, forwarding and file requests.
- Expected: Each gets failure.

## TC-SERVER-014 Authorization allows per request

- Clause: OPS-34 (NISTIR 7966 section 5.1.1); GoldBull design
- Preconditions: A policy allowing one command and one subsystem.
- Input: Those and others.
- Expected: Only the listed ones run.

## TC-SERVER-015 Policy fails

- Clause: OPS-34 (NISTIR 7966 section 5.1.1)
- Preconditions: A policy that throws or does not answer.
- Input: A request.
- Expected: Denied.

## TC-SERVER-016 Policy sees the real identity

- Clause: OPS-34 (NISTIR 7966 section 5.1.1); OPS-2 (NISTIR 7966 section 5.1.2, NIST SP 800-92 section 4.2)
- Preconditions: A policy double.
- Input: Requests after multi-method authentication.
- Expected: It receives the authenticated user, the methods used, the key fingerprint and the source address.

## TC-SERVER-017 Request without a handler

- Clause: GoldBull design; CON-20 (RFC 4254 section 5.4); CON-2 (RFC 4254 section 4)
- Preconditions: Authentication only.
- Input: `shell`, `exec`, `subsystem` and a global request.
- Expected: Failure replies; no disconnect.

## TC-SERVER-018 Handler exception closes only its channel

- Clause: GoldBull design
- Preconditions: A session handler that throws mid session.
- Input: Two open channels.
- Expected: The faulty channel is closed without `exit-status`; the other channel continues.

## TC-SERVER-019 Handlers run concurrently

- Clause: GoldBull design
- Preconditions: Several channels with slow handlers.
- Input: Requests on each.
- Expected: No handler blocks reading of the connection.

## TC-SERVER-020 Limits per connection

- Clause: OPS-46 (GoldBull design); CON-50 (CON-G5); OPS-G10 (OPS-46)
- Preconditions: Default limits.
- Input: A 101st channel open; a 65th pending global request; data that no handler reads.
- Expected: The open gets RESOURCE_SHORTAGE; the request ends the connection with PROTOCOL_ERROR; unread data stops window replenishment at 16 MiB buffered.

## TC-SERVER-021 Login grace and failure lockout

- Clause: OPS-43 (GoldBull design); AUT-5 (RFC 4252 section 4)
- Preconditions: The default lockout policy and a controlled clock.
- Input: 10 failures from one address within 10 minutes; separately, failures from 10001 addresses.
- Expected: The address is refused for 15 minutes and admitted afterwards; state is kept for at most 10000 entries.

## TC-SERVER-022 Host keys offered

- Clause: TRN-43 (RFC 4253 section 7.1); ALG-11 (RFC 5656 section 4); GoldBull design
- Preconditions: A server with two host keys.
- Input: Clients preferring each algorithm.
- Expected: Each gets the matching key and can verify it.

## TC-SERVER-023 No host key configured

- Clause: GoldBull design
- Preconditions: A server without host keys.
- Input: Start.
- Expected: Start fails with an error.

## TC-SERVER-024 Replaceable listener

- Clause: GoldBull design
- Preconditions: A consumer listener double.
- Input: Start and connect.
- Expected: Connections come from it; nothing binds a socket.

## TC-SERVER-025 Dependency injection hosting

- Clause: GoldBull design
- Preconditions: A generic host with the server registered and a consumer handler.
- Input: Start and stop the host.
- Expected: The server starts and drains with the host; a configuration error fails the start.

## TC-SERVER-026 Session lifecycle events

- Clause: OPS-1 (NIST SP 800-92 section 4.2); OPS-4 (RFC 5424 sections 6.2.3 and 7.3.1)
- Preconditions: An audit sink.
- Input: Connect, authenticate, run a command, disconnect.
- Expected: One event for each step with the connection identifier.

## TC-SERVER-027 Subsystem served as a stream

- Clause: the extension contract section of the connection requirements; CON-14 (RFC 4254 section 5.3); GoldBull design
- Preconditions: A consumer subsystem.
- Input: A client opens it.
- Expected: The handler reads and writes a byte stream and sees end of stream on EOF.
