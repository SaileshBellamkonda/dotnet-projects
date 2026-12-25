# Test cases: client

Clause ids are requirements and gaps of the specification digest, indexed from [the SSH developer read-me](../README.md); "GoldBull design" marks behaviour of our own. Tests use a controlled time provider and in-memory or loopback carriers. The cases of one connect are in [connecting](connect-00001.md). The cases of shells, commands and subsystems are in [client sessions](session-client-00001.md).

## TC-CLIENT-007 Several channels share a connection

- Clause: CON-4 (RFC 4254 section 5); GoldBull design
- Preconditions: A client and a test server.
- Input: Ten concurrent commands on one session.
- Expected: One TCP connection and ten channels; results are not mixed.

## TC-CLIENT-008 Server refuses another channel

- Clause: CON-50 (CON-G5); GoldBull design
- Preconditions: A server limit of 2 channels and a pool set to open further connections.
- Input: Three concurrent commands under a pool that allows more connections.
- Expected: The third command runs on a second connection and no failure is reported for it.

## TC-CLIENT-009 Pool reuses a connection

- Clause: GoldBull design
- Preconditions: A pool with idle time set.
- Input: Two commands to the same host one after the other.
- Expected: One handshake.

## TC-CLIENT-010 Pool key separates credentials

- Clause: GoldBull design; OPS-54 (GoldBull design)
- Preconditions: A pool.
- Input: The same host and user with different keys or passwords.
- Expected: Two connections; never shared.

## TC-CLIENT-011 Pool key separates host key policy and algorithms

- Clause: GoldBull design
- Preconditions: A pool.
- Input: The same target with another verifier, algorithm set or profile.
- Expected: Separate connections.

## TC-CLIENT-012 Pool key separates user, port and host name

- Clause: GoldBull design
- Preconditions: A pool.
- Input: Targets that differ in one of these.
- Expected: Separate connections; names that only resolve to one address are not merged.

## TC-CLIENT-013 Pool exhaustion

- Clause: GoldBull design
- Preconditions: A maximum of 2 connections, both busy.
- Input: A third request with a timeout.
- Expected: It waits and then fails with a pool-exhausted error; waiters are served in order.

## TC-CLIENT-014 Cancel a waiting request

- Clause: GoldBull design
- Preconditions: A pool with a maximum of 2 connections, both busy, and a third request waiting.
- Input: Cancel the waiter.
- Expected: It leaves the queue without consuming a slot.

## TC-CLIENT-015 Idle connection is closed

- Clause: GoldBull design
- Preconditions: An idle limit.
- Input: Time advances past it.
- Expected: The connection is disconnected with BY_APPLICATION and removed.

## TC-CLIENT-016 Broken pooled connection

- Clause: GoldBull design
- Preconditions: A pooled connection whose peer has gone.
- Input: The next request.
- Expected: The dead connection is discarded and a new one made; a command that may have run is not silently repeated.

## TC-CLIENT-017 Dispose the client

- Clause: GoldBull design
- Preconditions: Active sessions and a pool.
- Input: Dispose.
- Expected: Channels and connections close within a bound; later calls fail; no task is left.

## TC-CLIENT-018 Keepalive sent when idle

- Clause: FWD-49 (RFC 8071 section 4.1 (S7)); CON-2 (RFC 4254 section 4); GoldBull design
- Preconditions: A keepalive interval.
- Input: Time advances with no traffic.
- Expected: An unknown global request with a reply wanted is sent; a REQUEST_FAILURE counts as alive.

## TC-CLIENT-019 Traffic postpones keepalive

- Clause: GoldBull design
- Preconditions: A keepalive interval.
- Input: Data every half interval.
- Expected: No keepalive is sent.

## TC-CLIENT-020 Dead peer detected

- Clause: GoldBull design
- Preconditions: A peer that stops answering without closing; the missed reply limit is set to 3.
- Input: Time advances past three keepalive intervals.
- Expected: The connection is failed and every pending call ends with a connection-lost error.

## TC-CLIENT-021 Keepalive off

- Clause: GoldBull design
- Preconditions: No interval set.
- Input: A long idle period.
- Expected: Nothing is sent.

## TC-CLIENT-022 Reconnect with backoff

- Clause: GoldBull design
- Preconditions: Reconnect enabled with a first delay of 1 second, a cap of 30 seconds and the jitter source fixed to zero.
- Input: The server drops the connection and refuses for a while.
- Expected: Delays of 1, 2, 4, 8, 16, 30 and 30 seconds; a success resets the delay to 1 second.

## TC-CLIENT-023 Reconnect stops on authentication failure

- Clause: GoldBull design
- Preconditions: Reconnect enabled.
- Input: The credential is revoked before the reconnect.
- Expected: One attempt, then the failure is reported; no loop.

## TC-CLIENT-024 Reconnect stops on host key change

- Clause: GoldBull design; KEY-63 (RFC 4251 sections 4.1 and 9.3.4)
- Preconditions: Reconnect enabled.
- Input: The server comes back with another key.
- Expected: Stops and reports the changed key.

## TC-CLIENT-025 Reconnect storm

- Clause: GoldBull design
- Preconditions: 48 pooled targets on one server that restarts; the reconnect concurrency limit is set to 16.
- Input: All connections drop together.
- Expected: No more than 16 attempts run at once, and jitter spreads their start times.

## TC-CLIENT-026 Reconnect does not replay work

- Clause: GoldBull design
- Preconditions: A running command.
- Input: The connection drops and is re-established.
- Expected: The command is reported as interrupted and is not run again.

## TC-CLIENT-027 Attempt limit

- Clause: GoldBull design
- Preconditions: A maximum attempt count of 5.
- Input: A server that stays away.
- Expected: Gives up after 5 attempts with the last error.

## TC-CLIENT-028 Replaceable pool and reconnect policy

- Clause: GoldBull design
- Preconditions: A consumer policy double.
- Input: Normal use and a drop.
- Expected: The double decides reuse and delay; the built-in one is not consulted.

## TC-CLIENT-031 One registration per name

- Clause: GoldBull design
- Preconditions: A service collection.
- Input: The client is added twice.
- Expected: The client, its connection pool and its session client resolve, and the second call adds nothing.

## TC-CLIENT-032 Named clients are separate

- Clause: GoldBull design
- Preconditions: Two clients added under different names.
- Input: Both are resolved.
- Expected: Each name has its own client and pool, and no unnamed client exists.

## TC-CLIENT-033 Invalid settings are refused

- Clause: GoldBull design
- Preconditions: A client whose pool, keepalive or reconnect settings are out of range.
- Input: The pool is resolved.
- Expected: It fails with an error of options validation.

## TC-CLIENT-034 Carrier connector of an identity

- Clause: GoldBull design
- Preconditions: A client with a registered carrier connector, and an identity with a connector of its own.
- Input: A connect with the identity, and leases for two identities that differ in the connector only.
- Expected: The identity's connector opens the carrier and the registered one is not used; the two identities never share a connection.

## TC-CLIENT-035 Telemetry of a session

- Clause: OPS-70 (GoldBull design)
- Preconditions: Listeners for the activity source and the meter `GoldBull.Ssh.Client`.
- Input: A connect with authentication and a command.
- Expected: Activities and measurements appear under those names.

## TC-CLIENT-036 No secret in the client's telemetry

- Clause: OPS-71 (GoldBull design)
- Preconditions: Canary password, command and channel data; logging at every level.
- Input: A connect that fails on a wrong password, then one that succeeds and runs a command.
- Expected: No canary appears in a log, activity or metric.

## TC-CLIENT-037 No identity in metric tags

- Clause: OPS-72 (GoldBull design)
- Preconditions: A meter listener.
- Input: A command on a host and as a user that only this connection uses.
- Expected: No metric tag holds the host name, the user name or the command.

## TC-CLIENT-038 Revocation is looked up before a kept connection is used again

- Clause: KEY-62 (RFC 4251 section 4.1); GoldBull design
- Preconditions: A pooled connection, and a verifier whose answer about the server's key can be changed.
- Input: Further leases and channels while the answer is trusted, unknown, changed, revoked, rejected, an error, or does
  not come; one lease is still held when the key is revoked.
- Expected: A trusted, unknown or changed answer reuses the connection and the policy for unknown keys is not asked
  again. A revoked or rejected one disconnects it, the held lease included, with HOST_KEY_NOT_VERIFIABLE, and a new
  connection is made and verified. Without an answer the caller gets an error, the connection is not handed out and it
  stays in the pool.
