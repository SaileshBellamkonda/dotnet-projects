# Test cases: network process

The start of the network process of a connection and its first messages are GoldBull design. The cases that start a process run on Linux only. A network process does not yet drop the identity of the server.

## TC-SEPARATION-001 Fixed descriptors

- Clause: GoldBull design
- Preconditions: An accepted socket and a further inheritable descriptor in the server.
- Input: Start a process.
- Expected: Descriptors 0 to 2 are the null device, 3 is the channel, 4 is the socket, and there is no other.

## TC-SEPARATION-002 Environment

- Clause: GoldBull design
- Preconditions: A server with an environment of its own.
- Input: Start a process.
- Expected: Only the listed variables, with runtime diagnostics off.

## TC-SEPARATION-003 Reaping

- Clause: GoldBull design
- Preconditions: One process that ends and one that waits.
- Input: Kill the waiting one.
- Expected: Both are reaped, with their exit code and signal.

## TC-SEPARATION-004 Arguments

- Clause: GoldBull design
- Preconditions: Arguments with and without the marker.
- Input: Run as a network process.
- Expected: Without the marker nothing is done; with it, incomplete arguments are refused.

## TC-SEPARATION-005 Same names

- Clause: GoldBull design
- Preconditions: Monitor and network process built alike.
- Input: Start check.
- Expected: Accepted.

## TC-SEPARATION-006 Extra name

- Clause: GoldBull design
- Preconditions: A network process with one more subsystem.
- Input: Start check.
- Expected: Refused, naming the subsystem.

## TC-SEPARATION-007 Missing name

- Clause: GoldBull design
- Preconditions: A monitor with one more subsystem.
- Input: Start check.
- Expected: Refused, naming the subsystem.

## TC-SEPARATION-008 Version and build

- Clause: GoldBull design
- Preconditions: A hello of another version or build.
- Input: Accept it.
- Expected: Refused and not answered.

## TC-SEPARATION-009 No diagnostic socket

- Clause: GoldBull design
- Preconditions: A running network process.
- Input: Look for the diagnostic socket of the runtime.
- Expected: There is none.

## TC-SEPARATION-010 Start of a separated server that differs

- Clause: GoldBull design
- Preconditions: A separated server whose network process has one more subsystem.
- Input: Start the server.
- Expected: The start fails, naming the subsystem.

## TC-SEPARATION-011 No connection in the server's process

- Clause: GoldBull design
- Preconditions: A started separated server, before the monitor can serve a connection.
- Input: Serve a carrier.
- Expected: Refused as service not available; no connection is listed.
