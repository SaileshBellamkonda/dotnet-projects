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
