# Test cases: compression

Clause ids are requirements of [the algorithm requirements](../spec/algorithms.md) (ALG) and
[the transport requirements](../spec/transport.md) (TRN). Unless a case says otherwise, both sides are ours or one is a
test double, and a "disconnect with X" expects SSH_MSG_DISCONNECT with reason X. A test double inflates and deflates
with the .NET `ZLibStream`. Size bounds are in [the limits cases](limits-00001.md).

## TC-COMPRESSION-001 Default is no compression

- Clause: ALG-53 (RFC 4253 section 6.2)
- Preconditions: Default registration.
- Input: The offered compression lists.
- Expected: `none` only; `zlib` needs the legacy package and `zlib@openssh.com` the experimental opt-in.

## TC-COMPRESSION-002 zlib after NEWKEYS

- Clause: ALG-53 (RFC 4253 section 6.2)
- Preconditions: The legacy package, `zlib` negotiated.
- Input: Packets after NEWKEYS.
- Expected: A single zlib stream (RFC 1950 and 1951) covers them, starting after the key exchange.

## TC-COMPRESSION-003 Context spans packets

- Clause: ALG-53 (RFC 4253 section 6.2)
- Preconditions: `zlib` on.
- Input: The same 1 KiB of random bytes as payload twice.
- Expected: The second packet's compressed payload is under 100 bytes.

## TC-COMPRESSION-004 Each packet is complete

- Clause: ALG-54 (RFC 4253 section 6.2); ALG-G8 (RFC 4253 section 6.2)
- Preconditions: `zlib` on.
- Input: Many small packets, decoded one at a time by the test double.
- Expected: The whole payload of each packet comes out of the output received so far.

## TC-COMPRESSION-005 Payload only, before encryption

- Clause: TRN-30 (RFC 4253 section 6.2)
- Preconditions: `zlib`, a cipher and a MAC.
- Input: A compressible payload.
- Expected: Only the payload is compressed; padding, length and MAC are computed over the compressed form.

## TC-COMPRESSION-006 Compression per direction

- Clause: TRN-31 (RFC 4253 sections 6.2 to 6.4)
- Preconditions: `zlib` one way and `none` the other.
- Input: Traffic both ways.
- Expected: Only the negotiated direction is compressed.

## TC-COMPRESSION-007 Context reset on rekey

- Clause: TRN-67 (RFC 4253 section 9)
- Preconditions: `zlib` on.
- Input: A packet, a rekey, the same packet.
- Expected: The first packet after NEWKEYS starts a new stream and decodes with a fresh inflater.

## TC-COMPRESSION-008 Corrupt stream

- Clause: TRN-G8 (RFC 4253 section 6.2); ALG-53 (RFC 4253 section 6.2)
- Preconditions: `zlib` on.
- Input: A packet with a corrupted deflate block, a truncated block and a bad stream header.
- Expected: Disconnect with COMPRESSION_ERROR and no unhandled exception.

## TC-COMPRESSION-009 Decompression bomb

- Clause: TRN-G8 (RFC 4253 section 6.2)
- Preconditions: `zlib` on, default packet maximum.
- Input: A small packet that inflates to 100 MiB.
- Expected: Inflating stops at the maximum, COMPRESSION_ERROR follows and memory stays near the limit.

## TC-COMPRESSION-010 Delayed zlib starts after success

- Clause: ALG-55, ALG-56 (draft-miller-secsh-compression-delayed-00 section 3)
- Preconditions: The experimental names added and `zlib@openssh.com` negotiated.
- Input: Traffic through authentication.
- Expected: Packets before USERAUTH_SUCCESS are not compressed. The server compresses every packet after it, and the
  client every packet it sends after receiving USERAUTH_SUCCESS.

## TC-COMPRESSION-011 No compressed data before authentication

- Clause: ALG-55, ALG-G9 (draft-miller-secsh-compression-delayed-00 section 3); AUT-18 (RFC 4252 section 6); RFC
  1950 section 2.2; AUT-G17 (RFC 4252 section 6, RFC 4253 section 11.4)
- Preconditions: `zlib@openssh.com` negotiated, authentication not done.
- Input: A client that sends a compressed packet.
- Expected: The server does not inflate it. It reads the first byte, the zlib header `78`, as message number 120,
  which is not allowed before authentication, and disconnects with PROTOCOL_ERROR.

## TC-COMPRESSION-012 Client waits for the reply

- Clause: ALG-G9 (draft-miller-secsh-compression-delayed-00 section 3)
- Preconditions: An authentication request unanswered.
- Input: A caller that queues channel data.
- Expected: Our client sends nothing else until the reply, so the server knows where compression starts.

## TC-COMPRESSION-013 Delayed stream starts fresh

- Clause: ALG-G10 (draft-miller-secsh-compression-delayed-00 section 3)
- Preconditions: `zlib@openssh.com` negotiated.
- Input: The first compressed packet of each side.
- Expected: It decodes with a new inflater with no earlier history.

## TC-COMPRESSION-014 Delayed compression survives a rekey

- Clause: ALG-57 (draft-miller-secsh-compression-delayed-00 section 3)
- Preconditions: Compression active after authentication.
- Input: A rekey that negotiates `zlib@openssh.com` again.
- Expected: Packets after NEWKEYS stay compressed without waiting for another USERAUTH_SUCCESS.

## TC-COMPRESSION-015 delay-compression takes effect

- Clause: TRN-105, TRN-107 (RFC 8308 section 3.2)
- Preconditions: Both sides send `delay-compression` with `zlib` in both directions.
- Input: Authentication and traffic.
- Expected: The server compresses from its first packet after USERAUTH_SUCCESS; the client sends NEWCOMPRESS and
  compresses from the packet after it. NEWCOMPRESS uses the old compression.

## TC-COMPRESSION-016 delay-compression from one side only

- Clause: TRN-105 (RFC 8308 section 3.2)
- Preconditions: Only one side sends the extension.
- Input: A connection.
- Expected: The negotiated compression stays; NEWCOMPRESS is not sent.

## TC-COMPRESSION-017 No common delayed algorithm

- Clause: TRN-105 (RFC 8308 section 3.2); TRN-G35 (RFC 8308 section 3.2)
- Preconditions: Both send the extension with disjoint lists in one direction.
- Input: A connection.
- Expected: Disconnect with COMPRESSION_ERROR.

## TC-COMPRESSION-018 No delayed-start names in the lists

- Clause: TRN-106 (RFC 8308 section 3.2); TRN-G35 (RFC 8308 section 3.2)
- Preconditions: Both delayed mechanisms available.
- Input: Our `delay-compression` value, and a peer's value holding `zlib@openssh.com`.
- Expected: Ours never names `zlib@openssh.com`. A peer's use of it gets a disconnect with COMPRESSION_ERROR.

## TC-COMPRESSION-019 Client sends NEWCOMPRESS next

- Clause: TRN-108 (RFC 8308 section 3.2); TRN-G26 (RFC 8308 section 3.2)
- Preconditions: The extension in effect.
- Input: USERAUTH_SUCCESS with channel data queued.
- Expected: Our client sends NEWCOMPRESS as its next packet.

## TC-COMPRESSION-020 Server accepts a later NEWCOMPRESS

- Clause: TRN-108 (RFC 8308 section 3.2); TRN-G26 (RFC 8308 section 3.2); TRN-107 (RFC 8308 section 3.2)
- Preconditions: The extension in effect, a client double.
- Input: Run 1: several messages, then NEWCOMPRESS. Run 2: a client that never sends NEWCOMPRESS.
- Expected: Run 1: our server keeps reading the old compression until NEWCOMPRESS and the new one after it. Run 2:
  it reads the old compression for the whole connection.

## TC-COMPRESSION-021 NEWCOMPRESS that is not expected

- Clause: TRN-107 (RFC 8308 section 3.2); TRN-G17 (RFC 4253 section 11.4)
- Preconditions: A connection, authenticated unless a run says otherwise.
- Input: NEWCOMPRESS in three runs: with no agreed extension; with it agreed but before USERAUTH_SUCCESS; and a
  second one after a valid first.
- Expected: Each run ends with a disconnect with PROTOCOL_ERROR.

## TC-COMPRESSION-022 Unchanged algorithm resets

- Clause: TRN-109 (RFC 8308 section 3.2)
- Preconditions: `zlib` active and `delay-compression` also picks `zlib`.
- Input: The first packets after the switch.
- Expected: The compression state restarts.

## TC-COMPRESSION-023 No rekey while waiting for the trigger

- Clause: TRN-110 (RFC 8308 section 3.2.1); TRN-G45 (RFC 8308 section 3.2.1)
- Preconditions: The extension signalled, and rekey thresholds small.
- Input: Traffic past the threshold before the trigger message, and the same when the extension is not agreed.
- Expected: In the first run neither side starts a re-exchange before it has sent its trigger message,
  USERAUTH_SUCCESS for the server and NEWCOMPRESS for the client. In the second, with the extension not agreed, none
  starts until success.
