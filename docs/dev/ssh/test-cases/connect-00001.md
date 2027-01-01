# Test cases: connecting

Clause ids are requirements and gaps of the specification digest, indexed from [the SSH developer read-me](../README.md); "GoldBull design" marks behaviour of our own. Tests use a controlled time provider and in-memory or loopback carriers.

## TC-CONNECT-001 Connect and authenticate

- Clause: TRN-75 (RFC 4253 section 10)
- Preconditions: A client and a test server.
- Input: Connect with a known host key and a valid credential.
- Expected: A usable session handle; the service is requested once.

## TC-CONNECT-002 Unknown host key

- Clause: TRN-83 (RFC 4251 section 4.1); KEY-63 (RFC 4251 sections 4.1 and 9.3.4); GoldBull design
- Preconditions: No stored key for the server.
- Input: Connect with the default verifier.
- Expected: Refused before any credential is sent.

## TC-CONNECT-003 Changed host key

- Clause: TRN-85 (RFC 4251 section 9.3.4); KEY-63 (RFC 4251 sections 4.1 and 9.3.4)
- Preconditions: A stored key that differs from the presented one.
- Input: Connect.
- Expected: A distinct changed-key failure; no credential is sent.

## TC-CONNECT-004 Unreachable server

- Clause: GoldBull design
- Preconditions: No listener.
- Input: Connect with a timeout of 5 seconds.
- Expected: A connect error within 5 seconds; no background retry.

## TC-CONNECT-005 Cancel while connecting

- Clause: GoldBull design
- Preconditions: A server that stops after each phase: TCP, identification, key exchange, authentication.
- Input: Cancel the connect in each phase.
- Expected: The call ends with cancellation and the carrier is closed.

## TC-CONNECT-006 Silent server

- Clause: TRN-G37 (RFC 4253 section 7); GoldBull design
- Preconditions: A server that accepts and never speaks; a controlled clock and the default handshake timeout.
- Input: Connect.
- Expected: The connect fails once 30 seconds have passed, as a disconnected connection.

## TC-CONNECT-007 Server identification

- Clause: TRN-14 (RFC 4253 section 4.2); GoldBull design: a caller can read the line the server sent
- Preconditions: A server that identifies itself as `SSH-2.0-TestServer_1 lab build`.
- Input: A connect with a trusted host key and a password.
- Expected: The connection gives that line, without CR LF.
