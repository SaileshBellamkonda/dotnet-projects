# Test cases: connection protocol

Clause ids are requirements and gaps of [the connection requirements](../spec/connection.md). Unless a case says otherwise, both sides are authenticated and the peer is a test double that speaks the messages.

## TC-CONN-001 Global request with reply

- Clause: CON-1 (RFC 4254 section 4); CON-3 (RFC 4254 section 4)
- Preconditions: An authenticated connection.
- Input: A known global request with `want reply` true.
- Expected: REQUEST_SUCCESS with its response data.

## TC-CONN-002 Unknown global request

- Clause: CON-2 (RFC 4254 section 4)
- Preconditions: An authenticated connection.
- Input: An unknown name, once with and once without a reply wanted.
- Expected: REQUEST_FAILURE only when a reply was wanted; the connection stays up.

## TC-CONN-003 Replies keep request order

- Clause: CON-3 (RFC 4254 section 4)
- Preconditions: A handler that finishes the first request last.
- Input: Three requests with replies wanted.
- Expected: The replies arrive in request order.

## TC-CONN-004 Reply with nothing outstanding

- Clause: CON-G6 (RFC 4254 section 4)
- Preconditions: No request outstanding.
- Input: REQUEST_SUCCESS, and separately CHANNEL_SUCCESS.
- Expected: Protocol-error disconnect.

## TC-CONN-005 Reply timeout

- Clause: CON-G7 (RFC 4254 sections 4 and 5.4)
- Preconditions: A caller timeout and a peer that does not answer.
- Input: A global request with a reply wanted, then a second one.
- Expected: The first call times out; a late reply is matched to the first request and not to the second.

## TC-CONN-006 Open a channel

- Clause: CON-4 (RFC 4254 section 5)
- Preconditions: An authenticated connection.
- Input: Each side opens a channel.
- Expected: Confirmation with sender numbers; messages carry the recipient's number.

## TC-CONN-007 Channel numbers are independent

- Clause: CON-4 (RFC 4254 section 5)
- Preconditions: Both sides open several channels at once.
- Input: Data on each.
- Expected: No data reaches another channel.

## TC-CONN-008 Data before the window is granted

- Clause: CON-5 (RFC 4254 section 5)
- Preconditions: A channel open with initial window 0.
- Input: The local side writes data.
- Expected: Nothing is sent until WINDOW_ADJUST arrives; the writer waits.

## TC-CONN-009 Unsupported channel type

- Clause: CON-6 (RFC 4254 section 5.1); CON-7 (RFC 4254 section 5.1)
- Preconditions: A server without that type.
- Input: CHANNEL_OPEN of `made-up@example.com`.
- Expected: OPEN_FAILURE with reason 3; no state is kept.

## TC-CONN-010 Window reaches its maximum

- Clause: CON-8 (RFC 4254 section 5.2)
- Preconditions: An open `session` channel with a known window and maximum packet size.
- Input: WINDOW_ADJUST that brings the window to exactly 2^32 - 1.
- Expected: Accepted and used.

## TC-CONN-011 Window overflow

- Clause: CON-8 (RFC 4254 section 5.2); CON-G1 (RFC 4254 section 5.2)
- Preconditions: An open `session` channel with a known window and maximum packet size.
- Input: WINDOW_ADJUST that would exceed 2^32 - 1.
- Expected: Disconnect with PROTOCOL_ERROR.

## TC-CONN-012 Data respects peer limits

- Clause: CON-9 (RFC 4254 section 5.2)
- Preconditions: A peer with window 100 and maximum packet 32.
- Input: A write of 1000 bytes.
- Expected: Packets of at most 32 bytes, 100 bytes in total until the window grows.

## TC-CONN-013 Extended data uses the window

- Clause: CON-10 (RFC 4254 section 5.2)
- Preconditions: A window of 100.
- Input: 60 bytes of data and 60 of extended data type 1.
- Expected: Only 100 bytes are sent before an adjustment.

## TC-CONN-014 Peer overruns the window

- Clause: CON-11 (RFC 4254 section 5.2, CON-G1)
- Preconditions: A granted window of 10.
- Input: The peer sends 11 bytes.
- Expected: Disconnect with PROTOCOL_ERROR; the excess is not delivered.

## TC-CONN-015 Data larger than the maximum packet

- Clause: CON-G1 (RFC 4254 section 5.2)
- Preconditions: A maximum packet of 1024.
- Input: A CHANNEL_DATA of 4096 bytes within the window.
- Expected: Disconnect with PROTOCOL_ERROR.

## TC-CONN-016 Advertised maximum is receivable

- Clause: CON-12 (RFC 4254 section 5.2)
- Preconditions: A configured transport limit.
- Input: The side opens a channel.
- Expected: The advertised maximum packet size fits in a transport packet the side accepts.

## TC-CONN-017 Large peer maximum

- Clause: CON-13 (RFC 4254 section 5.2)
- Preconditions: A peer advertising 2^32 - 1.
- Input: A large write.
- Expected: Data packets stay within the local transport limit.

## TC-CONN-018 Zero window and zero packet size

- Clause: CON-49 (CON-G4)
- Preconditions: A server.
- Input: An open with window 0, and one with maximum packet 0.
- Expected: The first is accepted and waits; the second is refused.

## TC-CONN-019 Channel limit

- Clause: CON-50 (CON-G5)
- Preconditions: A limit of 3.
- Input: A fourth open.
- Expected: OPEN_FAILURE with RESOURCE_SHORTAGE; the open channels keep working.

## TC-CONN-020 Open and close churn

- Clause: CON-50 (CON-G5); CON-16 (RFC 4254 section 5.3)
- Preconditions: A limit of 10.
- Input: 10000 open and close cycles.
- Expected: No leak of channel state; numbers are reused only after both CLOSE.

## TC-CONN-021 End of file

- Clause: CON-14 (RFC 4254 section 5.3)
- Preconditions: An open `session` channel with a known window and maximum packet size.
- Input: The local writer completes.
- Expected: EOF is sent once; the peer can still send data.

## TC-CONN-022 Close is answered

- Clause: CON-15 (RFC 4254 section 5.3); CON-16 (RFC 4254 section 5.3)
- Preconditions: An open `session` channel with a known window and maximum packet size.
- Input: The peer sends CLOSE.
- Expected: CLOSE is answered once and the number is free afterwards.

## TC-CONN-023 Both sides close at once

- Clause: CON-15 (RFC 4254 section 5.3); CON-16 (RFC 4254 section 5.3)
- Preconditions: An open `session` channel with a known window and maximum packet size.
- Input: CLOSE crosses CLOSE.
- Expected: No second CLOSE is sent; the channel is released once.

## TC-CONN-024 Close without EOF with a full window

- Clause: CON-17 (RFC 4254 sections 5.3 and 5.4)
- Preconditions: A channel whose send window is 0.
- Input: The local side closes.
- Expected: CLOSE is sent without waiting for window space.

## TC-CONN-025 Data before close is delivered

- Clause: CON-18 (RFC 4254 section 5.3)
- Preconditions: An open `session` channel with a known window and maximum packet size.
- Input: Data then CLOSE in one write.
- Expected: The reader gets all data, then end of stream.

## TC-CONN-026 Data after EOF

- Clause: CON-G3 (RFC 4254 section 5.3)
- Preconditions: An open `session` channel with a known window and maximum packet size.
- Input: EOF then CHANNEL_DATA.
- Expected: Disconnect with PROTOCOL_ERROR.

## TC-CONN-027 Data after close

- Clause: CON-G3 (RFC 4254 section 5.3); CON-G2 (RFC 4254 sections 5 and 5.3)
- Preconditions: An open `session` channel with a known window and maximum packet size.
- Input: CLOSE then CHANNEL_DATA.
- Expected: Disconnect with PROTOCOL_ERROR.

## TC-CONN-028 Unknown channel number

- Clause: CON-G2 (RFC 4254 sections 5 and 5.3)
- Preconditions: No channel 77.
- Input: Data, EOF, CLOSE, request and WINDOW_ADJUST for 77.
- Expected: Disconnect with PROTOCOL_ERROR for each.

## TC-CONN-029 Message before the open is confirmed

- Clause: CON-G2 (RFC 4254 sections 5 and 5.3)
- Preconditions: An open is pending.
- Input: The peer sends data for it before confirming.
- Expected: Disconnect with PROTOCOL_ERROR.

## TC-CONN-030 Channel request replies

- Clause: CON-19 (RFC 4254 section 5.4)
- Preconditions: An open `session` channel with a known window and maximum packet size.
- Input: A request with and without `want reply`.
- Expected: A reply only when wanted.

## TC-CONN-031 Unknown channel request

- Clause: CON-20 (RFC 4254 section 5.4)
- Preconditions: An open `session` channel with a known window and maximum packet size.
- Input: Request `made-up@example.com` with a reply wanted.
- Expected: CHANNEL_FAILURE; the channel stays open.

## TC-CONN-032 Replies of one channel keep order

- Clause: CON-21 (RFC 4254 section 4); CON-22 (RFC 4254 section 5.4); GoldBull design
- Preconditions: Two channels with slow handlers.
- Input: Interleaved requests sent without waiting.
- Expected: Each channel's replies are in order; a slow channel does not block the other.

## TC-CONN-033 Opening failures carry a reason

- Clause: CON-6 (RFC 4254 section 5.1); CON-G5 (RFC 4254 section 5.1); RFC 4254 section 5.1
- Preconditions: Handlers that refuse for policy, connection and resources.
- Input: Opens that hit each.
- Expected: Reasons 1, 2 and 4 with a description and no internal detail.

## TC-CONN-034 Private extended data type

- Clause: CON-10 (RFC 4254 section 5.2); RFC 4254 section 5.2; GoldBull design
- Preconditions: An open `session` channel with a known window and maximum packet size.
- Input: Extended data of type 0xFE000001 with no consumer.
- Expected: Counted against the window and discarded.

## TC-CONN-035 Stalled reader applies back pressure

- Clause: CON-5 (RFC 4254 section 5); CON-9 (RFC 4254 section 5.2); OPS-46 (GoldBull design)
- Preconditions: A consumer that does not read.
- Input: The peer keeps sending.
- Expected: The window is not replenished, the connection buffers no more than the default 16 MiB, and other channels progress.

## TC-CONN-036 Tiny window adjustments

- Clause: OPS-46 (GoldBull design); GoldBull design
- Preconditions: A large pending write.
- Input: The peer grants one byte at a time.
- Expected: Progress without unbounded queues or a busy loop.

## TC-CONN-037 Disconnect during channel activity

- Clause: TRN-78 (RFC 4253 section 11.1); GoldBull design
- Preconditions: Several channels with pending writes and requests.
- Input: The peer disconnects.
- Expected: Every pending call ends with an error; no task is left running.

## TC-CONN-038 Elevation is sent after authentication

- Clause: CON-43 (RFC 8308 section 3.4); CON-44 (RFC 8308 section 3.4)
- Preconditions: A server that supports `elevation` and a client with and without the extension.
- Input: Authentication completes.
- Expected: With the extension: one `elevation` global request with `want reply` false. Without it: no such request, and the server elevates as for the value `d`, its default behaviour.

## TC-CONN-039 Window ignored without flow control

- Clause: CON-48 (RFC 8308 section 3.3); CON-45 (RFC 8308 section 3.3)
- Preconditions: Both sides send `no-flow-control` and one sends `p`.
- Input: A channel with more data than the window.
- Expected: Window sizes and adjustments are ignored.

## TC-CONN-040 No flow control not agreed

- Clause: CON-48 (RFC 8308 section 3.3)
- Preconditions: Only one side sends it, or both send `s`.
- Input: A channel.
- Expected: Normal flow control applies.

## TC-CONN-041 Second channel without flow control

- Clause: CON-46 (RFC 8308 section 3.3); CON-47 (RFC 8308 section 3.3); CON-G14 (RFC 8308 section 3.3)
- Preconditions: `no-flow-control` in effect.
- Input: A second simultaneous open, then an open after the first closed, and a late WINDOW_ADJUST.
- Expected: The second is refused, the later one succeeds, the adjustment is ignored.

## TC-CONN-042 Private request names

- Clause: TRN-12 (RFC 4251 section 6); TRN-11 (RFC 4251 sections 6 and 8); CON-20 (RFC 4254 section 5.4)
- Preconditions: A consumer registers `ping@example.com`.
- Input: The request, and a name without `@` that is not registered.
- Expected: The first reaches its handler; the second gets failure.

## TC-CONN-043 A later failure does not overtake

- Clause: CON-3 (RFC 4254 section 4)
- Preconditions: Three global request handlers; the second fails and the third finishes first.
- Input: Three requests with replies wanted.
- Expected: SUCCESS, FAILURE, SUCCESS in request order.
