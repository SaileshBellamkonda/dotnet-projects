# Test cases: drain, forwarding decisions, idle time, admission time and client records

"GoldBull design" marks behaviour of our own. Unless a case says otherwise, the user `alice` is authenticated, an audit sink records events and time is controlled. "Denied event" means a `policy-decision` event with the outcome Denied.

## TC-MWFIX-001 No new listen while draining

- Clause: GoldBull design
- Preconditions: A draining server whose forwarding policy allows and holds for approval.
- Input: `tcpip-forward` and `streamlocal-forward@openssh.com`.
- Expected: Each gets a failure and a Denied event of the action `forward-listen`. Nothing listens, and neither the policy nor the approver is asked.

## TC-MWFIX-002 No new listen while draining, separated mode

- Clause: GoldBull design
- Preconditions: A draining server with a network process.
- Input: `tcpip-forward`.
- Expected: A failure and one Denied event of the action `forward-listen`; nothing listens.

## TC-MWFIX-003 Existing listeners survive a drain

- Clause: GoldBull design
- Preconditions: A remote forwarding opened before the drain.
- Input: Connect to its listener, then cancel it.
- Expected: The connection is forwarded and the cancel succeeds.

## TC-MWFIX-004 Agent and X11 forwarding held for approval

- Clause: GoldBull design
- Preconditions: A forwarding policy that holds agent and X11 endpoints, and an approver that approves.
- Input: An agent forwarding request and an X11 forwarding request.
- Expected: The approver is asked once for each. Both succeed, each with one approval record and one `forwarding` event of the action `listen` with the outcome Success.

## TC-MWFIX-005 Agent and X11 approval declined

- Clause: GoldBull design
- Preconditions: As TC-MWFIX-004, with an approver that declines.
- Input: Both requests.
- Expected: Each fails with one approval record and one Denied event of the action `forward-listen`. No endpoint is opened and no `forwarding` event is recorded.

## TC-MWFIX-006 Agent and X11 denied by policy

- Clause: GoldBull design
- Preconditions: A forwarding policy that denies the endpoint, then one that throws.
- Input: An agent request and an X11 request.
- Expected: Each fails with exactly one Denied event of the action `forward-listen`, and no endpoint is opened.

## TC-MWFIX-007 Agent and X11 allowed

- Clause: GoldBull design
- Preconditions: An allowing forwarding policy.
- Input: Both requests.
- Expected: Each succeeds with exactly one `forwarding` event of the action `listen` with the outcome Success.

## TC-MWFIX-008 Agent and X11 endpoint that cannot be opened

- Clause: GoldBull design
- Preconditions: An allowing policy and a listener factory that fails with an I/O error.
- Input: Both requests.
- Expected: Each fails with exactly one `forwarding` event of the action `listen` with the outcome Failure, and none with Success.

## TC-MWFIX-009 Agent and X11 forwarding that cannot be recorded

- Clause: GoldBull design
- Preconditions: An allowing policy and an audit sink that rejects `forwarding` events.
- Input: Both requests.
- Expected: Each fails and no endpoint stays open.

## TC-MWFIX-010 Key restriction before the forwarding policies

- Clause: GoldBull design
- Preconditions: A key that allows neither agent nor X11 forwarding.
- Input: Both requests.
- Expected: Each fails with a Denied event; the forwarding policies and the approver are not asked.

## TC-MWFIX-011 A slow admission between carrier layers

- Clause: GoldBull design
- Preconditions: Two carrier layers, the client's address known after the first, and an address policy that answers only after the handshake timeout.
- Input: Connect, then let the policy allow.
- Expected: The second layer is set up, the connection is accepted and no layer failure is logged.

## TC-MWFIX-012 Layers stay bounded after a slow admission

- Clause: GoldBull design
- Preconditions: As TC-MWFIX-011, with a second layer that never completes.
- Input: Connect, let the policy allow, then advance the clock.
- Expected: The layers together get one handshake timeout, not counting the time of the policy; then the connection ends with a layer failure.

## TC-MWFIX-013 A held channel open is not idle

- Clause: GoldBull design
- Preconditions: A connection idle timeout shorter than the approval time limit, and a policy that holds session channels.
- Input: Open a session, advance the clock past the idle timeout, then approve.
- Expected: The connection stays and the channel opens.

## TC-MWFIX-014 A held channel request is not idle

- Clause: GoldBull design
- Preconditions: As TC-MWFIX-013, with a policy that holds commands.
- Input: `exec`, advance the clock past the idle timeout, then approve.
- Expected: The connection stays and the command starts.

## TC-MWFIX-015 A held listen with no channel is not idle

- Clause: GoldBull design
- Preconditions: A connection with no channel and a forwarding policy that holds the listen.
- Input: `tcpip-forward`, advance the clock past the idle timeout, then approve.
- Expected: The connection stays and the listen succeeds.

## TC-MWFIX-016 A held decision in separated mode is not idle

- Clause: GoldBull design
- Preconditions: A server with a network process, as TC-MWFIX-013.
- Input: Open a session, advance the clock past the idle timeout, then approve.
- Expected: The connection stays and the channel opens.

## TC-MWFIX-017 Idle time counts again after a refusal

- Clause: GoldBull design
- Preconditions: A held open on a connection with an idle timeout.
- Input: Decline the approval, then advance the clock by one idle timeout.
- Expected: The connection ends as idle.

## TC-MWFIX-018 An idle running subsystem still times out

- Clause: GoldBull design
- Preconditions: An approved subsystem that runs and sends nothing.
- Input: Advance the clock past the idle timeout.
- Expected: The connection ends as idle.

## TC-MWFIX-019 A direct forwarding request is recorded

- Clause: GoldBull design
- Preconditions: A client with an audit sink.
- Input: `tcpip-forward` and `streamlocal-forward@openssh.com` sent through `SendGlobalRequestAsync`.
- Expected: Each leaves the `forwarding` event of the action `listen`, with the same target, that `ForwardRemoteAsync` leaves for that binding.

## TC-MWFIX-020 An unrecordable direct request is not sent

- Clause: GoldBull design
- Preconditions: An audit sink that rejects `forwarding` events.
- Input: `tcpip-forward` through `SendGlobalRequestAsync`.
- Expected: The call fails and the server receives no request.

## TC-MWFIX-021 Other global requests are not recorded

- Clause: GoldBull design
- Preconditions: A client with keepalive and host key rotation on.
- Input: Let both send, send `cancel-tcpip-forward` and a consumer global request by hand, and call `ForwardRemoteAsync` once.
- Expected: The only `forwarding` event of the action `listen` is the one of `ForwardRemoteAsync`.

## TC-MWFIX-022 A refused request is no activity

- Clause: GoldBull design
- Preconditions: A connection with an idle timeout and a forwarding policy that holds the listen; once an approver that declines, once no approver. Also with a network process.
- Input: Wait part of the idle timeout, send `tcpip-forward`, then wait the rest of it.
- Expected: The request fails and the connection ends as idle.

## TC-MWFIX-023 Repeated refused requests end as idle

- Clause: GoldBull design
- Preconditions: A server with a network process, an idle timeout and a forwarding policy that denies the listen.
- Input: `tcpip-forward` again and again, each sent within the idle timeout of the one before.
- Expected: The connection ends as idle.

## TC-MWFIX-024 Overlapping pending decisions end at a bound

- Clause: GoldBull design
- Preconditions: A connection with an idle timeout, an approval timeout and a forwarding policy that holds the listen; once in one process, once with a network process.
- Input: `tcpip-forward` again and again, each sent while the one before is pending, with an approver that never answers.
- Expected: The connection ends as idle no later than the idle timeout plus one approval timeout after its last activity.

## TC-MWFIX-025 A file or service operation is held while the monitor decides

- Clause: GoldBull design
- Preconditions: A network process whose monitor has not answered.
- Input: Ask for a file operation, and for a request of a service.
- Expected: The idle limit is held from the question until the answer.
