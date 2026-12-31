# Test cases: client middleware

"GoldBull design" marks behaviour of our own. Unless a case says otherwise, a client has middleware over the connect and the operation contexts that record their calls, an audit sink records events and time is controlled. "Refused connect" means a connect middleware that does not call `next`.

## TC-MWCLI-001 Once for each real connection

- Clause: GoldBull design
- Preconditions: A connect middleware.
- Input: Connect and open two channels.
- Expected: It is called once, before the carrier is opened, with the hop and no call home.

## TC-MWCLI-002 A refused connect

- Clause: GoldBull design
- Preconditions: A refused connect, then a middleware that throws.
- Input: Connect.
- Expected: The call fails with the refusal exception, no carrier is opened, and a `connection` event with the outcome Denied that names the middleware is the only `connection` event.

## TC-MWCLI-003 After the local lookups

- Clause: GoldBull design
- Preconditions: An identity whose name is not registered.
- Input: Connect.
- Expected: The call fails as it does without middleware, and the middleware is not called.

## TC-MWCLI-004 Outside the handshake time limit

- Clause: GoldBull design
- Preconditions: A connect middleware that passes after more than the handshake timeout.
- Input: Connect.
- Expected: The connection is made.

## TC-MWCLI-005 The caller gives up

- Clause: GoldBull design
- Preconditions: A connect middleware that waits and ignores its token.
- Input: Cancel the caller's token.
- Expected: The connect ends with cancellation and no carrier is opened.

## TC-MWCLI-006 Call home

- Clause: GoldBull design
- Preconditions: A call home listener and a connect middleware.
- Input: Let a server call home with a trusted host key, then one with an unknown key.
- Expected: For the first it is called once, after the key exchange and before any credential, marked as call home. For the second it is not called.

## TC-MWCLI-007 A refused call home

- Clause: GoldBull design
- Preconditions: A refused connect on a call home client.
- Input: Let a server call home.
- Expected: The server receives no authentication request, the carrier is closed and the refusal is recorded.

## TC-MWCLI-008 Jump hosts

- Clause: GoldBull design
- Preconditions: Two jump hosts and a target.
- Input: Connect through them.
- Expected: The connect middleware is called once for each of the three connections, each with its hop.

## TC-MWCLI-009 A refused hop

- Clause: GoldBull design
- Preconditions: A connect middleware that refuses the second hop.
- Input: Connect through two hosts.
- Expected: The call fails as a jump failure caused by the refusal, and the first hop's connection is disposed.

## TC-MWCLI-010 A pool does not retry a refusal

- Clause: GoldBull design
- Preconditions: A pool with a reconnect policy and a refused connect.
- Input: Several callers rent the same identity at once.
- Expected: The middleware is called once, every caller gets the refusal and no further attempt follows.

## TC-MWCLI-011 Leases do not run it again

- Clause: GoldBull design
- Preconditions: A pool and a connect middleware.
- Input: Rent, return and rent again; then drop the connection and rent once more.
- Expected: It is called once for the first connection and once for the new one.

## TC-MWCLI-012 A resumable session does not retry a refusal

- Clause: GoldBull design
- Preconditions: A resumable session, and a connect middleware that passes once and then refuses.
- Input: Drop the connection.
- Expected: One reconnect attempt, then the session ends with the refusal.

## TC-MWCLI-013 Each operation is asked before it is recorded

- Clause: GoldBull design
- Preconditions: Operation middleware.
- Input: A session open, a custom channel open, `exec`, `shell`, a subsystem and a remote forwarding.
- Expected: It is called once for each, before the audit event and before anything is sent.

## TC-MWCLI-014 A refused channel open

- Clause: GoldBull design
- Preconditions: A refusing operation middleware.
- Input: Open a session and a custom channel.
- Expected: Each fails with `SshChannelOpenException`, administratively prohibited. Nothing is sent; a `channel` event with the outcome Denied names the middleware and none says success.

## TC-MWCLI-015 A refused command, shell or subsystem

- Clause: GoldBull design
- Preconditions: An open session and a refusing middleware.
- Input: `exec`, `shell` and a subsystem.
- Expected: Each fails and the server receives no request. Each leaves an event of its type with the outcome Denied that names the middleware, and none with success.

## TC-MWCLI-016 Feature contexts

- Clause: GoldBull design
- Preconditions: Command, shell, subsystem and forwarding middleware, and one over the operation context.
- Input: One operation of each kind.
- Expected: Each feature middleware is called for its own kind only, with the command, the terminal, the name or the target. The operation middleware sees them all.

## TC-MWCLI-017 A base context sees connect and operations

- Clause: GoldBull design
- Preconditions: A middleware over the base client context.
- Input: Connect and `exec`.
- Expected: It is called for the connect, the session open and the command.

## TC-MWCLI-018 A refused remote forwarding

- Clause: GoldBull design
- Preconditions: A forwarding middleware that refuses.
- Input: `ForwardRemoteAsync`, and `tcpip-forward` through `SendGlobalRequestAsync`.
- Expected: Each fails as administratively prohibited, sends nothing and leaves a `forwarding` event with the outcome Denied.

## TC-MWCLI-019 A resumed session is a session

- Clause: GoldBull design
- Preconditions: A resumable session and command middleware.
- Input: `exec` on it, passing and then refusing.
- Expected: The command context is run, and a refusal sends no request.

## TC-MWCLI-020 SFTP and public key clients

- Clause: GoldBull design
- Preconditions: A subsystem middleware that refuses.
- Input: Open an SFTP client and a public key client.
- Expected: Each fails with the refusal, sends no subsystem request and leaves no channel open.

## TC-MWCLI-021 Traffic the client makes for itself

- Clause: GoldBull design
- Preconditions: Keepalive, host key rotation and a connection hook that sends a global request.
- Input: Let each run.
- Expected: No middleware is called for them.

## TC-MWCLI-022 A local TCP forwarding

- Clause: GoldBull design
- Preconditions: A local forwarding listener and a forwarding middleware.
- Input: Two local connections, the second refused.
- Expected: It is called once per local connection; the second is closed and no channel is opened for it.

## TC-MWCLI-023 A refusal at an HTTP proxy front

- Clause: RFC 9110 section 15.5.4; GoldBull design
- Preconditions: An HTTP CONNECT forwarding and a refusing middleware.
- Input: A CONNECT request.
- Expected: The answer is 403.

## TC-MWCLI-024 A refusal at a SOCKS front

- Clause: RFC 1928 section 6; GoldBull design
- Preconditions: A SOCKS5 forwarding and a refusing middleware.
- Input: A CONNECT command.
- Expected: The reply code is 2, connection not allowed by ruleset.

## TC-MWCLI-025 Broker connections use the broker client's middleware

- Clause: GoldBull design
- Preconditions: A broker with connect and operation middleware on its own client.
- Input: A local peer asks for a session and `exec`.
- Expected: The connect middleware is called for the broker's connection and the operation middleware for the open and the command.

## TC-MWCLI-026 A refusal through the broker

- Clause: GoldBull design
- Preconditions: A broker whose middleware refuses the connect, then the command.
- Input: A local peer asks for a session and `exec`.
- Expected: The peer gets a refusal, not a general failure, and the audit records the refusal.

## TC-MWCLI-027 Middleware on a brokered name

- Clause: GoldBull design
- Preconditions: Connect middleware, then operation middleware, registered on the client name that is brokered.
- Input: Start the host.
- Expected: The start fails and names the client.
