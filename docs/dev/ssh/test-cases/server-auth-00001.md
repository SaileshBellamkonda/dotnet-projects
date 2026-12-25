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
