# Test cases: session requests

Clause ids are requirements and gaps of [the connection requirements](../spec/connection.md). These cases need no server policy, program or terminal: the connection and its reading of requests answer them. Unless a case says otherwise, both sides are authenticated and the peer is a test double that speaks the messages.

## TC-SESSREQ-001 Subsystem request

- Clause: CON-25 (RFC 4254 section 6.5); GoldBull design
- Preconditions: A server connection with a registered subsystem and an open `session` channel.
- Input: `subsystem` with its name.
- Expected: Success; the subsystem gets a byte stream over the channel in both directions.

## TC-SESSREQ-002 Unknown subsystem

- Clause: CON-20 (RFC 4254 section 5.4)
- Preconditions: A server connection and an open `session` channel.
- Input: `subsystem` with an unregistered name.
- Expected: CHANNEL_FAILURE.

## TC-SESSREQ-003 Second start on a channel

- Clause: CON-25 (RFC 4254 section 6.5); CON-G8 (RFC 4254 section 6.5)
- Preconditions: A server connection with request handlers for `shell` and `exec` and a registered subsystem; a `shell` that succeeded on the channel.
- Input: `exec`, `shell` or `subsystem` again.
- Expected: CHANNEL_FAILURE; no handler or subsystem runs for it and the channel stays open.

## TC-SESSREQ-004 Client refuses server initiated sessions

- Clause: CON-23 (RFC 4254 section 6.1); CON-24 (RFC 4254 sections 6.2 and 6.5); CON-20 (RFC 4254 section 5.4)
- Preconditions: A client connection.
- Input: The server opens `session`; separately it sends `shell`, `exec`, `subsystem` and `pty-req`, each with a reply wanted, on a session channel the client opened.
- Expected: The open gets OPEN_FAILURE; each request gets CHANNEL_FAILURE and starts nothing, and the channel stays open.

## TC-SESSREQ-005 Environment after start

- Clause: CON-G10 (RFC 4254 section 6.4)
- Preconditions: A server connection with request handlers for `shell` and `env`; a `shell` that succeeded on the channel.
- Input: `env`.
- Expected: CHANNEL_FAILURE; the `env` handler is not called.

## TC-SESSREQ-006 Terminal modes are parsed

- Clause: CON-35 (RFC 4254 section 8); CON-36 (RFC 4254 section 8)
- Preconditions: None.
- Input: A `pty-req` whose mode string holds known opcodes and ends in 0.
- Expected: The request read from it gives the terminal type, the size and each pair.

## TC-SESSREQ-007 Opcode 160 stops parsing

- Clause: CON-35 (RFC 4254 section 8)
- Preconditions: None.
- Input: A `pty-req` with known pairs, opcode 160, more bytes.
- Expected: Only the pairs before 160 are given; no error.

## TC-SESSREQ-008 Unknown opcode below 160

- Clause: CON-36 (RFC 4254 section 8); CON-G12 (RFC 4254 section 8)
- Preconditions: None.
- Input: A `pty-req` with opcode 99 and its value between known pairs.
- Expected: The value is consumed with its opcode, and the pairs before and after it are given.

## TC-SESSREQ-009 Truncated mode string

- Clause: CON-G11 (RFC 4254 section 8)
- Preconditions: None.
- Input: A `pty-req` whose mode string ends inside an argument, and one without opcode 0.
- Expected: The complete pairs are given; no error and no read past the end.

## TC-SESSREQ-010 IUTF8 mode

- Clause: CON-36 (RFC 4254 section 8); RFC 8160 section 3
- Preconditions: None.
- Input: A `pty-req` with opcode 42 and value 1.
- Expected: The pairs given hold opcode 42 with value 1.

## TC-SESSREQ-011 Break length limits

- Clause: CON-40 (RFC 4335 section 3)
- Preconditions: None.
- Input: `break` requests with lengths 1, 100000 and 0.
- Expected: Read as 500 milliseconds, 3000 milliseconds and zero, which stands for the device default.

## TC-SESSREQ-012 Break before a program

- Clause: CON-G13 (RFC 4335 section 3)
- Preconditions: A server connection with a `break` request handler and an open `session` channel on which nothing was started.
- Input: `break` with a reply wanted.
- Expected: CHANNEL_FAILURE; the handler is not called.

## TC-SESSREQ-013 Request on a closing channel

- Clause: CON-16 (RFC 4254 section 5.3); CON-19 (RFC 4254 section 5.4); CON-20 (RFC 4254 section 5.4); CON-G15 (RFC 4254 sections 5.3 and 5.4)
- Preconditions: A channel where CLOSE was sent and the peer's CLOSE has not arrived.
- Input: A request of the peer that was already in flight, once with `want reply` false and once with it true.
- Expected: No message is sent on the channel after our CLOSE in either variant, and no error is raised; the peer's waiting request ends when it receives CLOSE.
