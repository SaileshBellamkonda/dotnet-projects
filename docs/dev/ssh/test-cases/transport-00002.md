# Test cases: transport, packets, messages and extensions

Clause ids are requirements and gaps of [the transport requirements](../spec/transport.md). Unless a case says
otherwise, the peer is a test double that reads and writes raw packets, the first key exchange is done, and a
"disconnect with X" expects SSH_MSG_DISCONNECT with reason X, then a closed stream and no further traffic. Encryption
and MAC detail is in [the cipher cases](cipher-00001.md) and [the MAC cases](mac-00001.md), and the data types and
identification cases are in [the first transport page](transport-00001.md).

## TC-TRANSPORT-034 Cleartext before the first key exchange

- Clause: TRN-23 (RFC 4253 sections 6 and 6.4)
- Preconditions: A fresh connection.
- Input: The first KEXINIT of each side.
- Expected: Sent without encryption, MAC or compression.

## TC-TRANSPORT-035 Padding and alignment

- Clause: TRN-24, TRN-25, TRN-26 (RFC 4253 section 6)
- Preconditions: Block size 8, no MAC.
- Input: Payloads of 1, 5 and 1000 bytes.
- Expected: Every packet is a multiple of 8 and at least 16 bytes, with 4 to 255 padding bytes and
  `packet_length` counting neither itself nor the MAC. With the least padding a 1-byte payload gives 16
  bytes on the wire.

## TC-TRANSPORT-036 Padding content is random

- Clause: TRN-25 (RFC 4253 section 6)
- Preconditions: An encoder with the default random source.
- Input: The same payload encoded twice.
- Expected: The two padding fields differ.

## TC-TRANSPORT-037 Padding shorter than 4

- Clause: TRN-25 (RFC 4253 section 6); TRN-G6 (RFC 4253 section 6)
- Preconditions: A valid length and alignment. Run before keys are on, and again under AES-CTR with `hmac-sha2-256`.
- Input: A packet with `padding_length` 3, and one with 0. Under encryption each packet carries a valid MAC or tag.
- Expected: Before keys are on, a disconnect with PROTOCOL_ERROR. Under encryption, a disconnect with MAC_ERROR.

## TC-TRANSPORT-038 Misaligned packet

- Clause: TRN-24 (RFC 4253 section 6, RFC 5647 section 7.2); TRN-G6 (RFC 4253 section 6)
- Preconditions: Block size 8 before keys are on, then AES-CTR, whose length is encrypted, and AES-GCM, whose length
  is clear, both with 16.
- Input: A `packet_length` that makes the total one byte off the multiple.
- Expected: A disconnect with PROTOCOL_ERROR before keys are on and under AES-GCM, and with MAC_ERROR under AES-CTR,
  in each case without reading past the first block.

## TC-TRANSPORT-039 Packet below the minimum

- Clause: TRN-26 (RFC 4253 section 6); TRN-G6 (RFC 4253 section 6)
- Preconditions: Block size 8 before keys are on, then AES-CTR with `hmac-sha2-256`.
- Input: `packet_length` of 0, 4 and 8.
- Expected: A disconnect with PROTOCOL_ERROR before keys are on, and with MAC_ERROR under AES-CTR.

## TC-TRANSPORT-040 Padding longer than the packet

- Clause: TRN-G6 (RFC 4253 section 6); TRN-G9 (RFC 4253 section 6.4, RFC 4251 section 9.3.3)
- Preconditions: A valid length of 12. Run before keys are on, and again under AES-CTR with `hmac-sha2-256`.
- Input: `padding_length` 12 and 255. Under encryption each packet carries a valid MAC or tag.
- Expected: Before keys are on, a disconnect with PROTOCOL_ERROR. Under encryption, a disconnect with MAC_ERROR.

## TC-TRANSPORT-041 Empty payload

- Clause: TRN-G7 (RFC 4253 section 6); TRN-G6 (RFC 4253 section 6)
- Preconditions: Run before keys are on, and again under AES-CTR with `hmac-sha2-256`.
- Input: A packet whose padding fills everything after `padding_length`. Under encryption each packet carries a
  valid MAC or tag.
- Expected: Before keys are on, a disconnect with PROTOCOL_ERROR. Under encryption, a disconnect with MAC_ERROR.

## TC-TRANSPORT-042 Truncated packet

- Clause: TRN-26 (RFC 4253 section 6); RFC 4253 section 11.1
- Preconditions: None.
- Input: A stream that ends after 1, 4, half a payload, and all but the last MAC byte.
- Expected: A connection-lost failure for the caller. No payload is delivered.

## TC-TRANSPORT-043 Length checked after the first block

- Clause: TRN-27, TRN-29 (RFC 4253 sections 6 and 6.1); TRN-G29 (RFC 4253 section 6.1); TRN-G6 (RFC 4253 section 6)
- Preconditions: A cipher with a 16-byte block that encrypts the length, and a reader fed one chunk at a time.
- Input: A first block whose decrypted length is above the maximum, and nothing after it.
- Expected: The reader disconnects with MAC_ERROR as soon as the first block arrives.

## TC-TRANSPORT-044 Required payload and packet sizes

- Clause: TRN-28 (RFC 4253 section 6.1)
- Preconditions: Default settings, and a consumer limit set to the minimum of 35000.
- Input: An uncompressed payload of 32768 bytes, and a packet of exactly 35000 bytes with its MAC.
- Expected: Both are accepted.

## TC-TRANSPORT-045 Sequence numbers

- Clause: TRN-36 (RFC 4253 section 6.4); TRN-81 (RFC 4253 section 11.4)
- Preconditions: No strict key exchange, after an ECDH first exchange in which the client double sent KEXINIT,
  KEX_ECDH_INIT and NEWKEYS, numbers 0 to 2.
- Input: From the client double: a message numbered 9, which is unknown, six IGNORE packets and another message
  numbered 9.
- Expected: UNIMPLEMENTED carries 3 and then 10. Every packet counts, those of the key exchange and IGNORE included,
  and the number is never sent.

## TC-TRANSPORT-046 No reset without strict key exchange

- Clause: TRN-37 (RFC 4253 section 6.4)
- Preconditions: Neither side offers strict key exchange; the client double has sent the three packets of an ECDH
  first exchange.
- Input: A re-exchange, which takes numbers 3 to 5, then an unknown message numbered 9.
- Expected: UNIMPLEMENTED carries 6.

## TC-TRANSPORT-047 Padding for traffic analysis

- Clause: TRN-89 (RFC 4251 section 9.3.9)
- Preconditions: The traffic padding option is on.
- Input: Many packets with the same payload; then a run with IGNORE packets inserted between data packets.
- Expected: Total lengths vary and every packet keeps valid alignment and 4 to 255 padding bytes. In the second run
  the peer reads the same data in the same order as without them.

## TC-TRANSPORT-048 Service request and accept

- Clause: TRN-75, TRN-76 (RFC 4253 section 10)
- Preconditions: A server that provides and permits `ssh-userauth`.
- Input: SERVICE_REQUEST `ssh-userauth`.
- Expected: SERVICE_ACCEPT `ssh-userauth`.

## TC-TRANSPORT-049 Unknown service

- Clause: TRN-77 (RFC 4253 section 10); TRN-G18 (RFC 4253 section 10)
- Preconditions: The server does not provide the service.
- Input: SERVICE_REQUEST `ssh-nothing` and `svc@example.com`.
- Expected: Disconnect with SERVICE_NOT_AVAILABLE and a description.

## TC-TRANSPORT-050 Refused service

- Clause: TRN-77 (RFC 4253 section 10)
- Preconditions: The server provides the service but policy refuses it.
- Input: SERVICE_REQUEST for it.
- Expected: Disconnect with SERVICE_NOT_AVAILABLE.

## TC-TRANSPORT-051 Accept for another service

- Clause: TRN-76 (RFC 4253 section 10); TRN-G18 (RFC 4253 section 10)
- Preconditions: A server double.
- Input: SERVICE_ACCEPT `ssh-connection` in answer to a request for `ssh-userauth`.
- Expected: The client disconnects with PROTOCOL_ERROR.

## TC-TRANSPORT-052 Message in the wrong state

- Clause: TRN-G17 (RFC 4253 section 11.4)
- Preconditions: The first key exchange has not finished.
- Input: SERVICE_REQUEST, and separately a NEWKEYS that no exchange expects.
- Expected: Disconnect with PROTOCOL_ERROR, not UNIMPLEMENTED.

## TC-TRANSPORT-053 Disconnect fields and reason codes

- Clause: RFC 4253 section 11.1; TRN-124 (RFC 4253 section 11.1); GoldBull design: accepting 4 on read
- Preconditions: None.
- Input: DISCONNECT with each reason from 1 to 15 and one private reason `0xfe000001`, with a description and a
  language tag.
- Expected: Each reads back with its number, and with the name of the reason table. Reason 4 is reserved: our side
  never sends it, and accepts it on read with no other meaning.

## TC-TRANSPORT-054 Nothing after DISCONNECT

- Clause: TRN-78 (RFC 4253 section 11.1)
- Preconditions: An open connection with data queued.
- Input: DISCONNECT sent, and separately DISCONNECT received followed by more packets.
- Expected: No queued data is sent after it and no later packet is delivered.

## TC-TRANSPORT-055 Disconnect during an exchange

- Clause: TRN-78 (RFC 4253 section 11.1)
- Preconditions: A re-exchange is in progress.
- Input: DISCONNECT from the peer.
- Expected: The connection ends and pending operations fail with the reason and description.

## TC-TRANSPORT-056 Truncated DISCONNECT

- Clause: RFC 4253 section 11.1; TRN-78 (RFC 4253 section 11.1)
- Preconditions: None.
- Input: A DISCONNECT that stops inside its description.
- Expected: The connection ends, nothing more is sent, the caller sees a disconnect with no description and no
  exception escapes.

## TC-TRANSPORT-057 IGNORE at any time

- Clause: TRN-79 (RFC 4253 section 11.2)
- Preconditions: An open connection after the first key exchange, with strict key exchange on.
- Input: IGNORE before and after the service request, with 0 and 1000 bytes of data.
- Expected: Dropped silently; the connection continues.

## TC-TRANSPORT-058 DEBUG handling

- Clause: TRN-80, TRN-82 (RFC 4253 sections 11.1 and 11.3)
- Preconditions: A client with and without a debug listener.
- Input: DEBUG with `always_display` true, then false, with text holding `ESC` and `U+0090`.
- Expected: The first is shown, the second only to a listener that asked, both with visible escapes.

## TC-TRANSPORT-059 Unknown message numbers

- Clause: TRN-81 (RFC 4253 section 11.4); AUT-18, AUT-G17 (RFC 4252 section 6)
- Preconditions: An open connection.
- Input: Numbers 9, 192 and 255 with arbitrary bytes, back to back, after USERAUTH_SUCCESS; in a second run, 192
  before it.
- Expected: The first run gets three UNIMPLEMENTED replies carrying the three sequence numbers in receive order, and
  the connection stays. The second is disconnected with PROTOCOL_ERROR.

## TC-TRANSPORT-060 Indicators in the first KEXINIT

- Clause: TRN-91, TRN-92 (RFC 8308 sections 2.1 and 2.2)
- Preconditions: Default client and server.
- Input: Both first KEXINIT messages.
- Expected: The client's `kex_algorithms` holds `ext-info-c` and not `ext-info-s`; the server's the reverse.

## TC-TRANSPORT-061 Indicator in a later KEXINIT

- Clause: TRN-91 (RFC 8308 section 2.1); TRN-G20 (RFC 8308 section 2.1)
- Preconditions: The first exchange carried no indicator from the peer.
- Input: The peer's KEXINIT of a re-exchange holds its indicator.
- Expected: Ignored; no EXT_INFO is sent.

## TC-TRANSPORT-062 Indicator negotiated as the method

- Clause: TRN-93 (RFC 8308 section 2.2); TRN-G30 (RFC 4253 sections 7.1 and 11.1)
- Preconditions: A peer that lists only `ext-info-c` or `ext-info-s` in `kex_algorithms`, matching our list.
- Input: KEXINIT.
- Expected: Disconnect with KEY_EXCHANGE_FAILED.

## TC-TRANSPORT-063 EXT_INFO accepted and optional

- Clause: TRN-94, TRN-95 (RFC 8308 sections 2.2 and 2.3)
- Preconditions: Our side sent an indicator.
- Input: An EXT_INFO with two extensions, and in another run none at all.
- Expected: Both runs proceed; the two name and value pairs are read in the first.

## TC-TRANSPORT-064 Client EXT_INFO position

- Clause: TRN-96 (RFC 8308 section 2.4)
- Preconditions: The server sent `ext-info-s`.
- Input: The client's traffic after its first NEWKEYS.
- Expected: EXT_INFO, if sent, is the next packet.

## TC-TRANSPORT-065 Server EXT_INFO positions

- Clause: TRN-97, TRN-98 (RFC 8308 section 2.4)
- Preconditions: A client that sent `ext-info-c`.
- Input: The server sends EXT_INFO after NEWKEYS only, before USERAUTH_SUCCESS only, both, and neither.
- Expected: The client accepts all four.

## TC-TRANSPORT-066 Second server EXT_INFO replaces the first

- Clause: TRN-99 (RFC 8308 section 2.4)
- Preconditions: A first EXT_INFO listed `server-sig-algs` as `rsa-sha2-256`.
- Input: A second one that omits it.
- Expected: The client no longer assumes any signature algorithm from the first.

## TC-TRANSPORT-067 EXT_INFO at an unexpected point

- Clause: TRN-94 (RFC 8308 section 2.2); TRN-G17 (RFC 4253 section 11.4)
- Preconditions: Our side sent no indicator, and separately the message arrives during a later exchange.
- Input: EXT_INFO.
- Expected: Disconnect with PROTOCOL_ERROR.

## TC-TRANSPORT-068 Unknown extensions are ignored

- Clause: TRN-100 (RFC 8308 section 2.5)
- Preconditions: None.
- Input: Unknown names with empty, binary and non-UTF-8 values, mixed with known ones in both orders.
- Expected: Unknown ones are ignored and the known ones apply in either order.

## TC-TRANSPORT-069 Large EXT_INFO

- Clause: TRN-101 (RFC 8308 section 2.5)
- Preconditions: Default packet limit.
- Input: A well-formed EXT_INFO filling a packet of the maximum size.
- Expected: Accepted.

## TC-TRANSPORT-070 Impossible extension count

- Clause: TRN-95 (RFC 8308 section 2.3); TRN-G21 (RFC 8308 sections 2.3 and 2.5)
- Preconditions: None.
- Input: `nr-extensions` of `0xffffffff` with 10 bytes following, and a count one higher than the pairs present.
- Expected: Disconnect with PROTOCOL_ERROR before any table is sized from the count.

## TC-TRANSPORT-071 Repeated extension names

- Clause: TRN-G21 (RFC 8308 sections 2.3 and 2.5)
- Preconditions: None.
- Input: `server-sig-algs` twice with different values in one message.
- Expected: The first value is used.

## TC-TRANSPORT-072 Server signature algorithms

- Clause: TRN-102 (RFC 8308 section 3.1)
- Preconditions: A server with public key authentication.
- Input: A client that sent `ext-info-c`.
- Expected: EXT_INFO holds `server-sig-algs` listing every public key algorithm the server accepts.

## TC-TRANSPORT-073 No assumption without server-sig-algs

- Clause: TRN-103, TRN-104 (RFC 8308 section 3.1); GoldBull design: the order of the attempts
- Preconditions: A server that sends none, and one that lists only `rsa-sha2-256`.
- Input: A client with an ECDSA and an RSA key.
- Expected: With none, the client assumes nothing and does not fall back to `ssh-rsa` unless legacy is enabled. With
  the list, our client still tries a configured key whose algorithm is not listed, after the listed ones.

## TC-TRANSPORT-074 A client's server-sig-algs

- Clause: TRN-G44 (RFC 8308 section 3.1)
- Preconditions: Our server.
- Input: A client EXT_INFO that holds `server-sig-algs`.
- Expected: Ignored. Our server does not disconnect.

## TC-TRANSPORT-075 Late client EXT_INFO

- Clause: TRN-96 (RFC 8308 section 2.4); TRN-G17 (RFC 4253 section 11.4)
- Preconditions: Our server sent `ext-info-s`; the client's first packet after NEWKEYS was not EXT_INFO.
- Input: EXT_INFO from the client later.
- Expected: Disconnect with PROTOCOL_ERROR.

## TC-TRANSPORT-076 Length encrypted apart, one block

- Clause: TRN-26 (RFC 4253 section 6); TRN-G46 (draft-ietf-sshm-chacha20-poly1305-04 sections 6 and 7)
- Preconditions: A cipher with a block of 8 whose length is encrypted apart and left out of the alignment.
- Input: A correctly padded and tagged packet with `packet_length` 8, holding payloads of 1 and 3 bytes; one with
  `packet_length` 0; and a `packet_length` of 8 under a cipher of the same block whose length is clear.
- Expected: The packets of 8 are read, and the same payload sent goes out as 16 bytes of `packet_length`. A
  `packet_length` of 0 is a disconnect with MAC_ERROR, and 8 in clear one with PROTOCOL_ERROR.
