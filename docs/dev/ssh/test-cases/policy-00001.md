# Test cases: access policy and approval

Clause ids are requirements of [the operations requirements](../spec/operations.md) (OPS) and
[the authentication requirements](../spec/authentication.md) (AUT). Unless a case says otherwise, the policy package
is added with the rules the case states, the user `alice` is authenticated, an audit sink records events and time is
controlled. "Denied" means the request gets the protocol failure reply and nothing is started, opened or changed.

## TC-POLICY-001 Nothing allowed by no rule

- Clause: OPS-34 (NISTIR 7966 section 5.1.1); OPS-77 (GoldBull design); OPS-1 (NIST SP 800-92 section 4.2)
- Preconditions: The policy package with no rule.
- Input: A shell, `exec`, the SFTP subsystem, `direct-tcpip`, `tcpip-forward` and a file open.
- Expected: Each is denied and audited.

## TC-POLICY-002 Deny wins

- Clause: OPS-77 (GoldBull design)
- Preconditions: An allow rule for all commands and a deny rule for `reboot`.
- Input: `exec reboot` and `exec date`.
- Expected: The first is denied and the second runs.

## TC-POLICY-003 Every decision point

- Clause: OPS-34 (NISTIR 7966 section 5.1.1)
- Preconditions: A recording policy double.
- Input: Log in, then ask for a shell, a command, a subsystem, a forwarding target, a bind address and a file path.
- Expected: The double is asked once for each of those, with the user and the value asked for.

## TC-POLICY-004 Decision cannot be read from the peer

- Clause: AUT-19 (RFC 4251 section 9.4.3)
- Preconditions: A policy that denies `exec`.
- Input: A client that sends `exec` with `want reply` false and then data on the channel.
- Expected: No command starts and the data is discarded.

## TC-POLICY-005 Exact command string

- Clause: OPS-78 (GoldBull design)
- Preconditions: A rule allows the command `ls /srv`.
- Input: `ls /srv; rm -rf /`, `ls  /srv`, `LS /srv` and `ls /srv` followed by a newline.
- Expected: All four are denied; only the exact string `ls /srv` is allowed.

## TC-POLICY-006 Forced command

- Clause: OPS-35 (NISTIR 7966 section 5.1.2); RFC 4819 section 4.1 (`command-override`)
- Preconditions: The key of `alice` is limited to the command `backup`.
- Input: `exec rm -rf /`, then a `shell`.
- Expected: Both succeed and run `backup` in place of what was asked; neither `rm -rf /` nor a shell starts.

## TC-POLICY-007 Key limited to source addresses

- Clause: OPS-35 (NISTIR 7966 section 5.1.2)
- Preconditions: A key limited to `192.0.2.0/24`.
- Input: Log in with it from `192.0.2.5` and from `198.51.100.5`.
- Expected: The first succeeds; the second gets USERAUTH_FAILURE.

## TC-POLICY-008 Administrator login is off

- Clause: OPS-36 (NISTIR 7966 section 5.1.1)
- Preconditions: Default settings.
- Input: Valid credentials for `root` on linux-x64 and for a member of Administrators on win-x64.
- Expected: Each gets USERAUTH_FAILURE.

## TC-POLICY-009 Forwarding is off

- Clause: OPS-36 (NISTIR 7966 section 5.1.1)
- Preconditions: Default settings.
- Input: `direct-tcpip`, `tcpip-forward`, `x11-req` and `agent-req`.
- Expected: Each is denied.

## TC-POLICY-010 Forwarding target by name

- Clause: OPS-79 (GoldBull design)
- Preconditions: A rule denies `127.0.0.0/8` and `::1` and allows everything else.
- Input: `direct-tcpip` to `localhost`, to `2130706433` and to a test name that resolves to `127.0.0.1`.
- Expected: Each gets CHANNEL_OPEN_FAILURE with ADMINISTRATIVELY_PROHIBITED and no connection is made.

## TC-POLICY-011 Name that resolves differently the second time

- Clause: OPS-79 (GoldBull design)
- Preconditions: A resolver double that answers an allowed address first and `127.0.0.1` on a second call.
- Input: `direct-tcpip` to that name.
- Expected: The connection goes to the allowed address that was checked; the name is not resolved again.

## TC-POLICY-012 Mapped address

- Clause: OPS-79 (GoldBull design); OPS-81 (GoldBull design)
- Preconditions: A rule denies `10.0.0.0/8`.
- Input: `direct-tcpip` to `::ffff:10.0.0.1`.
- Expected: CHANNEL_OPEN_FAILURE with ADMINISTRATIVELY_PROHIBITED.

## TC-POLICY-013 Bind address

- Clause: OPS-34 (NISTIR 7966 section 5.1.1); OPS-77 (GoldBull design)
- Preconditions: A rule allows `tcpip-forward` on loopback only.
- Input: `tcpip-forward` for `127.0.0.1`, for `0.0.0.0` and for an empty address.
- Expected: The first succeeds; the other two get REQUEST_FAILURE.

## TC-POLICY-014 Path traversal

- Clause: OPS-79 (GoldBull design)
- Preconditions: A rule allows reading under `/srv/data`.
- Input: Open `/srv/data/../etc/passwd`, `/srv/data/./../../etc/passwd` and `/srv/data-other/file` over SFTP.
- Expected: Each gets PERMISSION_DENIED.

## TC-POLICY-015 Link out of the allowed folder

- Clause: OPS-79 (GoldBull design)
- Preconditions: The rule of TC-POLICY-014 and a symbolic link under `/srv/data` that points to `/etc`.
- Input: Open `passwd` through the link.
- Expected: PERMISSION_DENIED.

## TC-POLICY-016 Windows path forms

- Clause: OPS-79 (GoldBull design)
- Preconditions: Windows. A rule denies `/secret`, a folder of the served tree.
- Input: Open a file in the folder by another letter case of the folder, with `\` separators, with a trailing dot and by
  a short 8.3 name.
- Expected: Each gets PERMISSION_DENIED.

## TC-POLICY-017 Keys outside the reach of the owner

- Clause: OPS-37 (NISTIR 7966 section 5.1.2)
- Preconditions: An authorized keys store in a place `alice` cannot write.
- Input: `alice` uploads a file with the name of that store into the home folder and reconnects with the new key.
- Expected: USERAUTH_FAILURE; only the configured store is read.

## TC-POLICY-018 Expired key

- Clause: OPS-38 (NISTIR 7966 sections 5.1.2 and 5.2)
- Preconditions: A key with an owner and an expiry, and a controlled clock.
- Input: Log in one second before and one second after the expiry.
- Expected: The first succeeds and the second gets USERAUTH_FAILURE.

## TC-POLICY-019 Last use

- Clause: OPS-38 (NISTIR 7966 sections 5.1.2 and 5.2)
- Preconditions: Two keys of `alice`.
- Input: A successful login with one and a query without signature with the other.
- Expected: Only the key that authenticated has a new last use time.

## TC-POLICY-020 Approval accepted

- Clause: OPS-39 (NISTIR 7966 section 5.2); OPS-80 (NISTIR 7966 section 5.2); OPS-1 (NIST SP 800-92 section 4.2)
- Preconditions: A rule holds `exec` for approval; an approver double.
- Input: `exec`, then the approver accepts after 10 seconds.
- Expected: No process starts before the acceptance; then it starts and the approval is audited.

## TC-POLICY-021 Approval refused or failing

- Clause: OPS-39 (NISTIR 7966 section 5.2)
- Preconditions: An approver that refuses, and one that throws.
- Input: A held `exec`.
- Expected: Each is denied.

## TC-POLICY-022 Approval time limit

- Clause: OPS-39 (NISTIR 7966 section 5.2); OPS-G13 (OPS-39, OPS-40)
- Preconditions: Default settings and an approver that never answers.
- Input: A held `exec`; move the clock 5 minutes.
- Expected: The request is denied and the approver call is cancelled; a later acceptance changes nothing.

## TC-POLICY-023 Self approval

- Clause: OPS-80 (NISTIR 7966 section 5.2)
- Preconditions: `alice` is also an approver.
- Input: `alice` asks for a held command and accepts it under the same identity.
- Expected: The acceptance is refused and the request stays held.

## TC-POLICY-024 Approval is bound and single use

- Clause: OPS-80 (NISTIR 7966 section 5.2)
- Preconditions: An approval given for `exec deploy` in one session.
- Input: Use it for `exec deploy --force`, for the same command in another session, and twice in the first session.
- Expected: Only the first use of `exec deploy` in its session is allowed; the others wait for a new approval.

## TC-POLICY-025 Session ends while waiting

- Clause: OPS-80 (NISTIR 7966 section 5.2); GoldBull design
- Preconditions: A held request.
- Input: The client disconnects, then the approver accepts.
- Expected: The approver call is cancelled and nothing starts.

## TC-POLICY-026 Idle limit

- Clause: OPS-40 (NISTIR 7966 section 5.1.1); OPS-G13 (OPS-39, OPS-40)
- Preconditions: An idle limit of 60 seconds for channels and sessions, and one server with no limit.
- Input: Leave a shell idle for 61 seconds on each.
- Expected: The first server ends the channel and then the session; the second keeps both.

## TC-POLICY-027 Activity resets the idle limit

- Clause: OPS-40 (NISTIR 7966 section 5.1.1); GoldBull design: keepalives are not activity
- Preconditions: An idle limit of 60 seconds.
- Input: Channel data every 50 seconds on one session; only keepalive requests on another.
- Expected: The first stays; the second ends after 60 seconds.

## TC-POLICY-028 Policy too slow

- Clause: OPS-34 (NISTIR 7966 section 5.1.1); GoldBull design
- Preconditions: A policy double that answers only when its token is cancelled.
- Input: A request, then close the connection.
- Expected: The call is cancelled with the connection and the request was never allowed.

## TC-POLICY-029 Login needs a grant

- Clause: OPS-34 (NISTIR 7966 section 5.1.1); OPS-77 (GoldBull design)
- Preconditions: The access policy alone, with no login rule or with a login rule.
- Input: A login, with rules that grant the user something, only deny, or grant another user.
- Expected: Without a login rule, only a user some allow or approval rule grants something may log in. With login
  rules, only a user they list may.
