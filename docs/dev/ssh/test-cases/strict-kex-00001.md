# Test cases: strict key exchange

Clause ids are requirements and gaps of [the transport requirements](../spec/transport.md), section Strict key
exchange, from draft-ietf-sshm-strict-kex-03. The feature is experimental and on by default. Unless a case says
otherwise, the peer is a test double, both sides offer the standard names, and "end the connection" means disconnect
with PROTOCOL_ERROR.

## TC-STRICTKEX-001 Offered by default

- Clause: TRN-111 (draft-ietf-sshm-strict-kex-03 section 3.1); RFC 4253 section 7.1
- Preconditions: Default client and server.
- Input: The first KEXINIT of each.
- Expected: The client's `kex_algorithms` holds `kex-strict-c`, the server's `kex-strict-s`.

## TC-STRICTKEX-002 Pre-standard names offered

- Clause: TRN-112 (draft-ietf-sshm-strict-kex-03 section 3.1)
- Preconditions: Default client and server.
- Input: The first KEXINIT of each.
- Expected: Also `kex-strict-c-v00@openssh.com` and `kex-strict-s-v00@openssh.com` respectively.

## TC-STRICTKEX-003 Enabled on the standard pair

- Clause: TRN-113 (draft-ietf-sshm-strict-kex-03 section 3.1)
- Preconditions: Peer offers only the standard name.
- Input: A full exchange.
- Expected: Strict mode is on.

## TC-STRICTKEX-004 Enabled on the pre-standard pair

- Clause: TRN-113 (draft-ietf-sshm-strict-kex-03 section 3.1)
- Preconditions: Peer offers only the `-v00@openssh.com` name.
- Input: A full exchange.
- Expected: Strict mode is on.

## TC-STRICTKEX-005 Mixed pairs stay off

- Clause: TRN-114 (draft-ietf-sshm-strict-kex-03 section 3.1)
- Preconditions: One side offers only the standard name and the other only the pre-standard one, in both
  directions.
- Input: A full exchange.
- Expected: Strict mode is off, and the connection still works.

## TC-STRICTKEX-006 Wrong role name

- Clause: TRN-113 (draft-ietf-sshm-strict-kex-03 section 3.1)
- Preconditions: A server double offers `kex-strict-c` only.
- Input: A full exchange.
- Expected: Strict mode is off.

## TC-STRICTKEX-007 Markers are not methods

- Clause: TRN-111 (draft-ietf-sshm-strict-kex-03 section 3.1); TRN-G30 (RFC 4253 sections 7.1 and 11.1)
- Preconditions: Lists that share only strict markers.
- Input: KEXINIT.
- Expected: Negotiation fails with KEY_EXCHANGE_FAILED; no marker is chosen as a method.

## TC-STRICTKEX-008 Fixed for the connection

- Clause: TRN-115 (draft-ietf-sshm-strict-kex-03 section 3.1)
- Preconditions: Strict mode agreed in the first exchange.
- Input: A re-exchange whose KEXINIT omits the markers.
- Expected: Strict mode stays on.

## TC-STRICTKEX-009 Late offer is ignored

- Clause: TRN-115 (draft-ietf-sshm-strict-kex-03 section 3.1)
- Preconditions: No markers in the first exchange.
- Input: A re-exchange with the markers.
- Expected: Strict mode stays off and sequence numbers are not reset.

## TC-STRICTKEX-010 Ignore during the first exchange

- Clause: TRN-116 (draft-ietf-sshm-strict-kex-03 section 3.2); TRN-79 (RFC 4253 section 11.2);
  TRN-G22 (draft-ietf-sshm-strict-kex-03 section 3.2)
- Preconditions: Strict mode.
- Input: IGNORE after KEXINIT and before NEWKEYS.
- Expected: End the connection.

## TC-STRICTKEX-011 Debug and unimplemented during the first exchange

- Clause: TRN-116 (draft-ietf-sshm-strict-kex-03 section 3.2); TRN-80 (RFC 4253 section 11.3);
  TRN-G22 (draft-ietf-sshm-strict-kex-03 section 3.2)
- Preconditions: Strict mode.
- Input: DEBUG, and separately UNIMPLEMENTED, between KEXINIT and NEWKEYS.
- Expected: End the connection.

## TC-STRICTKEX-012 Other messages during the first exchange

- Clause: TRN-116 (draft-ietf-sshm-strict-kex-03 section 3.2)
- Preconditions: Strict mode.
- Input: SERVICE_REQUEST, EXT_INFO, a message numbered 192 and a channel message, one per run.
- Expected: End the connection, with no UNIMPLEMENTED reply.

## TC-STRICTKEX-013 Disconnect during the first exchange

- Clause: TRN-G22 (draft-ietf-sshm-strict-kex-03 section 3.2); TRN-78 (RFC 4253 section 11.1)
- Preconditions: Strict mode.
- Input: DISCONNECT from the peer.
- Expected: Honoured; the reason reaches the caller.

## TC-STRICTKEX-014 Injected message before KEXINIT

- Clause: TRN-117 (draft-ietf-sshm-strict-kex-03 section 3.2)
- Preconditions: Both offer strict mode.
- Input: IGNORE or DEBUG as the peer's first packet, then its KEXINIT.
- Expected: End the connection once the KEXINIT shows strict mode.

## TC-STRICTKEX-015 KEXINIT first

- Clause: TRN-117 (draft-ietf-sshm-strict-kex-03 section 3.2)
- Preconditions: Both offer strict mode.
- Input: KEXINIT as the first packet.
- Expected: The exchange proceeds.

## TC-STRICTKEX-016 Sequence wrap before the first exchange completes

- Clause: TRN-118 (draft-ietf-sshm-strict-kex-03 section 3.2)
- Preconditions: Strict mode, with the sequence counters set just under 2^32 by the test.
- Input: Exchange messages that would take a counter past the limit.
- Expected: End the connection before any counter wraps.

## TC-STRICTKEX-017 Repeated exchange message

- Clause: TRN-119 (draft-ietf-sshm-strict-kex-03 section 3.2)
- Preconditions: Strict mode with ECDH.
- Input: During one exchange, a second KEX_ECDH_INIT, a second reply, a second KEXINIT or a NEWKEYS sent twice in a
  row, one per run.
- Expected: End the connection.

## TC-STRICTKEX-018 Reordered or reversed messages

- Clause: TRN-116, TRN-119 (draft-ietf-sshm-strict-kex-03 section 3.2)
- Preconditions: Strict mode with ECDH.
- Input: NEWKEYS before the reply; a message 31 sent by the client; a message 30 sent by the server.
- Expected: End the connection.

## TC-STRICTKEX-019 Wrong guess is not counted

- Clause: TRN-G23 (draft-ietf-sshm-strict-kex-03 section 3.2, RFC 4253 section 7.1); TRN-119
  (draft-ietf-sshm-strict-kex-03 section 3.2)
- Preconditions: Strict mode, a wrong guess.
- Input: Run 1: the discarded packet, then the correct one. Run 2: the same followed by one more copy of the correct
  message.
- Expected: Run 1 completes, since the discarded packet is not counted. Run 2 ends the connection, because the
  method sends that message once.

## TC-STRICTKEX-020 Reason code

- Clause: TRN-G24 (draft-ietf-sshm-strict-kex-03 section 3.2)
- Preconditions: The violations of TC-STRICTKEX-010 to 012, 014, 016 to 019 and 021.
- Input: Each violation.
- Expected: DISCONNECT with PROTOCOL_ERROR.

## TC-STRICTKEX-021 Plugged-in method declares its messages

- Clause: TRN-116, TRN-119 (draft-ietf-sshm-strict-kex-03 section 3.2);
  TRN-G25 (draft-ietf-sshm-strict-kex-03 section 3.2)
- Preconditions: A consumer method that declares two round trips, their numbers, directions and counts.
- Input: Three runs, each the first exchange of a connection: the full declared flow; the flow with an undeclared
  number; the flow with one declared message sent once too often.
- Expected: The first completes. The other two end the connection.

## TC-STRICTKEX-022 Undeclared plugged-in method

- Clause: TRN-G25 (draft-ietf-sshm-strict-kex-03 section 3.2); GoldBull design: the refusal at start
- Preconditions: A consumer method with no message declaration.
- Input: Host start.
- Expected: The host stops at start.

## TC-STRICTKEX-023 Send sequence reset

- Clause: TRN-120 (draft-ietf-sshm-strict-kex-03 section 3.3); TRN-34 (RFC 4253 section 6.4)
- Preconditions: Strict mode, once with AES-CTR and HMAC and once with a plugged-in cipher that takes the sequence
  number.
- Input: The first packet after our NEWKEYS, after the first exchange and after a later one.
- Expected: The MAC is computed with sequence number 0, and the plugged-in cipher is given 0, each time. AES-GCM has
  its own invocation counter and shows nothing here.

## TC-STRICTKEX-024 Receive sequence reset

- Clause: TRN-121 (draft-ietf-sshm-strict-kex-03 section 3.3)
- Preconditions: Strict mode.
- Input: The peer's first packet after its NEWKEYS, after each exchange.
- Expected: Verified with 0. A packet authenticated with the old count fails the MAC check.

## TC-STRICTKEX-025 Unimplemented uses the reset numbering

- Clause: TRN-122 (draft-ietf-sshm-strict-kex-03 section 3.3)
- Preconditions: Strict mode after a rekey.
- Input: A message numbered 9, which is unknown, as the first and third packets after NEWKEYS.
- Expected: UNIMPLEMENTED carries 0 and 2.

## TC-STRICTKEX-026 Ignore is allowed after the first exchange

- Clause: TRN-116 (draft-ietf-sshm-strict-kex-03 section 3.2)
- Preconditions: Strict mode, a re-exchange in progress.
- Input: IGNORE and DEBUG from the peer.
- Expected: Accepted; the restriction applies to the first exchange only.
