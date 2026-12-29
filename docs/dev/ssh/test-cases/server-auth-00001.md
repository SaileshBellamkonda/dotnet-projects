# Test cases: server authentication and authorization

Clause ids are requirements and gaps of the specification digest, indexed from [the SSH developer read-me](../README.md); "GoldBull design" marks behaviour of our own. Tests use a controlled time provider and in-memory or loopback carriers. Unless a case says otherwise, the server listens on a loopback carrier with no handler. The cases of listening and connections are in [server](server-00001.md).

## TC-SRVAUTH-001 No authentication handler

- Clause: GoldBull design; AUT-1 (RFC 4252 section 4)
- Preconditions: A server listening on a loopback carrier with no handler unless stated.
- Input: Any authentication attempt.
- Expected: FAILURE; nobody is admitted.

## TC-SRVAUTH-002 Handler refuses

- Clause: GoldBull design; AUT-G4 (RFC 4252 section 4); AUT-5 (RFC 4252 section 4)
- Preconditions: A handler that returns failure.
- Input: A valid credential.
- Expected: FAILURE; the attempt counts toward the limit.

## TC-SRVAUTH-003 Handler throws

- Clause: GoldBull design
- Preconditions: An authentication handler that throws.
- Input: An attempt.
- Expected: USERAUTH_FAILURE; the exception text is not sent to the client.

## TC-SRVAUTH-004 Handler times out

- Clause: GoldBull design; AUT-4 (RFC 4252 section 4)
- Preconditions: A handler that never returns.
- Input: An attempt.
- Expected: The authentication timeout disconnects and cancels the handler.

## TC-SRVAUTH-005 Client leaves during a handler

- Clause: GoldBull design
- Preconditions: A slow handler.
- Input: The client disconnects.
- Expected: The handler's token is cancelled and nothing is left.

## TC-SRVAUTH-006 Authorization denies by default

- Clause: OPS-34 (NISTIR 7966 section 5.1.1)
- Preconditions: Correct credentials; no policy, a policy that abstains, or one that allows the login and nothing else.
- Input: Log in, then ask for a shell, exec, a subsystem, forwarding and a file.
- Expected: Without an allow for the login, authentication fails and is audited. With it, each request gets failure.

## TC-SRVAUTH-007 Authorization allows per request

- Clause: OPS-34 (NISTIR 7966 section 5.1.1); GoldBull design
- Preconditions: A policy allowing one command and one subsystem.
- Input: Those and others.
- Expected: Only the listed ones run.

## TC-SRVAUTH-008 Policy fails

- Clause: OPS-34 (NISTIR 7966 section 5.1.1)
- Preconditions: A policy that throws or does not answer.
- Input: A request.
- Expected: Denied.

## TC-SRVAUTH-009 Policy sees the real identity

- Clause: OPS-34 (NISTIR 7966 section 5.1.1); OPS-2 (NISTIR 7966 section 5.1.2, NIST SP 800-92 section 4.2)
- Preconditions: A policy double.
- Input: Requests after multi-method authentication.
- Expected: It receives the authenticated user, the methods used, the key fingerprint and the source address.

## TC-SRVAUTH-010 Proof for this connection

- Clause: OPS-102 (RFC 4252 section 7)
- Preconditions: The server authority of one connection with a client peer.
- Input: A publickey signature over the session identifier of the connection.
- Expected: Logged in.

## TC-SRVAUTH-011 Proof replayed from another connection

- Clause: OPS-100 (RFC 4253 section 7.2); OPS-102 (RFC 4252 section 7)
- Preconditions: The server authority of one connection with a client peer.
- Input: A publickey signature made for another connection.
- Expected: FAILURE; nobody is logged in.

## TC-SRVAUTH-012 Proof for another user or service

- Clause: OPS-102 (RFC 4252 section 7)
- Preconditions: The server authority of one connection with a client peer.
- Input: A publickey signature made for another user name or service name.
- Expected: FAILURE; nobody is logged in.

## TC-SRVAUTH-013 Host-based proof replayed

- Clause: OPS-102 (RFC 4252 section 9)
- Preconditions: The server authority of one connection with a client peer.
- Input: A hostbased signature made for another connection.
- Expected: FAILURE; nobody is logged in.

## TC-SRVAUTH-014 Overlapping key exchange

- Clause: OPS-99; GoldBull design
- Preconditions: A key exchange method that has not returned.
- Input: A second exchange.
- Expected: Refused; the method runs once.

## TC-SRVAUTH-015 Key exchange while closing

- Clause: GoldBull design
- Preconditions: A closing authority.
- Input: A key exchange.
- Expected: Refused; no method runs.

## TC-SRVAUTH-016 State that arrives too late

- Clause: GoldBull design
- Preconditions: A method that keeps a state and has not returned.
- Input: The authority is disposed and the method then returns.
- Expected: The exchange is refused and the state disposed.

## TC-SRVAUTH-017 Later key exchange

- Clause: OPS-100 (RFC 4253 section 7.2)
- Preconditions: A completed first exchange.
- Input: A second exchange.
- Expected: The session identifier does not change.

## TC-SRVAUTH-018 Host key provider that fails

- Clause: GoldBull design
- Preconditions: A provider that throws ArgumentException for a connection.
- Input: A connection.
- Expected: No key exchange event is audited.

## TC-SRVAUTH-019 No proof, no login

- Clause: OPS-104 (RFC 4252 section 5.1)
- Preconditions: The server authority of one connection with a client peer.
- Input: A none request and a publickey query.
- Expected: Nobody is logged in.

## TC-SRVAUTH-020 Required method skipped

- Clause: OPS-104 (RFC 4252 section 5.1)
- Preconditions: A policy that requires publickey then password.
- Input: Password first, then both in order.
- Expected: Logged in only after both.

## TC-SRVAUTH-021 Login that cannot be audited

- Clause: OPS-104; GoldBull design
- Preconditions: An audit recorder that takes nothing.
- Input: A valid password.
- Expected: The connection ends; nobody is logged in.

## TC-SRVAUTH-022 Authentication out of state

- Clause: OPS-106 (RFC 4252 section 5.3)
- Preconditions: The server authority of one connection with a client peer.
- Input: Authentication before the first key exchange, or a second time.
- Expected: Refused.

## TC-SRVAUTH-023 Login while closing

- Clause: OPS-106; GoldBull design
- Preconditions: A closing authority.
- Input: A valid password.
- Expected: The connection ends; nobody is logged in.

## TC-SRVAUTH-024 Conversation carries messages only

- Clause: OPS-103; GoldBull design
- Preconditions: The contract of the protocol side.
- Input: Its members.
- Expected: No address, protection, registry or session identifier.

## TC-SRVAUTH-025 What a method is told

- Clause: OPS-103; OPS-110
- Preconditions: The server authority of one connection with a client peer.
- Input: A method that notes the address and protection.
- Expected: Those the authority holds.

## TC-SRVAUTH-026 Data for an issued stream

- Clause: OPS-107; GoldBull design
- Preconditions: The server authority with a stream it issued.
- Input: Data for its identifier.
- Expected: The stream takes it.

## TC-SRVAUTH-027 Forged stream identifier

- Clause: OPS-107; OPS-108
- Preconditions: The server authority with a stream it issued.
- Input: Data for another identifier, then for the issued one.
- Expected: Both refused; the connection ends.

## TC-SRVAUTH-028 Closed stream identifier

- Clause: OPS-107; OPS-108
- Preconditions: A stream that was closed.
- Input: Data for its identifier.
- Expected: Refused; the connection ends.

## TC-SRVAUTH-029 Oversized stream data

- Clause: OPS-108; GoldBull design
- Preconditions: The server authority with a stream it issued.
- Input: Data beyond the largest a write takes.
- Expected: Refused; the connection ends.

## TC-SRVAUTH-030 Forged session identifier

- Clause: OPS-107; OPS-108
- Preconditions: The server authority with no session.
- Input: A question about a session.
- Expected: Refused; the connection ends.

## TC-SRVAUTH-031 Authority from the registered factory

- Clause: OPS-98; GoldBull design
- Preconditions: A server with a registered factory.
- Input: One connection.
- Expected: The factory makes its authority.

## TC-SRVAUTH-032 User session of a handler

- Clause: OPS-95; GoldBull design
- Preconditions: A server with a command handler.
- Input: A login and a command.
- Expected: The handler gets the session of that user; it is not marked user-scoped.

## TC-SRVAUTH-033 Attach of a session still hosted

- Clause: OPS-107; GoldBull design
- Preconditions: A session on a connection that is open.
- Input: An allowed attach from another login of the user.
- Expected: Refused; the holder keeps the session.

## TC-SRVAUTH-034 Attach that fails

- Clause: OPS-107; GoldBull design
- Preconditions: A session of a connection that is gone; a closing authority.
- Input: An attach.
- Expected: Refused; the holder keeps the session.

## TC-SRVAUTH-035 Session moved once

- Clause: OPS-107; GoldBull design
- Preconditions: A session of a gone connection, allowed to two others.
- Input: Both attach.
- Expected: The first takes it; the second is refused.

## TC-SRVAUTH-036 Sessions beyond the channel limit

- Clause: OPS-108; GoldBull design
- Preconditions: A channel limit of two.
- Input: Three sessions.
- Expected: The third is refused for shortage.

## TC-SRVAUTH-037 Connections beyond the forwarding limit

- Clause: OPS-108; GoldBull design
- Preconditions: A forwarding channel limit of one.
- Input: Two targets, then one is closed and another asked.
- Expected: The second is refused; the third connects.

## TC-SRVAUTH-038 Nothing new for a closing authority

- Clause: OPS-106; GoldBull design
- Preconditions: A closing authority.
- Input: A new stream.
- Expected: Refused and the stream closed by the caller.

## TC-SRVAUTH-039 Streams of a disposed authority

- Clause: OPS-107; GoldBull design
- Preconditions: An authority with an open stream.
- Input: The authority is disposed.
- Expected: The stream is closed.
