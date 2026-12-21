# Test cases: limits

Each limit is checked below, at and above its bound. Clause ids come from the digest pages
[transport](../spec/transport.md) (TRN), [authentication](../spec/authentication.md) (AUT),
[connection](../spec/connection.md) (CON) and [operations](../spec/operations.md) (OPS). Unless a case says otherwise,
the peer is a test double, clocks are fake and limits are the defaults. A "disconnect with X" expects
SSH_MSG_DISCONNECT with reason X. Where the digest names no reason code, the case states the one chosen.

The line count and line length caps before the identification are in
[the transport cases](transport-00001.md), and the limits on a re-exchange are in
[the rekey cases](rekey-00001.md). Address based rate limits and lockout belong to the server defence cases.

## TC-LIMITS-001 Largest accepted packet

- Clause: TRN-29 (RFC 4253 section 6.1); TRN-G5 (RFC 4253 section 6.1); TRN-G29 (RFC 4253 section 6.1); TRN-G6 (RFC
  4253 section 6)
- Preconditions: The default maximum of 256 KiB, counting the whole packet from the length field through the MAC.
  The length is clear, before keys are on, except in the last run.
- Input: Packets of 262136, 262144 and 262152 bytes with no MAC, then a packet one block over the maximum under
  AES-CTR with `hmac-sha2-256`.
- Expected: The first two are accepted. The third gives a disconnect with PROTOCOL_ERROR before its body is read.
  The encrypted one gives MAC_ERROR.

## TC-LIMITS-002 Length field of all ones

- Clause: TRN-29 (RFC 4253 section 6.1); TRN-G5 (RFC 4253 section 6.1); TRN-G29 (RFC 4253 section 6.1); TRN-G6 (RFC
  4253 section 6)
- Preconditions: Default settings, before keys are on and again under AES-CTR, where the length is encrypted.
- Input: A `packet_length` of `0xffffffff` and of `0x7ffffff0`, with no body.
- Expected: A disconnect with PROTOCOL_ERROR before keys are on and with MAC_ERROR under AES-CTR, with no allocation
  of that size and no integer overflow.

## TC-LIMITS-003 Lowest configurable maximum

- Clause: TRN-28 (RFC 4253 section 6.1); TRN-G5 (RFC 4253 section 6.1); GoldBull design: the refusal at
  configuration
- Preconditions: A caller sets the packet maximum.
- Input: 34999 and 35000.
- Expected: 34999 is refused at configuration; 35000 is accepted and a 35000 byte packet passes.

## TC-LIMITS-004 Raised packet maximum

- Clause: TRN-G5 (RFC 4253 section 6.1); TRN-G29 (RFC 4253 section 6.1)
- Preconditions: A maximum of 1 MiB, before keys are on.
- Input: Packets of 512 KiB, of 1 MiB and of 1 MiB plus 8 bytes.
- Expected: The first two are accepted. The third gets a disconnect with PROTOCOL_ERROR.

## TC-LIMITS-005 Uncompressed payload

- Clause: TRN-28 (RFC 4253 section 6.1)
- Preconditions: Default settings.
- Input: Payloads of 32767, 32768 and 32769 bytes.
- Expected: All three are accepted, since 32768 is a floor on what is accepted, not a ceiling.

## TC-LIMITS-006 Decompressed size

- Clause: TRN-G8 (RFC 4253 section 6.2); TRN-G5 (RFC 4253 section 6.1)
- Preconditions: Compression on with the default maximum.
- Input: Compressed packets that inflate to the maximum, one byte less and one byte more.
- Expected: The first two are delivered. The third stops inflating at the limit and gives COMPRESSION_ERROR.

## TC-LIMITS-007 Ignore and debug traffic before authentication

- Clause: TRN-G19 (RFC 4253 sections 11.2 and 11.3); TRN-G33 (RFC 4253 sections 11.2 and 11.3); TRN-79 (RFC 4253
  section 11.2); TRN-116 (draft-ietf-sshm-strict-kex-03 section 3.2); GoldBull design: the count is configurable
- Preconditions: The first key exchange is done, the user is not authenticated and the count is the default of 16.
- Input: 15, 16 and 17 IGNORE and DEBUG messages, mixed.
- Expected: 16 are accepted. The 17th gives a disconnect with PROTOCOL_ERROR.

## TC-LIMITS-008 Ignore and debug count toward rekeying

- Clause: TRN-G19 (RFC 4253 sections 11.2 and 11.3)
- Preconditions: An authenticated connection with a small byte limit.
- Input: IGNORE packets only.
- Expected: Their bytes count and a rekey starts at the limit.

## TC-LIMITS-009 Unauthenticated connections

- Clause: TRN-90 (RFC 4251 section 9.3.5); OPS-42 (GoldBull design); TRN-G34 (RFC 4251 section 9.3.5)
- Preconditions: A server with the cap of unauthenticated connections set to 3.
- Input: Two, three and four connections that never authenticate.
- Expected: All of two and all of three connections are accepted. Of four, three are accepted and the fourth gets a
  disconnect with TOO_MANY_CONNECTIONS before any key exchange work; a slot frees when one of the three
  authenticates or ends.

## TC-LIMITS-010 Authentication time limit

- Clause: AUT-4 (RFC 4252 section 4); AUT-G16 (RFC 4252 section 4)
- Preconditions: The default of 10 minutes.
- Input: An authentication that succeeds at 9:59; a client still unauthenticated at 10:00.
- Expected: The first stays connected. The second is disconnected with BY_APPLICATION.

## TC-LIMITS-011 Failed authentication attempts

- Clause: AUT-5 (RFC 4252 section 4); AUT-G16 (RFC 4252 section 4)
- Preconditions: The default of 20 failed attempts.
- Input: 19 failed attempts, then a 20th, then one more request.
- Expected: After 19 the connection is open. The 20th is followed by a disconnect with
  NO_MORE_AUTH_METHODS_AVAILABLE, and the next request is not processed.

## TC-LIMITS-012 Public key queries

- Clause: AUT-81 (AUT-G4, RFC 4252 section 4); AUT-G16 (RFC 4252 section 4); AUT-5 (RFC 4252 section 4)
- Preconditions: The defaults of 20 queries and 20 failed attempts.
- Input: Run 1: 19 queries with no signature for authorized keys, then a 20th and one more. Run 2, on a new
  connection with the query limit raised to 30: 19 queries for unknown keys, then a 20th and one more.
- Expected: Run 1: after 19 the connection is open; the 20th is answered with PK_OK and the query limit ends the
  connection, with no failed attempt counted. Run 2: each query gets FAILURE and counts as a failed attempt; after
  the 20th the attempt limit ends the connection. Both disconnect with NO_MORE_AUTH_METHODS_AVAILABLE and do not
  process the 21st request.

## TC-LIMITS-013 Open channels

- Clause: CON-50 (RFC 4254 section 5.1, CON-G5); OPS-46 (GoldBull design)
- Preconditions: An authenticated connection with the default of 100 channels.
- Input: 99, 100 and 101 channel opens.
- Expected: 100 are confirmed. The 101st gets OPEN_FAILURE with RESOURCE_SHORTAGE and the connection stays.

## TC-LIMITS-014 A closed channel frees a slot

- Clause: CON-50 (RFC 4254 section 5.1); CON-16 (RFC 4254 section 5.3)
- Preconditions: 100 channels open.
- Input: Close one, then open one.
- Expected: The new open is confirmed once CLOSE has gone both ways, and not before.

## TC-LIMITS-015 Pending channel opens

- Clause: OPS-46 (GoldBull design)
- Preconditions: A server whose channel handler does not answer yet.
- Input: 15, 16 and 17 channel opens at once.
- Expected: 16 wait. The 17th gets OPEN_FAILURE with RESOURCE_SHORTAGE.

## TC-LIMITS-016 Pending global requests

- Clause: OPS-46 (GoldBull design); CON-3 (RFC 4254 section 4); OPS-G10 (OPS-46)
- Preconditions: A handler that does not finish.
- Input: 63, 64 and 65 global requests without waiting for replies.
- Expected: 64 are held and answered in order. The 65th gives a disconnect with PROTOCOL_ERROR; it cannot be refused
  alone, because replies keep request order and it would have to be queued.

## TC-LIMITS-017 Buffered data

- Clause: OPS-46 (GoldBull design); CON-11 (RFC 4254 section 5.2)
- Preconditions: A consumer that does not read, with 16 MiB of buffering per connection, across several channels.
- Input: The peer sends as fast as the windows allow, then one packet beyond the window of a channel.
- Expected: At no point do the unconsumed bytes and the unused window grants add up to more than 16 MiB. The extra
  packet gives a disconnect with PROTOCOL_ERROR and is not delivered.

## TC-LIMITS-018 Handshake memory

- Clause: OPS-46 (GoldBull design); TRN-G13 (RFC 4253 sections 7.1 and 9); OPS-G10 (OPS-46)
- Preconditions: The default of 1 MiB before authentication.
- Input: On one connection, a KEXINIT of 256 KiB and plugged-in exchange messages of 512 KiB in all; on another,
  exchange messages that add up to more than 1 MiB.
- Expected: The first completes the exchange. The second gives a disconnect with KEY_EXCHANGE_FAILED before more
  than 1 MiB is buffered.

## TC-LIMITS-019 Limits are configurable

- Clause: OPS-46 (GoldBull design); GoldBull design: the refusal at configuration
- Preconditions: Each limit of TC-LIMITS-013 to TC-LIMITS-018 set to a smaller and to a larger number.
- Input: The same probes against the new bounds, and the settings 0 and -1.
- Expected: Each limit moves with its setting, and 0 and -1 are refused at configuration.

## TC-LIMITS-020 Limits are per connection

- Clause: OPS-46 (GoldBull design)
- Preconditions: Two connections to one server.
- Input: One fills its channel, request and buffer budgets.
- Expected: The other is not affected.

## TC-LIMITS-021 First handshake timeout

- Clause: TRN-G37 (RFC 4253 section 7)
- Preconditions: A client and a server, each with the default of 30 seconds and a fake clock.
- Input: A peer that stalls after the connection opens, after the identification and after KEXINIT; handshakes that
  finish at 29 seconds, and one still unfinished at 30 seconds.
- Expected: A handshake that finishes in time stays connected. At 30 seconds an unfinished one ends: before the
  identification exchange is complete the stream is only closed, after it the peer gets a disconnect with
  KEY_EXCHANGE_FAILED. A configured timeout moves the bound.

## TC-LIMITS-022 Re-exchanges started by the peer

- Clause: TRN-G42 (RFC 4253 section 9); GoldBull design: the numbers and the reason code
- Preconditions: The default of 10 peer-started re-exchanges in any 60 seconds that are back to back, meaning less
  than 1 MiB of data since the previous exchange, and a fake clock.
- Input: With the default, 9, 10 and 11 such re-exchanges within 60 seconds; 20 spread so that no 60 seconds hold
  more than 10; 20 with 2 MiB of data before each; and our own rekeys mixed in. Then a limit of 3 with 3 and 4 of
  them, and a limit of 100 with 100 and 101.
- Expected: Up to the limit they complete and the next KEXINIT gives a disconnect with KEY_EXCHANGE_FAILED: the
  11th, the 4th and the 101st. Spaced ones, ones after enough data and our own are not counted.
