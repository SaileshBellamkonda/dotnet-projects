# Test cases: transport, data types and identification

Clause ids are requirements and gaps of [the transport requirements](../spec/transport.md). Unless a case says
otherwise, the peer is a test double that reads and writes raw bytes, and names, keys and payloads are built by the
test. A "disconnect with X" expects SSH_MSG_DISCONNECT with reason X, then a closed stream and no further traffic.

The binary packet, service, message and extension negotiation cases are in
[the second transport page](transport-00002.md).

## TC-TRANSPORT-001 Boolean values

- Clause: TRN-1 (RFC 4251 section 5)
- Preconditions: None.
- Input: The bytes `00`, `01`, `02` and `ff` read as booleans; `false` and `true` written.
- Expected: False, true, true, true. Writing produces only `00` and `01`.

## TC-TRANSPORT-002 Integers are big-endian

- Clause: TRN-2 (RFC 4251 section 5)
- Preconditions: None.
- Input: The uint32 `0x01020304` and the uint64 `0x0102030405060708`, written and read back.
- Expected: The bytes `01 02 03 04` and `01 02 03 04 05 06 07 08`.

## TC-TRANSPORT-003 Strings carry arbitrary bytes

- Clause: TRN-3 (RFC 4251 section 5)
- Preconditions: None.
- Input: A string holding all 256 byte values, a `00` in the middle, and an empty string.
- Expected: Each is a uint32 length then the bytes, with no terminator, and reads back unchanged.

## TC-TRANSPORT-004 String length beyond the data

- Clause: TRN-3 (RFC 4251 section 5); TRN-29 (RFC 4253 section 6.1); TRN-G43 (RFC 4251 section 5, RFC 4253 section
  11.1)
- Preconditions: A decoder over a payload of 8 bytes.
- Input: A length of `0xffffffff` followed by 4 bytes, and a length of 5 followed by 4 bytes.
- Expected: Both are rejected with PROTOCOL_ERROR. No buffer of the declared size is allocated.

## TC-TRANSPORT-005 Names are US-ASCII, text is UTF-8

- Clause: TRN-4 (RFC 4251 sections 4.5 and 5); TRN-G43 (RFC 4251 section 5, RFC 4253 section 11.1)
- Preconditions: None.
- Input: A description with multi-byte characters; a method name with a byte above `7f`.
- Expected: The description reads back unchanged. The name is rejected with PROTOCOL_ERROR.

## TC-TRANSPORT-006 Positive mpint encoding

- Clause: TRN-5, TRN-6 (RFC 4251 section 5)
- Preconditions: None.
- Input: 1, 255 and `0x1234abcd`, the worked examples of the digest.
- Expected: `00 00 00 01 01`, `00 00 00 02 00 ff` and `00 00 00 04 12 34 ab cd`.

## TC-TRANSPORT-007 Negative mpint encoding

- Clause: TRN-5 (RFC 4251 section 5)
- Preconditions: None.
- Input: -1, -129 and -256.
- Expected: `00 00 00 01 ff`, `00 00 00 02 ff 7f` and `00 00 00 02 ff 00`.

## TC-TRANSPORT-008 Zero and redundant mpint bytes

- Clause: TRN-7 (RFC 4251 section 5); TRN-G27 (RFC 4251 section 5); TRN-G43 (RFC 4251 section 5, RFC 4253 section
  11.1)
- Preconditions: None.
- Input: Writing 0; reading `00 00 00 02 00 01` and `00 00 00 02 ff ff`.
- Expected: Zero is the empty string. The two redundant encodings are rejected with PROTOCOL_ERROR.

## TC-TRANSPORT-009 Name-list encoding

- Clause: TRN-8 (RFC 4251 section 5)
- Preconditions: None.
- Input: An empty list, `zlib` alone, and `zlib,none`.
- Expected: `00 00 00 00`, the string `zlib`, and the string `zlib,none`; each reads back with the same order.

## TC-TRANSPORT-010 Name-list with an empty name

- Clause: TRN-8 (RFC 4251 section 5); TRN-G15 (RFC 4251 section 5, RFC 4253 section 7.1)
- Preconditions: A KEXINIT from the peer.
- Input: The lists `,a`, `a,` and `a,,b`.
- Expected: Disconnect with PROTOCOL_ERROR.

## TC-TRANSPORT-011 Name length bounds

- Clause: TRN-9 (RFC 4251 section 6); GoldBull design: the refusal at start
- Preconditions: A consumer registers plugged-in algorithms.
- Input: Names of 1, 64 and 65 characters, each in private form where not registered.
- Expected: 1 and 64 characters are accepted. 65 characters stops the host at start.

## TC-TRANSPORT-012 Forbidden name characters

- Clause: TRN-9, TRN-10 (RFC 4251 section 6); GoldBull design: the refusal at start
- Preconditions: A consumer registers plugged-in algorithms.
- Input: Names holding a comma, a space, a tab, `DEL`, a non-ASCII letter, and two names that differ only in case.
- Expected: The first five stop the host at start. The two that differ in case are two different algorithms.

## TC-TRANSPORT-013 Private name form

- Clause: TRN-12 (RFC 4251 section 6); GoldBull design: the refusal at start
- Preconditions: A consumer registers plugged-in algorithms.
- Input: `kex@example.com`, `a@b@example.com`, `@example.com` and `kex@`.
- Expected: Only the first is accepted; the others stop the host at start.

## TC-TRANSPORT-014 Names without a domain are registered

- Clause: TRN-11 (RFC 4251 sections 6 and 8); GoldBull design: the allow-list
- Preconditions: The default client and server, with no plug-in.
- Input: Every name in the offered KEXINIT lists and every service and method name sent.
- Expected: Each name without `@` is in the committed IANA snapshot, or is allow-listed there with its document.

## TC-TRANSPORT-015 Transport message numbers

- Clause: RFC 4251 section 7; RFC 4253 section 12; RFC 8308 sections 2.3, 3.2 and 4.1; TRN-123 (RFC 4251 section 7,
  RFC 4253 section 12)
- Preconditions: None.
- Input: Each transport message encoded.
- Expected: DISCONNECT 1, IGNORE 2, UNIMPLEMENTED 3, DEBUG 4, SERVICE_REQUEST 5, SERVICE_ACCEPT 6, EXT_INFO 7,
  NEWCOMPRESS 8, KEXINIT 20 and NEWKEYS 21.

## TC-TRANSPORT-016 Identification lines of both sides

- Clause: TRN-13, TRN-14, TRN-15 (RFC 4253 sections 4 and 4.2)
- Preconditions: A client and a server over an in-memory stream.
- Input: A connection opened by the client.
- Expected: Each side sends `SSH-2.0-` followed by its software version, optional comments and CR LF, and accepts the
  other's line.

## TC-TRANSPORT-017 The stream passes every byte

- Clause: TRN-13 (RFC 4253 section 4)
- Preconditions: A carrier that records what it is given.
- Input: Packets whose encrypted bytes include `00`, `0a`, `0d` and `ff`.
- Expected: The peer receives the same bytes, in order, with no translation.

## TC-TRANSPORT-018 Identification length limit

- Clause: TRN-16 (RFC 4253 section 4.2)
- Preconditions: A peer that sends an identification of a chosen length, CR LF included.
- Input: Lines of 255 and 256 bytes.
- Expected: 255 is accepted. 256 ends the connection.

## TC-TRANSPORT-019 Null byte in the identification

- Clause: TRN-17 (RFC 4253 section 4.2); TRN-G4 (RFC 4253 section 4.2)
- Preconditions: None.
- Input: `SSH-2.0-peer\0x` followed by CR LF.
- Expected: The connection ends; no packet is read.

## TC-TRANSPORT-020 Control byte in the identification

- Clause: TRN-G4 (RFC 4253 section 4.2)
- Preconditions: None.
- Input: A software version holding `01` or `1b`.
- Expected: The connection ends.

## TC-TRANSPORT-021 Own identification is restricted

- Clause: TRN-18 (RFC 4253 section 4.2); GoldBull design: the refusal at configuration
- Preconditions: A client or server configured with its own software version.
- Input: Software versions holding a space, a `-`, a non-ASCII letter and a control byte, one per run; then a valid
  version with the separate comment `test build`.
- Expected: Each of the first four is refused at configuration. The last is accepted and sent with the comment after
  a space.

## TC-TRANSPORT-022 Hyphen in a peer's software version

- Clause: TRN-G4 (RFC 4253 section 4.2)
- Preconditions: None.
- Input: `SSH-2.0-peer-1.0` followed by CR LF.
- Expected: Accepted; the character rule binds only the sender.

## TC-TRANSPORT-023 Bare line feed

- Clause: TRN-G2 (RFC 4253 sections 4.2 and 5.1)
- Preconditions: None.
- Input: `SSH-2.0-peer` followed by LF alone, from a client double and from a server double.
- Expected: The connection ends; no packet is read.

## TC-TRANSPORT-024 Version 1.99 from a client

- Clause: TRN-15 (RFC 4253 sections 4.2 and 5.1); TRN-G3 (RFC 4253 sections 5 and 5.1)
- Preconditions: A client double against our server.
- Input: `SSH-1.99-peer`.
- Expected: Disconnect with PROTOCOL_VERSION_NOT_SUPPORTED.

## TC-TRANSPORT-077 Version 1.99 from a server

- Clause: TRN-15 (RFC 4253 sections 4.2 and 5.1); TRN-G2 (RFC 4253 sections 4.2 and 5.1); TRN-G3 (RFC 4253 sections 5
  and 5.1)
- Preconditions: A server double against our client.
- Input: `SSH-1.99-peer_1.0 old too`, once ended CR LF and once LF alone.
- Expected: The key exchange completes, and the exchange hash holds the line as received, without its line end.

## TC-TRANSPORT-025 Unsupported protocol versions

- Clause: TRN-15 (RFC 4253 section 4.2); TRN-G41 (RFC 4253 sections 5 and 11.1)
- Preconditions: None.
- Input: `SSH-1.5-peer`, `SSH-3.0-peer` and `SSH-2-peer`, each ending CR LF.
- Expected: The connection ends with PROTOCOL_VERSION_NOT_SUPPORTED in all three runs.

## TC-TRANSPORT-026 Lines before the identification

- Clause: TRN-19, TRN-20 (RFC 4253 section 4.2)
- Preconditions: A client and a server double.
- Input: `hello`, `ssh is fine`, then `SSH-2.0-peer_1.0`, each ending CR LF.
- Expected: The client reads the identification from the third line and continues. The first two are reported to the
  caller as text to show or drop.

## TC-TRANSPORT-027 Server pre-identification lines cannot start with SSH-

- Clause: TRN-19 (RFC 4253 section 4.2); GoldBull design: the refusal at configuration
- Preconditions: A server with a configured pre-identification message.
- Input: A message whose line starts `SSH-`.
- Expected: Configuration is refused.

## TC-TRANSPORT-028 A client that sends other text first

- Clause: TRN-14 (RFC 4253 section 4.2); GoldBull design: closing, and allocating nothing further
- Preconditions: Our server and a client double.
- Input: `GET / HTTP/1.1` followed by CR LF.
- Expected: The server closes the connection and allocates nothing further.

## TC-TRANSPORT-029 Line count cap before the identification

- Clause: TRN-G1 (RFC 4253 section 4.2); GoldBull design: the cap is applied without reading further
- Preconditions: A client with the default cap of 1024 lines.
- Input: 1023, 1024 and 1025 short lines, then the identification; then, with a configured cap of 2, 2 and 3 lines.
- Expected: 1023 and 1024 lines succeed and the 1025th ends the connection without reading further. With the cap of
  2, 2 lines succeed and the third ends the connection.

## TC-TRANSPORT-030 Line length cap before the identification

- Clause: TRN-G1 (RFC 4253 section 4.2); TRN-G28 (RFC 4253 section 4.2)
- Preconditions: A client with the default cap of 8192 bytes a line, terminator included.
- Input: Lines of 8191, 8192 and 8193 bytes, then the identification.
- Expected: The first two succeed; 8193 ends the connection.

## TC-TRANSPORT-031 Endless line before the identification

- Clause: TRN-G1 (RFC 4253 section 4.2)
- Preconditions: A server double that writes without ever sending CR LF.
- Input: An unbounded byte stream.
- Expected: The client stops at the line cap, closes, and holds no more than the cap in memory.

## TC-TRANSPORT-032 Peer text is escaped

- Clause: TRN-21 (RFC 4253 section 4.2, RFC 4251 section 9.2); TRN-82 (RFC 4253 sections 11.1 and 11.3)
- Preconditions: A client with a debug listener that writes to a log.
- Input: A DEBUG message holding `ESC [2J`, `BEL`, `U+009B`, a tab, a CR on its own, CR LF, LF and `DEL`.
- Expected: The log record holds a visible escape for each, tab, CR and LF included. Text passed to a terminal keeps
  tab and LF, turns CR LF into LF and escapes the others, the CR on its own included.

## TC-TRANSPORT-033 The packet protocol starts after the line

- Clause: TRN-22 (RFC 4253 section 4.2)
- Preconditions: A server double.
- Input: The identification and the first KEXINIT in one write; then the same bytes delivered one byte at a time.
- Expected: Both runs read the line up to its LF and decode the KEXINIT from the next byte.
