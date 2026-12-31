# Test cases: server request middleware

"GoldBull design" marks behaviour of our own. Unless a case says otherwise, the built-in checks allow, the user `alice` is authenticated, a middleware that records its calls is registered over the request context, an audit sink records events and time is controlled. "Refused and recorded" means: the request fails, a `policy-decision` event with the outcome Denied names the middleware, and no event says the request was allowed.

## TC-MWREQ-001 Once for each request

- Clause: GoldBull design
- Preconditions: A shell handler, a command handler, a consumer channel type, request, global request and subsystem.
- Input: One of each: session open, `env`, `pty-req`, `shell`, `window-change`, `signal`, `break`, `exec`, the consumer open, request, global request and subsystem.
- Expected: The middleware is called exactly once for each, with the user and the kind and name of the request.

## TC-MWREQ-002 Each kind can be refused

- Clause: GoldBull design
- Preconditions: A middleware that does not call `next`.
- Input: Each request of TC-MWREQ-001.
- Expected: Each is refused and recorded; no handler is called and nothing starts or changes. A refused `env` leaves the variable unset.

## TC-MWREQ-003 How a refusal reaches the client

- Clause: RFC 4254 sections 5.1 and 5.4; GoldBull design
- Preconditions: A refusing middleware.
- Input: A channel open, a channel request and a global request.
- Expected: The open fails as administratively prohibited; the two requests get failure replies and the connection stays.

## TC-MWREQ-004 A throw or a missing await refuses

- Clause: GoldBull design
- Preconditions: A middleware that throws, then one that calls `next` without awaiting it.
- Input: `exec`.
- Expected: Each time the request is refused and recorded.

## TC-MWREQ-005 A failing middleware and an unrecordable refusal

- Clause: GoldBull design
- Preconditions: A refusing middleware and an audit sink that rejects `policy-decision` events.
- Input: `exec`.
- Expected: The request is still refused.

## TC-MWREQ-006 Not called when a built-in check refuses

- Clause: GoldBull design
- Preconditions: In turn: a draining server, a key restriction, a denying policy, a declined approval and a session limit of a key.
- Input: A request that the check refuses.
- Expected: The middleware is not called.

## TC-MWREQ-007 After approval, before the allow records

- Clause: GoldBull design
- Preconditions: A policy that holds commands, an approver that approves and a session recorder.
- Input: `exec`, with the middleware refusing.
- Expected: The approval is recorded and then the denial. No `command` event and no recording.

## TC-MWREQ-008 Order and builder

- Clause: GoldBull design
- Preconditions: Two request middleware ordered by the builder against their registration order.
- Input: `exec`.
- Expected: They run in the builder's order between the built-in checks and the `command` event.

## TC-MWREQ-009 next returns when the request is answered

- Clause: GoldBull design
- Preconditions: A command that keeps running, and a middleware that notes when `next` returns.
- Input: `exec`.
- Expected: `next` returns after the request succeeds, while the command still runs.

## TC-MWREQ-010 Login context

- Clause: GoldBull design
- Preconditions: A login middleware.
- Input: Log in with a public key and then a password as two required methods.
- Expected: It is called once, after both, with the user and both methods.

## TC-MWREQ-011 Login not asked without a complete, allowed login

- Clause: GoldBull design
- Preconditions: A login middleware.
- Input: A wrong password, a public key query, a partial success alone and a login a policy refuses.
- Expected: It is not called.

## TC-MWREQ-012 A refused login

- Clause: GoldBull design
- Preconditions: Operating system accounts, a lockout guard that records and a refusing login middleware.
- Input: A correct password.
- Expected: The client gets a failure; a Denied event of the action `login` that names the middleware and an `authentication` event with the outcome Failure are recorded, the guard counts the attempt and no account session is opened.

## TC-MWREQ-013 A login middleware that hangs

- Clause: GoldBull design
- Preconditions: An authentication timeout shorter than the middleware time limit and a login middleware that never returns.
- Input: A correct password; advance the clock past the authentication timeout.
- Expected: The login does not succeed and the middleware's token is cancelled.

## TC-MWREQ-014 Command context

- Clause: GoldBull design
- Preconditions: A command middleware.
- Input: `pty-req` and then `exec date`.
- Expected: It is called once with `date`, not forced, and the terminal.

## TC-MWREQ-015 The forced command is what is seen

- Clause: GoldBull design
- Preconditions: A command middleware and a key that sets `backup`.
- Input: `exec date`, and on another session `shell`.
- Expected: It is called once each with `backup`, marked as forced. A refusal leaves no `command` event.

## TC-MWREQ-016 Shell context

- Clause: GoldBull design
- Preconditions: A shell and a command middleware.
- Input: `env`, `pty-req`, then `shell`.
- Expected: The shell middleware is called once with the terminal and the environment; the command middleware is not.

## TC-MWREQ-017 Subsystem context

- Clause: GoldBull design
- Preconditions: A subsystem middleware, a consumer subsystem and the `sftp` subsystem.
- Input: Start each.
- Expected: It is called once each with the name. A refusal leaves the subsystem not run and no `subsystem` event.

## TC-MWREQ-018 Feature middleware sees only its feature

- Clause: GoldBull design
- Preconditions: Login, command, shell, subsystem, forwarding and resume middleware, and one over the request context placed before them.
- Input: A login, `exec`, `shell`, a subsystem, a forwarding and an attach.
- Expected: Each feature middleware is called for its own requests only, after the request middleware.

## TC-MWREQ-019 Items reach later stages

- Clause: GoldBull design
- Preconditions: A login middleware that sets an item and a command middleware.
- Input: Log in and `exec`, on two connections.
- Expected: The command middleware sees the item of its own connection only.

## TC-MWREQ-020 Items do not change a decision

- Clause: GoldBull design
- Preconditions: A policy that denies `reboot`, and a login middleware that puts items in the bag.
- Input: `exec reboot`.
- Expected: The request is denied.

## TC-MWREQ-021 A consumer command handler

- Clause: GoldBull design
- Preconditions: A consumer handler for `exec`.
- Input: `exec`, with the command middleware passing and then refusing.
- Expected: It is called once each time; the refusal keeps the handler from being called and leaves no `command` event.

## TC-MWREQ-022 A refused host key proof

- Clause: GoldBull design
- Preconditions: Host key rotation on both sides and a middleware that refuses `hostkeys-prove-00@openssh.com`.
- Input: Let the client ask for the proof.
- Expected: The request is refused and recorded, the client keeps its stored keys and the connection stays usable.

## TC-MWREQ-023 Forwarding connect

- Clause: GoldBull design
- Preconditions: A forwarding middleware.
- Input: `direct-tcpip` and `direct-streamlocal@openssh.com`, passing and then refusing.
- Expected: Called once each, with the kind, the direction and the target. A refusal dials nothing, fails the open as administratively prohibited, is recorded and leaves no `forwarding` or `channel` event.

## TC-MWREQ-024 Forwarding listen

- Clause: GoldBull design
- Preconditions: A forwarding middleware.
- Input: `tcpip-forward` and a `streamlocal` listen, passing and then refusing.
- Expected: Called once each. A refusal listens on nothing, fails the request, is recorded and leaves no `forwarding` event.

## TC-MWREQ-025 Agent and X11 forwarding

- Clause: GoldBull design
- Preconditions: A forwarding middleware and a request middleware.
- Input: An agent request and an X11 request, passing and then refusing.
- Expected: Each is called exactly once per request. A refusal opens no endpoint, is recorded and leaves no `forwarding` event.

## TC-MWREQ-026 Account session endpoints

- Clause: GoldBull design
- Preconditions: Operating system accounts and a forwarding middleware that refuses.
- Input: Agent and X11 requests.
- Expected: Each is refused and recorded, and the account process is asked for no endpoint.

## TC-MWREQ-027 No forwarding middleware after a built-in refusal

- Clause: GoldBull design
- Preconditions: In turn: a key target restriction, a denying forwarding policy, a declined approval and a draining server for a listen.
- Input: The forwarding.
- Expected: The middleware is not called.

## TC-MWREQ-028 An attach asks once

- Clause: GoldBull design
- Preconditions: A held session started with a forced command, and a resume and a request middleware.
- Input: Attach.
- Expected: Each is called once, after the built-in judgements, with the held session.

## TC-MWREQ-029 A refused attach keeps the session

- Clause: GoldBull design
- Preconditions: A resume middleware that refuses, then one that throws, then one that hangs.
- Input: Attach each time, then attach without the refusal.
- Expected: Each attach is refused, with a Denied event and `session-attach-refused`; the session stays held and the last attach succeeds.

## TC-MWREQ-030 The default time limit

- Clause: GoldBull design
- Preconditions: Default options and a middleware that never returns.
- Input: `exec`; advance the clock by 30 seconds.
- Expected: The request is refused and recorded, and the middleware's token is cancelled.

## TC-MWREQ-031 A configured time limit

- Clause: GoldBull design
- Preconditions: A limit of 5 seconds in the server options and a middleware that never returns.
- Input: A channel open; advance the clock by 5 seconds.
- Expected: The open is refused and its place among the connection's channels is free.

## TC-MWREQ-032 A held global request and keepalives

- Clause: RFC 4254 section 4; GoldBull design
- Preconditions: A middleware that hangs on a consumer global request.
- Input: That request, then a keepalive request; advance the clock past the time limit.
- Expected: The first is answered with a failure and then the keepalive is answered, in that order.

## TC-MWREQ-033 A waiting middleware is not idle

- Clause: GoldBull design
- Preconditions: A connection idle timeout shorter than the middleware time limit and a middleware that waits.
- Input: Open a session, advance past the idle timeout, then let it pass.
- Expected: The connection stays and the channel opens.

## TC-MWREQ-034 Terminate cancels a waiting middleware

- Clause: GoldBull design
- Preconditions: A middleware that waits on its token.
- Input: Terminate the connection through the administration.
- Expected: The token is cancelled, the connection ends and nothing is started.

## TC-MWREQ-035 No command text in a refusal

- Clause: GoldBull design
- Preconditions: A command redactor and a refusing command middleware.
- Input: `exec` with a secret in the command line.
- Expected: No audit event and no log line holds the secret.

## TC-MWREQ-036 Separated mode runs middleware in the monitor

- Clause: GoldBull design
- Preconditions: A server with a network process and middleware registered by factory that notes which side built and called it.
- Input: A login, a session, `exec`, a consumer request, global request and subsystem, a forwarding connect and listen, and an attach.
- Expected: Only the monitor builds and calls it, once per request, and the audit events are those of one process.

## TC-MWREQ-037 A refusal in separated mode

- Clause: GoldBull design
- Preconditions: A server with a network process and a refusing middleware.
- Input: The requests of TC-MWREQ-036.
- Expected: Each is refused and recorded once, and no handler in the network process is called.

## TC-MWREQ-038 Accounts mode

- Clause: GoldBull design
- Preconditions: A server with operating system accounts.
- Input: `exec`, a forwarding connect and listen, an agent request and an X11 request, passing and then refusing.
- Expected: The middleware is called once per request and a refusal is recorded once.

## TC-MWREQ-039 A reload that drops middleware

- Clause: GoldBull design
- Preconditions: A running server with middleware `a` and `b`.
- Input: Reload with `a` only.
- Expected: The reload succeeds and one warning names `b`. New connections run `a` only.

## TC-MWREQ-040 A reload that keeps middleware

- Clause: GoldBull design
- Preconditions: A running server with middleware `a`, and an open connection.
- Input: Reload with `a` and `b`, then send requests on the old and on a new connection.
- Expected: No warning. The old connection runs `a` only, the new one both.
