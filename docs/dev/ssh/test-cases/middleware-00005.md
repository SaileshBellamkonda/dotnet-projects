# Test cases: server connection middleware

"GoldBull design" marks behaviour of our own. Unless a case says otherwise, a middleware over the connection context records its calls, an audit sink records events and time is controlled.

## TC-MWCON-001 Once, before the connection is recorded

- Clause: GoldBull design
- Preconditions: A connection middleware.
- Input: Connect, log in, open two sessions.
- Expected: It is called exactly once, before the `connection` event and before any key exchange. It sees the server name and the client and server addresses.

## TC-MWCON-002 Not called for a refused client

- Clause: GoldBull design
- Preconditions: In turn: an address list, a full limit of unauthenticated connections, an address policy and a guard that refuse.
- Input: Connect.
- Expected: The middleware is not called.

## TC-MWCON-003 A refused connection

- Clause: GoldBull design
- Preconditions: A middleware that does not call `next`, then one that throws.
- Input: Connect.
- Expected: The client is disconnected before authentication. Exactly one `connection` event, with the outcome Denied, names the middleware; no successful `connection` event and no `disconnect` event.

## TC-MWCON-004 A refusal does not count against the client

- Clause: GoldBull design
- Preconditions: A guard that records failed attempts and a refusing middleware.
- Input: Connect repeatedly.
- Expected: The guard records no failed attempt.

## TC-MWCON-005 A hanging middleware

- Clause: GoldBull design
- Preconditions: A limit of one unauthenticated connection and a middleware that never returns.
- Input: Connect, advance the clock past the handshake timeout, connect again with the middleware passing.
- Expected: The first is refused and recorded at the timeout and its slot is free: the second is accepted.

## TC-MWCON-006 Its own time limit

- Clause: GoldBull design
- Preconditions: Carrier layers that use most of the handshake timeout and a middleware that takes most of it again.
- Input: Connect.
- Expected: The connection is accepted.

## TC-MWCON-007 After carrier layers

- Clause: GoldBull design
- Preconditions: A PROXY protocol layer that names another client address.
- Input: Connect.
- Expected: The middleware is called once, after the layers, and sees the named address.

## TC-MWCON-008 Drain cancels it

- Clause: GoldBull design
- Preconditions: A middleware that waits on its token.
- Input: Connect, then drain the server.
- Expected: The token is cancelled and the connection is not accepted.

## TC-MWCON-009 A base middleware sees connections

- Clause: GoldBull design
- Preconditions: A middleware over the base server context and one over the request context.
- Input: Connect and log in.
- Expected: The first is called for the connection; the second is not.

## TC-MWCON-010 Items reach the requests of the connection

- Clause: GoldBull design
- Preconditions: A connection middleware that sets an item and a command middleware.
- Input: Two connections that each run `exec`.
- Expected: Each command middleware call sees the item of its own connection.

## TC-MWCON-011 Separated mode

- Clause: GoldBull design
- Preconditions: A server with a network process and a middleware registered by factory that notes its side.
- Input: Connect, passing and then refusing.
- Expected: Only the monitor builds and calls it, once per connection; a refusal is recorded once and the client is disconnected.
