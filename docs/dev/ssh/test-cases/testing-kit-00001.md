# Test cases: testing kit

The testing package is our own design, so no specification states these rules. Where a case touches the protocol it
cites [the operations requirements](../spec/operations.md) (OPS) or [the key requirements](../spec/keys.md) (KEY).
Unless a case says otherwise, the test uses the testing package with its defaults, together with the client and server
of this library.

## TC-KIT-001 Client and server without sockets

- Clause: OPS-61 (RFC 4253 section 4, GoldBull design)
- Preconditions: The in-memory transport.
- Input: Connect, authenticate and run a command.
- Expected: It succeeds and the process opens no socket.

## TC-KIT-002 Ordered and complete stream

- Clause: OPS-61 (RFC 4253 section 4, GoldBull design)
- Preconditions: The in-memory transport.
- Input: Send 64 MiB of random data each way.
- Expected: Each side receives the same bytes in the same order.

## TC-KIT-003 Fragmentation

- Clause: GoldBull design
- Preconditions: A fragment size of 1 byte, then random sizes from a fixed seed.
- Input: Run a session.
- Expected: Both runs succeed.

## TC-KIT-004 Delay

- Clause: GoldBull design
- Preconditions: A delay of 5 seconds on a controlled clock.
- Input: Send one message and move the clock to 4 and then 5 seconds.
- Expected: Nothing arrives at 4 seconds and the message arrives at 5.

## TC-KIT-005 Cut at a chosen byte

- Clause: GoldBull design
- Preconditions: A cut after 99 bytes of the client stream.
- Input: Connect.
- Expected: The server receives exactly 99 bytes and both sides report a lost connection.

## TC-KIT-006 Changed byte

- Clause: GoldBull design
- Preconditions: A change set for one byte of the encrypted payload of a packet sent after NEWKEYS.
- Input: Send data.
- Expected: The receiver ends the connection with MAC_ERROR.

## TC-KIT-007 Repeatable failures

- Clause: GoldBull design
- Preconditions: Random fragmentation and delay with seed 42.
- Input: Run the same script twice.
- Expected: Both runs record the same delivery sequence.

## TC-KIT-008 Stalled peer

- Clause: GoldBull design
- Preconditions: One direction stops delivering.
- Input: Send data and cancel after 30 seconds on the controlled clock.
- Expected: The call ends with cancellation and disposal completes.

## TC-KIT-009 Fake server script

- Clause: GoldBull design
- Preconditions: A fake server told to accept `alice` and answer `uptime` with a fixed line and status 0.
- Input: The client runs `uptime`.
- Expected: The client gets the line and status, and the fake reports the user, method and command it received.

## TC-KIT-010 Unscripted request

- Clause: GoldBull design
- Preconditions: The fake of TC-KIT-009.
- Input: The client runs `reboot`.
- Expected: The request gets CHANNEL_FAILURE and the fake records it as unexpected.

## TC-KIT-011 Fake client

- Clause: GoldBull design
- Preconditions: A server under test that lets the user log in, and a fake client that sends a set message sequence.
- Input: Run a wrong password and then a right one.
- Expected: The fake records USERAUTH_FAILURE and then USERAUTH_SUCCESS.

## TC-KIT-012 No network by accident

- Clause: GoldBull design
- Preconditions: A fake server.
- Input: Look for a way to start it on an address.
- Expected: The package has no member that listens on or connects to a network address.

## TC-KIT-013 Keys and credentials are generated

- Clause: GoldBull design
- Preconditions: Two fake servers.
- Input: Read their host keys and scan the package for key material.
- Expected: The keys differ, none is stored in the package and no file is written.

## TC-KIT-014 Public contracts only

- Clause: GoldBull design
- Preconditions: The built testing assembly.
- Input: The architecture check of references and internals access.
- Expected: It uses no internal member of another SSH assembly and no repository test library.

## TC-KIT-015 Fake trusts nothing by itself

- Clause: KEY-63 (RFC 4251 sections 4.1 and 9.3.4)
- Preconditions: A client with default host key verification against a fake server.
- Input: Connect without telling the client the fake key.
- Expected: The connection fails as an unknown host key.

## TC-KIT-016 Disposal

- Clause: GoldBull design
- Preconditions: Fake peers with open channels.
- Input: Dispose them.
- Expected: All pending calls finish with an error and no task is left running: a call of a disposed fake client fails
  as disposed, and a client of the libraries loses the connection to a disposed fake server.

## TC-KIT-017 Cipher and MAC scenarios

- Clause: GoldBull design
- Preconditions: The scenario sets for ciphers and MAC algorithms.
- Input: Run each scenario against every built-in, legacy and experimental ones included, and against planted faulty
  implementations.
- Expected: Every built-in passes. A faulty one fails a scenario whose message names it and the rule.

## TC-KIT-018 Key exchange scenarios

- Clause: GoldBull design
- Preconditions: The scenario set for key exchange methods.
- Input: Run each scenario against every built-in method and against planted faulty methods.
- Expected: Every built-in passes. A faulty one fails.

## TC-KIT-019 Audit sink scenarios

- Clause: GoldBull design
- Preconditions: The scenario set for audit sinks, with a harness that reads back what a sink stored.
- Input: Run each scenario against the syslog exporter and against planted faulty sinks.
- Expected: The exporter passes. A sink that loses, repeats or splits events fails.

## TC-KIT-020 No test framework needed

- Clause: GoldBull design
- Preconditions: The built testing assembly.
- Input: Read its references.
- Expected: It references no test framework.

