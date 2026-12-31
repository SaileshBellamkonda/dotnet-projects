# Test cases: order of server checks and audit events

These cases pin what the server does with no middleware registered: which check refuses first, which later checks are then not asked, and which audit events a request leaves, in which order. "GoldBull design" marks behaviour of our own. Unless a case says otherwise, an authorization policy, a forwarding policy, an approver and an audit sink that record every call, a command handler and a shell handler are registered, the policies allow, the user `alice` is authenticated and time is controlled. "Denied event" means a `policy-decision` event with the outcome Denied.

## TC-MWPIN-001 Draining refuses a new session first

- Clause: GoldBull design
- Preconditions: A draining server, and a policy that holds every channel open for approval.
- Input: Open a session channel.
- Expected: The open is refused as administratively prohibited. Neither the policy nor the approver is asked, and no event is recorded.

## TC-MWPIN-002 Draining makes an attach unavailable

- Clause: GoldBull design
- Preconditions: A held session, a server with a network process, and the connection that attaches draining. A server in one process refuses the resume channel itself, as administratively prohibited.
- Input: Attach to the session.
- Expected: The attach is refused as to be tried later and the session stays held. The policy is not asked and no `policy-decision` event is recorded.

## TC-MWPIN-003 Draining leaves open sessions and new connects alone

- Clause: GoldBull design
- Preconditions: A session channel and a local forwarding open before the drain starts.
- Input: `exec` on the open session and a new `direct-tcpip` channel.
- Expected: The command runs and the channel is carried.

## TC-MWPIN-004 Key restriction before policy and approval

- Clause: GoldBull design
- Preconditions: A key whose attributes do not allow commands, and a policy that holds commands for approval.
- Input: `exec date`.
- Expected: The request fails with one Denied event of the action `exec`. Neither the policy nor the approver is asked about the command.

## TC-MWPIN-005 A limiting key and a consumer session handler

- Clause: GoldBull design
- Preconditions: A consumer handler registered for `session` channels and a key that limits what a session can do.
- Input: Open a session channel.
- Expected: The open is refused with one Denied event of the action `channel-open`. The policy is not asked and the handler is not called.

## TC-MWPIN-006 A forced command and a consumer request handler

- Clause: GoldBull design
- Preconditions: A consumer handler for `exec` and a key that sets a command.
- Input: `exec date`.
- Expected: The request fails with one Denied event. The policy is not asked and the handler is not called.

## TC-MWPIN-007 An unknown request is not judged

- Clause: GoldBull design
- Preconditions: An open session.
- Input: A channel request and a global request whose names nothing handles.
- Expected: Each gets a failure. The policy is not asked and no event is recorded.

## TC-MWPIN-008 Approval only after every policy

- Clause: GoldBull design
- Preconditions: One policy that holds commands and a second, registered after it, that denies them.
- Input: `exec date`.
- Expected: The request fails with a Denied event and the approver is not asked.

## TC-MWPIN-009 A refused approval is recorded before the denial

- Clause: GoldBull design
- Preconditions: A policy that holds commands and an approver that declines.
- Input: `exec date`.
- Expected: A `policy-decision` event of the action `approval` with the outcome Denied, then a Denied event of the action `exec`. No `command` event.

## TC-MWPIN-010 A policy that fails or answers nonsense

- Clause: GoldBull design
- Preconditions: A policy that throws, then one that returns an undefined decision.
- Input: `exec date`.
- Expected: Each time the request fails with a Denied event and nothing starts.

## TC-MWPIN-011 A login the policy refuses

- Clause: GoldBull design
- Preconditions: Operating system accounts with an account policy that records calls, and an authorization policy that denies the login.
- Input: Log in with a valid password.
- Expected: A Denied event of the action `login`, then an `authentication` event with the outcome Failure; the client gets a failure. The account policy is not asked and no account session is opened.

## TC-MWPIN-012 An allowed login

- Clause: GoldBull design
- Preconditions: A valid password.
- Input: Log in.
- Expected: An `authentication` event with the outcome Success is recorded before the client receives success, and there is no `policy-decision` event.

## TC-MWPIN-013 An address list refuses before the address policy

- Clause: GoldBull design
- Preconditions: An address list that does not admit the client and an address policy that records calls.
- Input: Connect.
- Expected: The policy is not asked. One `connection` event with the outcome Denied is recorded and no `disconnect` event.

## TC-MWPIN-014 Events of a command session

- Clause: GoldBull design
- Preconditions: A command handler.
- Input: Connect, log in, open a session, `exec date`, disconnect.
- Expected: `connection`, `key-exchange`, `authentication`, `channel`, `command` and `disconnect` in that order, with no `policy-decision` event.

## TC-MWPIN-015 A denied session open

- Clause: GoldBull design
- Preconditions: A policy that denies session channels.
- Input: Open a session channel.
- Expected: The open is refused as administratively prohibited, with a Denied event of the action `channel-open` and the target `session`, and no `channel` event.

## TC-MWPIN-016 Requests of a session that leave a decision event

- Clause: GoldBull design
- Preconditions: A shell handler.
- Input: `env`, `pty-req`, `shell`, `window-change`, `signal` and `break`.
- Expected: Each of them except `shell` leaves a `policy-decision` event with the outcome Success and its name as the action; `shell` leaves a `command` event of the action `shell` and none of the former.

## TC-MWPIN-017 Allowed and then refused by a local limit

- Clause: GoldBull design
- Preconditions: A shell handler and the default length limit of an environment value.
- Input: An `env` request with a value longer than the limit.
- Expected: A `policy-decision` event with the outcome Success, then the request fails.

## TC-MWPIN-018 A forced command is judged twice

- Clause: GoldBull design
- Preconditions: A key that sets the command `backup`, and a policy that records calls.
- Input: `exec date`, and on another session `shell`.
- Expected: Each time the policy is asked about what was requested and then about `backup`. A `command` event of the action `forced` and the target `backup` follows, with no `policy-decision` event for `exec`.

## TC-MWPIN-019 A forced command the policy denies

- Clause: GoldBull design
- Preconditions: A key that sets `backup` and a policy that allows `date` and denies `backup`.
- Input: `exec date`.
- Expected: The request fails with a Denied event whose target is `backup`, and no `command` event.

## TC-MWPIN-020 A recorder that refuses

- Clause: GoldBull design
- Preconditions: A session recorder that throws when a recording starts.
- Input: `exec date`.
- Expected: A `command` event is recorded, the request fails and the command handler is not called.

## TC-MWPIN-021 An unrecordable event refuses

- Clause: GoldBull design
- Preconditions: An audit sink that rejects one event type: the `policy-decision` of an allowed `env` request, then `command`.
- Input: `env`, then `exec date`.
- Expected: The request whose event is rejected fails and nothing is changed or started.

## TC-MWPIN-022 A consumer command handler

- Clause: GoldBull design
- Preconditions: A consumer handler for `exec`.
- Input: `exec date`.
- Expected: A `command` event is recorded before the handler is called, with no `policy-decision` event.

## TC-MWPIN-023 A consumer channel type and request

- Clause: GoldBull design
- Preconditions: A consumer channel handler and a consumer request handler on it.
- Input: Open the channel and send the request.
- Expected: The open leaves a `channel` event and no `policy-decision` event; the request leaves a `policy-decision` event with the outcome Success before the handler is called.

## TC-MWPIN-024 A consumer global request

- Clause: GoldBull design
- Preconditions: A consumer global request handler.
- Input: The request once with the policy allowing and once denying.
- Expected: The first leaves a `policy-decision` event with the outcome Success and reaches the handler; the second leaves a Denied event, gets a failure and does not.

## TC-MWPIN-025 A subsystem

- Clause: GoldBull design
- Preconditions: A consumer subsystem.
- Input: The subsystem request once allowed and once denied.
- Expected: Allowed: a `subsystem` event and no `policy-decision` event. Denied: a Denied event of the action `subsystem` with the subsystem name, and the subsystem does not run.

## TC-MWPIN-026 A forwarding target the key does not allow

- Clause: GoldBull design
- Preconditions: A key limited to one forwarding target, and a name resolver that records calls.
- Input: `direct-tcpip` to another host name.
- Expected: A Denied event of the action `forward-connect`. The name is not resolved and no forwarding policy is asked.

## TC-MWPIN-027 An allowed forwarding connect

- Clause: GoldBull design
- Preconditions: An allowing forwarding policy.
- Input: A `direct-tcpip` channel.
- Expected: The authorization policy is not asked. A `forwarding` event of the action `connect` is recorded after the target was reached and before the `channel` event.

## TC-MWPIN-028 A denied forwarding connect and listen

- Clause: GoldBull design
- Preconditions: A forwarding policy that denies.
- Input: `direct-tcpip` and `tcpip-forward`.
- Expected: Denied events of the actions `forward-connect` and `forward-listen`. Nothing is dialled or listened on, no `forwarding` or `channel` event is recorded, and the authorization policy is not asked.

## TC-MWPIN-029 An allowed listen is recorded first

- Clause: GoldBull design
- Preconditions: An allowing forwarding policy and a listener factory that records when it is called.
- Input: `tcpip-forward`.
- Expected: A `forwarding` event of the action `listen` is recorded before the factory is called.

## TC-MWPIN-030 An unrecordable forwarding

- Clause: GoldBull design
- Preconditions: An audit sink that rejects `forwarding` events.
- Input: `direct-tcpip` and `tcpip-forward`.
- Expected: Both are refused; the dialled connection is closed and nothing listens.

## TC-MWPIN-031 Judgements of an attach

- Clause: GoldBull design
- Preconditions: A held session started with `exec` by a login whose key sets a command.
- Input: Attach.
- Expected: The policy is asked about the channel open, the original command and the forced command, in that order. No `policy-decision` event is recorded; `channel` and then `session-attached` follow.

## TC-MWPIN-032 A refused attach

- Clause: GoldBull design
- Preconditions: A held session, and a policy that by the time of the attach denies its original command.
- Input: Attach.
- Expected: A Denied event and then `session-attach-refused`. The held session ends, and no judgement follows the denied one.

## TC-MWPIN-033 An attach that is not approved

- Clause: GoldBull design
- Preconditions: A held session, a policy that holds its command and an approver that declines.
- Input: Attach.
- Expected: The attach is refused, a Denied event and `session-attach-refused` are recorded, and the session stays held.

## TC-MWPIN-034 Separated mode gives the same events

- Clause: GoldBull design
- Preconditions: The same server in one process and with a network process.
- Input: A session with `exec`, a denied `exec`, a consumer global request, a consumer subsystem, a `direct-tcpip` channel, a `tcpip-forward` and an attach.
- Expected: Both record the same `policy-decision`, `channel`, `command`, `subsystem`, `forwarding` and session events in the same order, and ask each policy the same number of times.

## TC-MWPIN-035 Separated mode judges an address once

- Clause: GoldBull design
- Preconditions: A server with a network process and an address policy that records calls.
- Input: Connect.
- Expected: The address policy is asked once, and one `connection` event is recorded.
