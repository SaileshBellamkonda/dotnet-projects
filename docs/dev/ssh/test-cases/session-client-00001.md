# Test cases: client sessions

Clause ids are requirements and gaps of [the connection requirements](../spec/connection.md). These cases check what our client sends, accepts and reports. Unless a case says otherwise, the client is connected and authenticated, the server is a test double that accepts `session` channels and acts as the program, and the client starts it on a channel it opened.

## TC-SESSCLIENT-001 Shell

- Clause: CON-27 (RFC 4254 section 6.5); CON-28 (RFC 4254 section 6.5)
- Preconditions: A server that accepts `shell`.
- Input: The client starts a shell, writes input and reads output.
- Expected: `shell` with a reply wanted; input reaches the program and its output reaches the client.

## TC-SESSCLIENT-002 Shell refused

- Clause: CON-27 (RFC 4254 section 6.5)
- Preconditions: A server that answers `shell` with CHANNEL_FAILURE.
- Input: The client starts a shell.
- Expected: The start fails with an error.

## TC-SESSCLIENT-003 Command bytes unchanged

- Clause: CON-27 (RFC 4254 section 6.5); GoldBull design
- Preconditions: A server that accepts `exec`.
- Input: A command with shell metacharacters and characters outside ASCII.
- Expected: `exec` with a reply wanted and the command as UTF-8, unchanged.

## TC-SESSCLIENT-004 Command refused

- Clause: CON-27 (RFC 4254 section 6.5)
- Preconditions: A server that answers `exec` with CHANNEL_FAILURE.
- Input: The client starts a command.
- Expected: The start fails with an error.

## TC-SESSCLIENT-005 Pseudo-terminal before the start

- Clause: CON-30 (RFC 4254 section 6.2); CON-27 (RFC 4254 section 6.5)
- Preconditions: A server that accepts `pty-req` and `shell`.
- Input: A shell with a terminal type, size and modes.
- Expected: `pty-req` with the type, the four sizes and the modes ended by opcode 0, then `shell`.

## TC-SESSCLIENT-006 Flag values

- Clause: CON-37 (RFC 4254 section 8); RFC 4254 section 8
- Preconditions: A server that accepts `pty-req` and `shell`.
- Input: Flag modes set to 0 and 1, and a control character mode of 255.
- Expected: Each flag argument is 0 or 1 and 255, which marks an unused control character, arrives unchanged.

## TC-SESSCLIENT-007 Pseudo-terminal refused

- Clause: GoldBull design
- Preconditions: A server that answers `pty-req` with CHANNEL_FAILURE.
- Input: A shell with a terminal.
- Expected: The start fails with an error and no `shell` request is sent.

## TC-SESSCLIENT-008 Environment before the start

- Clause: CON-29 (RFC 4254 section 6.4); GoldBull design
- Preconditions: A server that refuses the variable `LANG` and accepts the others.
- Input: A shell with the variables `LANG` and `TERM_PROGRAM`.
- Expected: Both are sent before `shell`, and the shell starts.

## TC-SESSCLIENT-009 Exit status

- Clause: CON-34 (RFC 4254 section 6.10)
- Preconditions: A running command.
- Input: `exit-status` 3, EOF and CLOSE.
- Expected: The result has status 3 and no signal.

## TC-SESSCLIENT-010 Exit by signal

- Clause: CON-34 (RFC 4254 section 6.10); RFC 4254 section 6.10
- Preconditions: A running command.
- Input: `exit-signal` with `TERM`, the core dumped flag and a message, then CLOSE.
- Expected: The result has the signal name, the flag and the message, and no status.

## TC-SESSCLIENT-011 Both exit messages

- Clause: CON-G9 (RFC 4254 section 6.10)
- Preconditions: A running command.
- Input: `exit-status` then `exit-signal`; separately `exit-signal` then `exit-status`; each pair after EOF.
- Expected: The first is kept; messages are accepted until CLOSE.

## TC-SESSCLIENT-012 No exit message

- Clause: GoldBull design
- Preconditions: A running command.
- Input: CLOSE with neither exit message.
- Expected: The result reports an unknown exit, not status 0.

## TC-SESSCLIENT-013 Output after exit status

- Clause: CON-18 (RFC 4254 section 5.3); CON-34 (RFC 4254 section 6.10)
- Preconditions: A running command.
- Input: Data still arriving after `exit-status`.
- Expected: All data sent before CLOSE is delivered.

## TC-SESSCLIENT-014 Standard error

- Clause: CON-10 (RFC 4254 section 5.2); RFC 4254 section 5.2
- Preconditions: A running command.
- Input: The program writes to both streams as soon as it has started.
- Expected: Error output arrives on the separate stream and none of it is lost.

## TC-SESSCLIENT-015 Large output on both streams

- Clause: CON-9 (RFC 4254 section 5.2); GoldBull design
- Preconditions: A running command.
- Input: The program writes 8 MiB to standard output and 8 MiB to standard error; the caller reads both.
- Expected: Both arrive in full; neither full window deadlocks the other.

## TC-SESSCLIENT-016 Flow control request

- Clause: CON-32 (RFC 4254 section 6.8)
- Preconditions: A running shell.
- Input: `xon-xoff` from the server, then output.
- Expected: The client ignores it, sends no reply and reads the output.

## TC-SESSCLIENT-017 Window change

- Clause: CON-31 (RFC 4254 section 6.7)
- Preconditions: A running shell with a terminal.
- Input: The caller resizes it.
- Expected: `window-change` with the four sizes and no reply wanted.

## TC-SESSCLIENT-018 Signal

- Clause: CON-51 (RFC 4254 section 6.9); RFC 4254 section 6.9
- Preconditions: A running shell.
- Input: The caller sends `INT`.
- Expected: `signal` with the name without `SIG` and no reply wanted.

## TC-SESSCLIENT-019 Break

- Clause: CON-38 (RFC 4335 section 3); CON-39 (RFC 4335 section 3)
- Preconditions: A running shell.
- Input: A break of 500 ms that the server does, and one that it refuses.
- Expected: `break` with 500 and a reply wanted; the caller is told yes, then no.

## TC-SESSCLIENT-020 Connection lost while a command runs

- Clause: GoldBull design
- Preconditions: A running command.
- Input: The server disconnects.
- Expected: The result of the program fails with a disconnect error, not with an exit.

## TC-SESSCLIENT-021 Cancelled start

- Clause: GoldBull design
- Preconditions: A server that does not answer `exec`.
- Input: The caller cancels the start.
- Expected: The start ends with cancellation and the client closes the channel.

## TC-SESSCLIENT-022 Disposing a program

- Clause: GoldBull design
- Preconditions: A running shell.
- Input: The caller disposes the program.
- Expected: The client closes the channel.

## TC-SESSCLIENT-023 Subsystem as a stream

- Clause: the extension contract section of the connection requirements; CON-14 (RFC 4254 section 5.3); GoldBull design
- Preconditions: A server subsystem that echoes.
- Input: The client opens it and reads and writes a stream.
- Expected: Bytes round-trip; completing the writer sends EOF.

## TC-SESSCLIENT-024 Subsystem refused

- Clause: CON-27 (RFC 4254 section 6.5)
- Preconditions: A server without the subsystem.
- Input: The client asks for it.
- Expected: The start fails with an error.
