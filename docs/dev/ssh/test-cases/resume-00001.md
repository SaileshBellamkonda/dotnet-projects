# Test cases: session resume

Clause ids are requirements of [the operations requirements](../spec/operations.md) (OPS). Resume is our own private
extension. The cases assume this threat model: the network attacker can cut, delay, record and replay traffic but
cannot break the encryption; an attacker may hold a stolen resume secret, their own valid account, or both; a server
or client may lie about offsets. Unless a case says otherwise, both sides enable resume, the session runs one shell
channel, the network is a transport double the test can cut and time is controlled.

## TC-RESUME-001 Off by default

- Clause: OPS-56 (RFC 4251 section 6, RFC 8308 section 2.5)
- Preconditions: Default settings.
- Input: Connect and read the extension messages.
- Expected: Neither side advertises the resume extension.

## TC-RESUME-002 Both sides must advertise

- Clause: OPS-56 (RFC 4251 section 6, RFC 8308 section 2.5)
- Preconditions: Resume on one side only, in both arrangements.
- Input: Connect and use the session.
- Expected: No resume message is sent and the session behaves as without the feature.

## TC-RESUME-003 Private names

- Clause: OPS-56 (RFC 4251 section 6, RFC 8308 section 2.5)
- Preconditions: Both sides enable resume.
- Input: Record every extension, request and message name the feature adds.
- Expected: Each name has the form `name@domain`.

## TC-RESUME-004 Resume after a network loss

- Clause: OPS-57 (GoldBull design); OPS-59 (GoldBull design)
- Preconditions: A program writes a numbered line every 100 milliseconds.
- Input: Cut the network for 10 seconds, then reconnect.
- Expected: After a new key exchange, host key check and authentication the same program is attached, and the client
  sees every line once.

## TC-RESUME-005 No attach before authentication

- Clause: OPS-57 (GoldBull design); AUT-18 of [the authentication requirements](../spec/authentication.md) (RFC 4252
  section 6)
- Preconditions: A held session.
- Input: A raw client sends the resume request with the right secret before it authenticates.
- Expected: The server disconnects with PROTOCOL_ERROR and the held session stays.

## TC-RESUME-006 Secret strength and location

- Clause: OPS-58 (GoldBull design)
- Preconditions: The test records all bytes on the wire and reads 1000 secrets.
- Input: Run sessions.
- Expected: Each secret is at least 256 bits, all differ, and none appears outside the encrypted stream.

## TC-RESUME-007 Stolen secret without credentials

- Clause: OPS-57 (GoldBull design); OPS-58 (GoldBull design)
- Preconditions: The attacker has the secret but no key of `alice`.
- Input: Connect and try to resume.
- Expected: Authentication fails and nothing is attached.

## TC-RESUME-008 Stolen secret with another account

- Clause: OPS-58 (GoldBull design); OPS-88 (GoldBull design)
- Preconditions: The attacker authenticates as `bob` and holds the secret of the session of `alice`.
- Input: Resume.
- Expected: The same refusal as for an unknown secret, and the session of `alice` stays held.

## TC-RESUME-009 Replayed secret

- Clause: OPS-58 (GoldBull design); OPS-88 (GoldBull design)
- Preconditions: A session resumed once with secret S.
- Input: Cut again and present S.
- Expected: Refused; the next secret of the first resume still works.

## TC-RESUME-010 Secret used on two connections at once

- Clause: OPS-58 (GoldBull design); OPS-88 (GoldBull design)
- Preconditions: One held session.
- Input: Two authenticated connections of the user send the resume request with the same secret together, each with its
  own next secret.
- Expected: Exactly one is attached and the other is refused.

## TC-RESUME-011 Refusals look alike

- Clause: OPS-88 (GoldBull design)
- Preconditions: An unknown, a used, an expired secret and another user's secret.
- Input: Present each.
- Expected: The replies are identical and each counts as a failed attempt.

## TC-RESUME-012 Guessing is limited

- Clause: OPS-88 (GoldBull design); OPS-43 (GoldBull design)
- Preconditions: Default lockout; the attacker has authenticated as `bob`.
- Input: 10 resume requests with random secrets from one address.
- Expected: The address is locked out.

## TC-RESUME-013 Another host key

- Clause: OPS-89 (GoldBull design)
- Preconditions: The server at the address now presents another host key that the store also trusts.
- Input: The client resumes.
- Expected: The client fails the resume and sends no secret.

## TC-RESUME-014 No loss and no duplication

- Clause: OPS-59 (GoldBull design)
- Preconditions: 8 MiB of random data each way; the cut happens at 100 random points over repeated runs.
- Input: Resume after each cut.
- Expected: The data received in each direction equals the data sent.

## TC-RESUME-015 Replay buffer too small

- Clause: OPS-59 (GoldBull design)
- Preconditions: The default of 1 MiB per channel and direction.
- Input: A peer that did not receive 1 MiB plus 1 byte of sent data asks to resume.
- Expected: The resume fails with a clear error, and the session and its program end.

## TC-RESUME-016 Offset that lies

- Clause: OPS-59 (GoldBull design); GoldBull design
- Preconditions: A held session.
- Input: A resume request with a receive offset greater than the bytes sent, and one with an offset older than the
  buffer.
- Expected: Each fails the resume and no byte outside the buffer is sent.

## TC-RESUME-017 Forwarding does not survive

- Clause: OPS-90 (GoldBull design)
- Preconditions: A session with a shell, a `direct-tcpip` channel and a remote listener.
- Input: Cut and resume.
- Expected: The shell resumes; the forwarding channel is closed, the listener is gone and both sides report it.

## TC-RESUME-018 Peer without support after a loss

- Clause: OPS-91 (GoldBull design)
- Preconditions: A resumable session; the server restarts without the feature.
- Input: The client reconnects.
- Expected: The client reports that resume is not available and starts no shell or command.

## TC-RESUME-019 Held session expires

- Clause: OPS-60 (GoldBull design); OPS-G17 (OPS-60)
- Preconditions: Default lifetime.
- Input: Cut, then try to resume after 4 minutes on one session and after 6 on another.
- Expected: The first resumes; the second is refused and its program has been ended.

## TC-RESUME-020 Held sessions count against limits

- Clause: OPS-60 (GoldBull design)
- Preconditions: A limit of 2 sessions per user, one active and one held.
- Input: A new session of the same user.
- Expected: It is refused while the held session exists.

## TC-RESUME-021 Administrator ends a held session

- Clause: OPS-60 (GoldBull design); OPS-47 (GoldBull design)
- Preconditions: A held session.
- Input: List sessions and end it, then resume.
- Expected: The list shows it as held, it can be ended and the resume is refused.

## TC-RESUME-022 Account removed while held

- Clause: OPS-57 (GoldBull design); GoldBull design: the policy is asked again
- Preconditions: A held session; the policy now denies `alice` a shell.
- Input: Resume.
- Expected: Refused and the held session ends.

## TC-RESUME-023 Orderly logout

- Clause: OPS-60 (GoldBull design); GoldBull design
- Preconditions: A resumable session.
- Input: The client disconnects with BY_APPLICATION.
- Expected: Nothing is held and the secret is refused afterwards.

## TC-RESUME-024 Memory of held sessions

- Clause: OPS-59 (GoldBull design); OPS-60 (GoldBull design)
- Preconditions: A limit of 2 held sessions per user; the default replay buffer of 1 MiB.
- Input: Cut three sessions of one user with full buffers.
- Expected: Two are held within their buffer limits and the third ends at once.

## TC-RESUME-025 The same authentication

- Clause: OPS-57 (GoldBull design); OPS-88 (GoldBull design)
- Preconditions: A held session started with a password, and one started with a key that carries options.
- Input: The same user presents the secret of the first after a public key login and after a keyboard-interactive login,
  and that of the second with the same key without the options.
- Expected: Each is refused as an unknown secret, and both sessions stay held.

## TC-RESUME-026 A session that still looks connected

- Clause: OPS-57 (GoldBull design)
- Preconditions: A connected resumable session.
- Input: Another connection of the same user attaches it.
- Expected: The old connection is dropped without a disconnect message and the output reaches the new one.

## TC-RESUME-027 A lost answer

- Clause: OPS-58 (GoldBull design)
- Preconditions: A held session.
- Input: An attach whose answer never arrives, then one that offers the last known secret and the unanswered next one.
- Expected: The second attaches, and the secrets of the first are then refused.

## TC-RESUME-028 Sizes and settings out of range

- Clause: OPS-59 (GoldBull design)
- Preconditions: Default settings.
- Input: A new session with a replay size under 32 KiB, one above the size of the server, and a server with a setting out
  of range.
- Expected: Both sessions are refused with RESOURCE_SHORTAGE, and the server does not start.

## TC-RESUME-029 Limits of the server

- Clause: OPS-60 (GoldBull design)
- Preconditions: A limit of 2 sessions on the server, one of `alice` and one of `bob`.
- Input: A third session.
- Expected: It is refused with RESOURCE_SHORTAGE.

## TC-RESUME-030 Ended on purpose

- Clause: OPS-60 (GoldBull design); GoldBull design
- Preconditions: A connected resumable session.
- Input: An administrator disconnects the connection.
- Expected: Nothing is held, the program ends and the secret is refused.

## TC-RESUME-031 The program ends while held

- Clause: OPS-59 (GoldBull design); GoldBull design
- Preconditions: A held session.
- Input: The program writes and ends, then the client resumes.
- Expected: The client reads all of the output and learns the exit status.

## TC-RESUME-032 Approval at an attach

- Clause: OPS-57 (GoldBull design)
- Preconditions: A held session; the policy now holds a shell for approval.
- Input: Attach while the approver refuses, then while it approves.
- Expected: The first is refused and the session stays held; the second attaches after a new approval.

## TC-RESUME-033 Audit

- Clause: OPS-60 (GoldBull design); GoldBull design
- Preconditions: A resumable session, with an audit sink that can be made to fail.
- Input: Hold, attach, refuse and expire a session; then make the attach event and the held event fail.
- Expected: Each step is written. An attach that cannot be written drops the new connection and the session is held again; a session whose
  hold cannot be written ends.

## TC-RESUME-034 A login that names no credential

- Clause: OPS-57 (GoldBull design)
- Preconditions: A user that logs in by keyboard-interactive only.
- Input: Start a shell, then lose the network.
- Expected: The server keeps no secret, the client reports that the session cannot be resumed, and the program ends.

## TC-RESUME-035 Nothing starts after an attach

- Clause: OPS-57 (GoldBull design)
- Preconditions: An attached session.
- Input: Requests for a shell, a command, a subsystem, one that a consumer serves on session channels, and a signal, on
  the attached channel.
- Expected: All but the signal are refused and no program starts.

## TC-RESUME-036 Window change and signal

- Clause: OPS-57 (GoldBull design); RFC 4254 sections 6.7 and 6.9
- Preconditions: A resumable session with a terminal.
- Input: Change the window size and send a signal, resume after a loss, then do both again.
- Expected: The program gets each, and after the attach the last size once more.

## TC-RESUME-037 Window change while disconnected

- Clause: OPS-59 (GoldBull design)
- Preconditions: A resumable session with a terminal whose connection is lost.
- Input: Change the window size twice, then resume.
- Expected: Both calls succeed, the program gets the last size only, and the session had not completed meanwhile.

## TC-RESUME-038 Signal while disconnected

- Clause: OPS-59 (GoldBull design)
- Preconditions: A resumable session whose connection is lost.
- Input: Send a signal, resume, then send another.
- Expected: The first fails with a disconnected error and never reaches the program; the second does.

## TC-RESUME-039 The server disconnects

- Clause: OPS-60 (GoldBull design); RFC 4253 section 11.1
- Preconditions: A connected session, resumable or not.
- Input: The server ends the connection with a disconnect message.
- Expected: The session completes with that message, without a resume. It cannot be resumed, a window change and a signal
  fail, and a resume is refused without connecting.

## TC-RESUME-040 A dropped connection says nothing

- Clause: OPS-60 (GoldBull design); RFC 4253 section 11.1
- Preconditions: A connected resumable session on a connection where something of the server disconnects the connection
  as soon as it ends.
- Input: Another connection takes the session over.
- Expected: The old connection ends as lost; no disconnect message reaches it.

## TC-RESUME-041 A lost transport holds a separated session

- Clause: OPS-60 (GoldBull design)
- Preconditions: A separated server with a session that can be resumed, served by the privileged process.
- Input: The network process reports a lost transport and ends.
- Expected: The session is held and its program runs on.

## TC-RESUME-042 Every other end ends a separated session

- Clause: OPS-60 (GoldBull design)
- Preconditions: A separated server with a session that can be resumed, served by the privileged process.
- Input: The network process crashes, says it disconnects, or breaks the protocol,
  also after it reported a loss.
- Expected: The program ends and nothing is held.

## TC-RESUME-043 The privileged process compares the logins

- Clause: OPS-60 (GoldBull design)
- Preconditions: A held session of a separated server, started with a password.
- Input: Another user, or the same user logged in with a key, offers its secret.
- Expected: The attach is refused as for an unknown secret, and the session stays held.

## TC-RESUME-044 A secret serves once on a separated server

- Clause: OPS-60 (GoldBull design)
- Preconditions: A held session of a separated server.
- Input: Two network processes attach with the same secret, one after the other.
- Expected: The first is attached; the second is refused.

## TC-RESUME-045 A takeover ends the old network process

- Clause: OPS-60 (GoldBull design)
- Preconditions: A connected session of a separated server.
- Input: Another network process of the same login attaches.
- Expected: The old network process is ended and the program runs on.
