# Test cases: call home

Clause ids are requirements and gaps of [the forwarding requirements](../spec/forwarding.md) and the other digest pages; "GoldBull design" marks behaviour of our own. Tests use loopback or in-memory carriers and a controlled time provider.

## TC-CALLHOME-001 Reversed connection

- Clause: FWD-45 (RFC 8071 sections 1 and 1.4)
- Preconditions: A call home listener on the client side and a caller on the server side. The caller's host key is pinned.
- Input: The caller connects.
- Expected: The listener runs the SSH client role over the accepted connection and opens a session.

## TC-CALLHOME-002 Roles do not change

- Clause: FWD-45 (RFC 8071 sections 1 and 1.4)
- Preconditions: A call home listener on the client side and a caller on the server side.
- Input: Record the key exchange and the first request.
- Expected: The caller presents a host key as server and the listener sends the service request as client.

## TC-CALLHOME-003 Pinned key

- Clause: FWD-46 (RFC 8071 sections 3.1 and 5)
- Preconditions: A call home listener on the client side and a caller on the server side. The key is pinned.
- Input: The caller connects.
- Expected: Authentication proceeds.

## TC-CALLHOME-004 Certificate chain

- Clause: FWD-46 (RFC 8071 sections 3.1 and 5)
- Preconditions: A call home listener on the client side and a caller on the server side. A trusted issuer certificate is configured.
- Input: A caller with a certificate chain to it and the registered name.
- Expected: Authentication proceeds.

## TC-CALLHOME-005 Unknown caller

- Clause: FWD-46 (RFC 8071 sections 3.1 and 5); GoldBull design
- Preconditions: A call home listener on the client side and a caller on the server side. No record for the key.
- Input: The caller connects.
- Expected: The connection closes before any authentication request.

## TC-CALLHOME-006 Key mismatch

- Clause: FWD-46 (RFC 8071 sections 3.1 and 5); KEY-63 (RFC 4251 sections 4.1 and 9.3.4)
- Preconditions: A call home listener on the client side and a caller on the server side. A record for the caller with another key.
- Input: The caller connects.
- Expected: The connect call fails with the changed host key error and no credential is sent.

## TC-CALLHOME-007 Identity is the key, not the address

- Clause: FWD-46 (RFC 8071 sections 3.1 and 5); GoldBull design
- Preconditions: A call home listener on the client side and a caller on the server side. A known address presents an unknown key.
- Input: Connect.
- Expected: Closed as an unknown caller.

## TC-CALLHOME-008 Address change

- Clause: GoldBull design
- Preconditions: A call home listener on the client side and a caller on the server side. A registered caller.
- Input: The same key connects from a new address.
- Expected: It is accepted as the same caller.

## TC-CALLHOME-009 Credentials bound to the host key

- Clause: FWD-47 (RFC 8071 section 3.1 (C7))
- Preconditions: A call home listener on the client side and a caller on the server side. Two callers with different credentials.
- Input: Each connects.
- Expected: Each receives only the credential registered with its key.

## TC-CALLHOME-010 Caller closes unauthenticated listener

- Clause: FWD-48 (RFC 8071 section 4.1 (S5)); AUT-4 (RFC 4252 section 4)
- Preconditions: A caller and a listener double that never authenticates.
- Input: Time advances 10 minutes.
- Expected: The caller closes the connection.

## TC-CALLHOME-011 Authentication fails

- Clause: FWD-47 (RFC 8071 section 3.1 (C7)); GoldBull design
- Preconditions: A call home listener on the client side and a caller on the server side.
- Input: The caller rejects the credential.
- Expected: The listener records the failure and closes; it does not try another caller's credential.

## TC-CALLHOME-012 Pending caller limit

- Clause: FWD-75 (GoldBull design)
- Preconditions: A call home listener on the client side and a caller on the server side. Default settings and 100 callers that never finish.
- Input: A 101st caller.
- Expected: It is closed and the 100 are unaffected.

## TC-CALLHOME-013 Stalled caller

- Clause: TRN-G37 (RFC 4253 section 7)
- Preconditions: A call home listener on the client side and a caller on the server side.
- Input: A caller connects and sends nothing; time advances 30 seconds.
- Expected: The connection closes.

## TC-CALLHOME-014 Garbage caller

- Clause: GoldBull design
- Preconditions: A call home listener on the client side and a caller on the server side.
- Input: Random bytes, then a good caller.
- Expected: The first is closed and the second served.

## TC-CALLHOME-015 Connection flood

- Clause: FWD-75 (GoldBull design); OPS-42 (GoldBull design); GoldBull design
- Preconditions: A call home listener on the client side and a caller on the server side.
- Input: 1000 connections in one second from one address.
- Expected: Every connection beyond the rate and per address limits is closed before key exchange.

## TC-CALLHOME-016 Keepalive

- Clause: FWD-49 (RFC 8071 section 4.1 (S7))
- Preconditions: A persistent caller with a keepalive interval of 30 seconds.
- Input: The connection is idle for 30 seconds.
- Expected: An unknown global request with a reply wanted is sent.

## TC-CALLHOME-017 Dead listener detected

- Clause: FWD-49 (RFC 8071 section 4.1 (S7)); GoldBull design
- Preconditions: A persistent caller with a missed reply limit of 3.
- Input: The listener stops answering for three intervals.
- Expected: The caller closes the connection and starts reconnecting.

## TC-CALLHOME-018 Reconnect backoff

- Clause: FWD-76 (FWD-49, the values GoldBull design); FWD-49 (RFC 8071 section 4.1 (S7))
- Preconditions: The jitter source is fixed to zero.
- Input: The listener refuses for two minutes.
- Expected: Delays of 1, 2, 4, 8, 16, 30 and 30 seconds.

## TC-CALLHOME-019 Backoff resets

- Clause: FWD-76 (FWD-49, the values GoldBull design)
- Preconditions: A caller that has backed off to 30 seconds.
- Input: A connection succeeds and later drops.
- Expected: The next delay is 1 second.

## TC-CALLHOME-020 Jitter spreads callers

- Clause: FWD-76 (FWD-49, the values GoldBull design)
- Preconditions: 50 callers and one restarted listener.
- Input: All reconnect.
- Expected: Their attempt times differ.

## TC-CALLHOME-021 Stop ends the loop

- Clause: GoldBull design
- Preconditions: A caller waiting to reconnect.
- Input: It is stopped.
- Expected: No further attempt is made and no task is left.

## TC-CALLHOME-022 No default port from the RFC

- Clause: GoldBull design
- Preconditions: A caller with no port configured.
- Input: Start.
- Expected: The start fails; 4334 to 4336 are not assumed.

## TC-CALLHOME-023 Registered caller during a flood

- Clause: FWD-75 (GoldBull design); OPS-42 (GoldBull design); GoldBull design
- Preconditions: A flood from one address is running.
- Input: A registered caller connects from another address.
- Expected: It is served.
