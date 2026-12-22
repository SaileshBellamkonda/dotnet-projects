# Test cases: sessions

Clause ids are requirements and gaps of [the connection requirements](../spec/connection.md). Unless a case says otherwise, both sides are authenticated and the peer is a test double that speaks the messages. Request cases that need no server policy, program or terminal are in [session requests](session-requests-00001.md).

## TC-SESSION-001 Shell request

- Clause: CON-25 (RFC 4254 section 6.5); CON-27 (RFC 4254 section 6.5)
- Preconditions: A server with a session handler and an open `session` channel.
- Input: `shell` with a reply wanted.
- Expected: CHANNEL_SUCCESS; input and output flow on the channel.

## TC-SESSION-002 Exec request

- Clause: CON-25 (RFC 4254 section 6.5); CON-27 (RFC 4254 section 6.5); CON-26 (RFC 4254 section 6.5)
- Preconditions: A server with a session handler and an open `session` channel.
- Input: `exec` with a command the policy allows.
- Expected: Success; the handler receives the command bytes unchanged.

## TC-SESSION-003 Exec refused by policy

- Clause: CON-26 (RFC 4254 section 6.5)
- Preconditions: A policy that denies the command.
- Input: `exec`.
- Expected: CHANNEL_FAILURE; no process or handler starts.

## TC-SESSION-004 Command is not a shell string for the library

- Clause: CON-26 (RFC 4254 section 6.5); GoldBull design
- Preconditions: A handler double.
- Input: A command with shell metacharacters; separately, one with a null byte.
- Expected: The metacharacter command reaches the handler byte for byte; the null byte gets CHANNEL_FAILURE. Neither is concatenated into another command.

## TC-SESSION-008 Start fails

- Clause: CON-27 (RFC 4254 section 6.5)
- Preconditions: A handler that throws.
- Input: `shell`.
- Expected: CHANNEL_FAILURE; only that channel is affected.

## TC-SESSION-009 Slow program start

- Clause: CON-28 (RFC 4254 section 6.5)
- Preconditions: A handler that starts after a delay.
- Input: `exec`, then traffic on another channel.
- Expected: The other channel progresses; the reply follows the start.

## TC-SESSION-011 Pseudo-terminal request

- Clause: CON-30 (RFC 4254 section 6.2); CON-19 (RFC 4254 section 5.4)
- Preconditions: A server with a pseudo-terminal capable session handler.
- Input: `pty-req` with type, size and modes, then `shell`.
- Expected: Success; the handler receives the values.

## TC-SESSION-012 Zero terminal dimensions

- Clause: CON-30 (RFC 4254 section 6.2)
- Preconditions: A server with a pseudo-terminal capable session handler.
- Input: A size with zero rows and columns but pixel values, and the reverse.
- Expected: Zero values are ignored; non-zero character sizes override pixels.

## TC-SESSION-013 Very large dimensions

- Clause: CON-30 (RFC 4254 section 6.2); GoldBull design
- Preconditions: A server with a pseudo-terminal capable session handler.
- Input: Columns and rows of 2^32 - 1.
- Expected: CHANNEL_SUCCESS with each dimension above 32767 clamped to 32767; no overflow or oversized allocation.

## TC-SESSION-014 Window change

- Clause: CON-31 (RFC 4254 section 6.7)
- Preconditions: A running program with a terminal.
- Input: `window-change`.
- Expected: The handler resizes; no reply is sent.

## TC-SESSION-015 Window change without a terminal

- Clause: CON-31 (RFC 4254 section 6.7); GoldBull design
- Preconditions: An `exec` channel without `pty-req`.
- Input: `window-change`.
- Expected: Ignored.

## TC-SESSION-020 Flag values

- Clause: CON-37 (RFC 4254 section 8); RFC 4254 section 8
- Preconditions: A client.
- Input: The client sends flag modes.
- Expected: Each flag argument is 0 or 1; 255 marks an unused control character.

## TC-SESSION-022 Environment variable allowed

- Clause: CON-29 (RFC 4254 section 6.4)
- Preconditions: A policy allowing `LANG`.
- Input: `env LANG` before `shell`.
- Expected: Success; the program sees it.

## TC-SESSION-023 Environment variable refused

- Clause: CON-29 (RFC 4254 section 6.4)
- Preconditions: The default policy.
- Input: `env` for `PATH`, `LD_PRELOAD` and `LANG`.
- Expected: Failure for each; none reaches the program.

## TC-SESSION-024 Environment abuse

- Clause: CON-29 (RFC 4254 section 6.4); GoldBull design
- Preconditions: A policy allowing any `LC_*`, with limits set by the test to 32 variables and 4096 bytes a value.
- Input: 40 variables, names with `=` or null bytes, and a value of 4097 bytes.
- Expected: Variables beyond the thirty-second, each malformed name and the over-long value get CHANNEL_FAILURE and do not reach the program.

## TC-SESSION-026 Signal delivered

- Clause: CON-51 (RFC 4254 section 6.9); RFC 4254 section 6.9
- Preconditions: A running program.
- Input: `signal` `TERM`.
- Expected: The handler gets TERM; no reply.

## TC-SESSION-027 Unknown or unsupported signal

- Clause: CON-33 (RFC 4254 section 6.9); CON-G16 (RFC 4254 sections 6.9 and 6.10)
- Preconditions: A system without the signal.
- Input: `signal` `NOPE` anywhere, and `USR1` where it is unsupported.
- Expected: Ignored: no program is signalled and no reply is sent.

## TC-SESSION-028 Signal for another process

- Clause: CON-33 (RFC 4254 section 6.9); GoldBull design
- Preconditions: Two sessions.
- Input: A signal on the first channel.
- Expected: Only the first session's program is affected.

## TC-SESSION-029 Exit status

- Clause: CON-34 (RFC 4254 section 6.10)
- Preconditions: A program that ends with status 3.
- Input: The program exits.
- Expected: `exit-status` 3, then EOF and CLOSE; no reply expected.

## TC-SESSION-030 Exit by signal

- Clause: CON-34 (RFC 4254 section 6.10); RFC 4254 section 6.10
- Preconditions: A program killed by a signal.
- Input: It ends.
- Expected: `exit-signal` with the name without `SIG`, core dumped flag and message.

## TC-SESSION-031 Both exit messages

- Clause: CON-G9 (RFC 4254 section 6.10)
- Preconditions: A client.
- Input: `exit-status` then `exit-signal`, and either after EOF.
- Expected: The first is kept; messages are accepted until CLOSE.

## TC-SESSION-032 No exit message

- Clause: GoldBull design
- Preconditions: A client.
- Input: CLOSE with neither exit message.
- Expected: The result reports an unknown exit, not status 0.

## TC-SESSION-033 Output after exit status

- Clause: CON-18 (RFC 4254 section 5.3); CON-34 (RFC 4254 section 6.10)
- Preconditions: A client.
- Input: Data still arriving after `exit-status`.
- Expected: All data sent before CLOSE is delivered.

## TC-SESSION-034 Standard error

- Clause: CON-10 (RFC 4254 section 5.2); RFC 4254 section 5.2
- Preconditions: A command writing to both streams.
- Input: It runs.
- Expected: Error output arrives as extended data type 1 on the separate stream.

## TC-SESSION-035 Large output on both streams

- Clause: CON-9 (RFC 4254 section 5.2); GoldBull design
- Preconditions: A command writing megabytes to both.
- Input: The program writes 8 MiB to standard output and 8 MiB to standard error.
- Expected: Both are drained together; neither full window deadlocks the other.

## TC-SESSION-036 Break with a reply

- Clause: CON-39 (RFC 4335 section 3); CON-38 (RFC 4335 section 3)
- Preconditions: A handler that reports a break was done.
- Input: `break` 500 with a reply wanted.
- Expected: CHANNEL_SUCCESS; CHANNEL_FAILURE when nothing was done.

## TC-SESSION-039 Break without a serial port

- Clause: CON-41 (RFC 4335 section 3)
- Preconditions: A pseudo-terminal handler.
- Input: `break`.
- Expected: Treated as an attention signal and passed on along chained sessions.

## TC-SESSION-040 Break without privilege

- Clause: CON-42 (RFC 4335 section 4)
- Preconditions: A policy that denies break.
- Input: `break`.
- Expected: CHANNEL_FAILURE; nothing is interrupted.

## TC-SESSION-041 Flow control request

- Clause: CON-32 (RFC 4254 section 6.8)
- Preconditions: A client.
- Input: `xon-xoff` from the server.
- Expected: The client may ignore it; no reply.

## TC-SESSION-042 Start request without a reply wanted

- Clause: CON-19 (RFC 4254 section 5.4); GoldBull design
- Preconditions: A server with a session handler and an open `session` channel.
- Input: `shell` with `want reply` false that fails.
- Expected: No reply is sent and the server closes the channel.

## TC-SESSION-044 Flag argument out of range

- Clause: CON-37 (RFC 4254 section 8); GoldBull design
- Preconditions: A server with a pseudo-terminal capable session handler.
- Input: `pty-req` with ECHO set to 2.
- Expected: CHANNEL_SUCCESS; that mode is not applied and the others are.
