# Test cases: terminal handlers

Clause ids are requirements and gaps of the specification digest, indexed from [the SSH developer read-me](../README.md); "GoldBull design" marks behaviour of our own. Tests use a controlled time provider and in-memory or loopback carriers.

## TC-TERMINAL-001 Shell on a pseudo-terminal

- Clause: CON-25 (RFC 4254 section 6.5); GoldBull design
- Preconditions: Linux and Windows. An installed terminal handler and authorization that allows a shell.
- Input: `pty-req` then `shell`; write a command.
- Expected: Output and exit status arrive; the program sees a terminal.

## TC-TERMINAL-002 Command without a terminal

- Clause: CON-25 (RFC 4254 section 6.5); CON-10 (RFC 4254 section 5.2); RFC 4254 section 5.2
- Preconditions: Linux and Windows. An installed terminal handler and authorization that allows a shell.
- Input: `exec` writing to standard output and error.
- Expected: Separate streams and the exit status.

## TC-TERMINAL-003 Terminal type and size at start

- Clause: CON-30 (RFC 4254 section 6.2); RFC 4254 section 6.2
- Preconditions: Linux and Windows. An installed terminal handler and authorization that allows a shell.
- Input: `pty-req` with a type and size.
- Expected: The program reads that type and size.

## TC-TERMINAL-004 Resize

- Clause: CON-31 (RFC 4254 section 6.7)
- Preconditions: Linux and Windows. A running shell.
- Input: `window-change`.
- Expected: The program sees the new size.

## TC-TERMINAL-005 Linux terminal modes

- Clause: CON-35 (RFC 4254 section 8); CON-36 (RFC 4254 section 8); RFC 4254 section 8
- Preconditions: Linux.
- Input: Modes that turn echo off.
- Expected: Input is not echoed; unsupported modes are skipped.

## TC-TERMINAL-006 Windows modes

- Clause: CON-36 (RFC 4254 section 8); GoldBull design
- Preconditions: Windows.
- Input: A mode string.
- Expected: Modes with no console counterpart are ignored without error.

## TC-TERMINAL-007 Signal

- Clause: CON-33 (RFC 4254 section 6.9)
- Preconditions: Linux, a running program.
- Input: `signal` `INT`.
- Expected: The program receives it; on Windows the unsupported signals are ignored.

## TC-TERMINAL-008 Break

- Clause: CON-41 (RFC 4335 section 3)
- Preconditions: Linux and Windows. A running program.
- Input: `break`.
- Expected: The program receives the attention signal.

## TC-TERMINAL-009 Runs under the server account

- Clause: GoldBull design
- Preconditions: Linux and Windows. An installed terminal handler and authorization that allows a shell.
- Input: A command that prints its user.
- Expected: The server process account, whatever user name authenticated.

## TC-TERMINAL-010 Clean environment

- Clause: CON-29 (RFC 4254 section 6.4); GoldBull design
- Preconditions: Linux and Windows. A server process with secrets in its environment.
- Input: A shell that prints its environment.
- Expected: Only the configured and allowed variables are present.

## TC-TERMINAL-011 Channel closes while the program runs

- Clause: GoldBull design
- Preconditions: Linux and Windows. A long running command.
- Input: The client closes the channel.
- Expected: The program and its children are terminated within a bound and the terminal is released.

## TC-TERMINAL-012 Child process left behind

- Clause: GoldBull design
- Preconditions: Linux and Windows. A shell that starts a background child and exits; run once with the setting that ends children and once with the one that leaves them.
- Input: The shell ends.
- Expected: The channel closes within the bound in both runs; the child is ended in the first and keeps running in the second.

## TC-TERMINAL-013 Connection lost

- Clause: GoldBull design
- Preconditions: Linux and Windows. A running shell.
- Input: The connection drops.
- Expected: Processes end and no handle or descriptor is leaked.

## TC-TERMINAL-014 Server shutdown

- Clause: GoldBull design; OPS-51 (RFC 4253 section 11.1)
- Preconditions: Linux and Windows. Running shells.
- Input: Stop the server.
- Expected: Programs are ended after the drain time.

## TC-TERMINAL-015 Output flood

- Clause: CON-9 (RFC 4254 section 5.2); OPS-46 (GoldBull design)
- Preconditions: Linux and Windows. A program writing without end, and a client that stops reading.
- Input: Run it.
- Expected: The program is blocked by back pressure; server memory stays bounded.

## TC-TERMINAL-016 Input flood

- Clause: OPS-46 (GoldBull design)
- Preconditions: Linux and Windows. A program that does not read.
- Input: The client writes much data.
- Expected: The window is not replenished; no unbounded buffer.

## TC-TERMINAL-017 Program fails to start

- Clause: CON-27 (RFC 4254 section 6.5); GoldBull design
- Preconditions: Linux and Windows. A configured shell that does not exist.
- Input: `shell`.
- Expected: CHANNEL_FAILURE and a logged fault; no orphan terminal.

## TC-TERMINAL-018 No handler installed

- Clause: GoldBull design; CON-20 (RFC 4254 section 5.4)
- Preconditions: Linux and Windows. A server without a terminal handler.
- Input: `pty-req`, `shell` and `exec`.
- Expected: Each gets CHANNEL_FAILURE; no process is created.

## TC-TERMINAL-019 Binary output

- Clause: GoldBull design
- Preconditions: Linux and Windows. An installed terminal handler and authorization that allows a shell.
- Input: A command that writes all 256 byte values without a terminal.
- Expected: The bytes arrive unchanged.

## TC-TERMINAL-020 Exit status range

- Clause: CON-34 (RFC 4254 section 6.10); RFC 4254 section 6.10
- Preconditions: Linux and Windows. An installed terminal handler and authorization that allows a shell.
- Input: Programs ending with 0, 255 and, on Windows, a large code.
- Expected: The status is reported as a 32-bit value.

## TC-TERMINAL-021 Recording a terminal session

- Clause: OPS-23 (GoldBull design); OPS-24 (NIST SP 800-92 section 5.1.3)
- Preconditions: Linux and Windows. Recording enabled without input recording.
- Input: A session in which a password is typed at a no-echo prompt.
- Expected: Output and resize are recorded; the input is not.

## TC-TERMINAL-022 Hostile terminal type

- Clause: GoldBull design
- Preconditions: Linux and Windows. An installed terminal handler and authorization that allows a shell; the terminal type length limit is set to 64.
- Input: `pty-req` with a type holding path characters, one holding control characters and one of 65 characters.
- Expected: CHANNEL_FAILURE for each; the type never becomes a file path or command text.
