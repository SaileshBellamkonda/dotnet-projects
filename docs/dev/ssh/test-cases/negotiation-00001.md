# Test cases: algorithm negotiation

Clause ids are requirements and gaps of [the transport requirements](../spec/transport.md) and, where they start with
ALG, of [the algorithm requirements](../spec/algorithms.md). Unless a case says otherwise, the peer is a test double
that sends a KEXINIT built by the test, and a "disconnect with X" expects SSH_MSG_DISCONNECT with reason X. The names
`a`, `b` and `c` stand for algorithms registered by the test as `a@example.com` and so on.

## TC-NEG-001 KEXINIT fields

- Clause: TRN-38 (RFC 4253 section 7.1)
- Preconditions: A new connection.
- Input: Our KEXINIT.
- Expected: Message 20, 16 cookie bytes, the ten name-lists in order, `first_kex_packet_follows`, a uint32 of 0, and
  nothing more.

## TC-NEG-002 Fresh cookie

- Clause: TRN-38 (RFC 4253 section 7.1)
- Preconditions: A connection that re-exchanges twice.
- Input: Three KEXINIT messages of one side.
- Expected: The three cookies differ.

## TC-NEG-003 Preference order

- Clause: TRN-39 (RFC 4253 section 7.1)
- Preconditions: A configured order of `b`, `a`.
- Input: Our KEXINIT.
- Expected: The lists carry `b` first and `a` second.

## TC-NEG-004 Empty algorithm lists

- Clause: TRN-40 (RFC 4253 section 7.1); TRN-G14 (RFC 4253 section 7.1)
- Preconditions: None.
- Input: A KEXINIT with one of the eight algorithm lists empty, each in turn.
- Expected: Disconnect with PROTOCOL_ERROR.

## TC-NEG-005 Language lists

- Clause: TRN-40, TRN-48 (RFC 4253 section 7.1); TRN-G14 (RFC 4253 section 7.1)
- Preconditions: None.
- Input: Both language lists empty, and then `en-US,fr`.
- Expected: Both are accepted and have no effect.

## TC-NEG-006 Same preferred method

- Clause: TRN-41 (RFC 4253 section 7.1)
- Preconditions: Client and server both list `a` first.
- Input: Negotiation.
- Expected: `a` is chosen.

## TC-NEG-007 Different preferences

- Clause: TRN-42 (RFC 4253 section 7.1)
- Preconditions: Client `b,a,c`, server `c,a,b`.
- Input: Negotiation, with the client's and server's roles swapped in a second run.
- Expected: The first client entry the server lists, `b`, then `c` in the swapped run.

## TC-NEG-008 Host key need not met

- Clause: TRN-42 (RFC 4253 section 7.1); TRN-47 (RFC 4253 section 7.1)
- Preconditions: Method `a` declares it needs an encryption-capable host key, method `b` a signing one; only signing
  host keys are shared.
- Input: Client `a,b`, server `a,b`.
- Expected: `b` is chosen.

## TC-NEG-009 Host key algorithm follows the method

- Clause: TRN-43 (RFC 4253 section 7.1)
- Preconditions: A method needing a signing key; the client lists an encryption-only algorithm first.
- Input: Host key lists with both on each side.
- Expected: The first client entry the server lists that can sign.

## TC-NEG-010 Ciphers, MACs and compression per direction

- Clause: TRN-44 (RFC 4253 section 7.1); TRN-31 (RFC 4253 sections 6.2 to 6.4)
- Preconditions: Different lists for each direction.
- Input: Client prefers `b` outbound and `a` inbound; server supports both.
- Expected: Each direction and category takes the first client entry the server lists.

## TC-NEG-011 No common method

- Clause: TRN-45 (RFC 4253 section 7.1); TRN-G30 (RFC 4253 sections 7.1 and 11.1)
- Preconditions: Disjoint key exchange lists.
- Input: KEXINIT.
- Expected: Disconnect with KEY_EXCHANGE_FAILED. Nothing is derived.

## TC-NEG-012 No common algorithm in another category

- Clause: TRN-45 (RFC 4253 section 7.1); TRN-G30 (RFC 4253 sections 7.1 and 11.1)
- Preconditions: Common method, one disjoint category at a time: host key, cipher, MAC and compression.
- Input: KEXINIT for each category and direction.
- Expected: Disconnect with KEY_EXCHANGE_FAILED for each.

## TC-NEG-013 `none` only if listed

- Clause: TRN-46 (RFC 4253 section 7.1); TRN-G30 (RFC 4253 sections 7.1 and 11.1)
- Preconditions: The server lists `zlib` only for compression and the client `none` only.
- Input: KEXINIT.
- Expected: Negotiation fails with KEY_EXCHANGE_FAILED; `none` is not substituted. It is chosen only when both list
  it.

## TC-NEG-014 Capability must be declared

- Clause: TRN-47 (RFC 4253 section 7.1); GoldBull design: the refusal at start
- Preconditions: A consumer registers a host key algorithm that declares neither signing nor encryption, and a method
  that states no host key need.
- Input: Host start.
- Expected: Each stops the host at start with a finding that names it.

## TC-NEG-015 Guess flag

- Clause: TRN-49 (RFC 4253 section 7.1)
- Preconditions: Our default client.
- Input: The first flight, with and without a guessed packet.
- Expected: `first_kex_packet_follows` is true exactly when a key exchange packet follows.

## TC-NEG-016 Right guess is used

- Clause: TRN-50, TRN-51 (RFC 4253 section 7)
- Preconditions: Both sides prefer the same method and host key algorithm.
- Input: The client sends KEXINIT with `first_kex_packet_follows` and then its first exchange message.
- Expected: The server answers that message as the first of the exchange. The client sends no second copy of it; its
  next packet is NEWKEYS.

## TC-NEG-017 Wrong guess by method

- Clause: TRN-50, TRN-52 (RFC 4253 sections 7 and 7.1)
- Preconditions: The preferred methods differ; negotiation picks another method.
- Input: The flag and a packet for the guessed method, then the correct packet.
- Expected: The first packet is discarded silently, the second is processed, and the exchange completes.

## TC-NEG-018 Wrong guess by host key algorithm

- Clause: TRN-50, TRN-52 (RFC 4253 sections 7 and 7.1)
- Preconditions: Same preferred method, different preferred host key algorithm.
- Input: The flag and a guessed packet, then the correct packet.
- Expected: The guessed packet is discarded even though the method matches, the correct one is processed and the
  exchange completes.

## TC-NEG-019 Guess flag with no packet

- Clause: TRN-49 (RFC 4253 section 7.1); TRN-G37 (RFC 4253 section 7)
- Preconditions: Identification is complete and the peer's KEXINIT carries a right guess flag.
- Input: Nothing after the KEXINIT.
- Expected: At the handshake timeout of 30 seconds, and not before, a disconnect with KEY_EXCHANGE_FAILED.

## TC-NEG-020 Default order by strength

- Clause: TRN-53 (RFC 4251 section 9.3.8); ALG-G13 (RFC 9142 section 3); TRN-G36 (RFC 4251 section 9.3.8, RFC 10042)
- Preconditions: Default client and server with every built-in method available.
- Input: The offered `kex_algorithms`.
- Expected: The list is, in order, `mlkem1024nistp384-sha384`, `mlkem768nistp256-sha256`, `ecdh-sha2-nistp521`,
  `ecdh-sha2-nistp384`, `ecdh-sha2-nistp256`, apart from markers. The hybrids lead even where a plain curve is
  stronger on classical strength alone.

## TC-NEG-021 Default lists hold nothing weak

- Clause: ALG-2 (RFC 9142 sections 1.1 and 3.4); ALG-3 (RFC 9142 section 3)
- Preconditions: Default client and server.
- Input: Every default list.
- Expected: None of these appears: `diffie-hellman-group14-sha1`, `diffie-hellman-group1-sha1`,
  `diffie-hellman-group-exchange-sha1`, `rsa1024-sha1`, `rsa2048-sha256`, `ssh-rsa`, `ssh-dss`, the `arcfour` names,
  `none` as a cipher or MAC, `3des-cbc`, the `aes*-cbc` names, `aes128-gcm` and `aes256-gcm`, `hmac-sha1`,
  `hmac-sha1-96`, `hmac-md5`, `hmac-md5-96`, `zlib` and `zlib@openssh.com`.

## TC-NEG-022 A SHA-1 method a consumer adds

- Clause: ALG-2 (RFC 9142 sections 1.1 and 3.4)
- Preconditions: A consumer registers a SHA-1 method.
- Input: Our KEXINIT.
- Expected: The method is last in `kex_algorithms`.

## TC-NEG-023 Malformed name-lists

- Clause: TRN-G15 (RFC 4251 section 5, RFC 4253 section 7.1); TRN-8, TRN-10 (RFC 4251 sections 5 and 6)
- Preconditions: None.
- Input: A list holding an empty name, a space, a `00` byte and a byte above `7f`, one at a time.
- Expected: Disconnect with PROTOCOL_ERROR.

## TC-NEG-024 Long and unknown names are skipped

- Clause: TRN-G15 (RFC 4251 section 5, RFC 4253 section 7.1)
- Preconditions: Both lists also hold `a`.
- Input: A list with an unknown name of 1000 characters and an unknown `x@example.com` before `a`.
- Expected: Unknown names are skipped and `a` is chosen.

## TC-NEG-025 Repeated names

- Clause: TRN-G15 (RFC 4251 section 5, RFC 4253 section 7.1)
- Preconditions: None.
- Input: `a,a,b` against `b,a`.
- Expected: The repeat is ignored and `a` is chosen.

## TC-NEG-026 Very large name-lists

- Clause: TRN-29 (RFC 4253 section 6.1); TRN-G15 (RFC 4251 section 5, RFC 4253 section 7.1); GoldBull design: the
  time bound and the linear work
- Preconditions: Default packet limit.
- Input: A KEXINIT of the largest allowed size whose lists hold tens of thousands of unknown names before `a`.
- Expected: Negotiation chooses `a` within 1 second, and twice as many names take no more than about twice as long.

## TC-NEG-027 Reserved field

- Clause: TRN-G16 (RFC 4253 section 7.1)
- Preconditions: None.
- Input: A KEXINIT whose reserved uint32 is `0xffffffff`, then a full exchange.
- Expected: The value is ignored, and the exchange hash is computed over the payload as received, so the signature
  verifies.

## TC-NEG-028 Trailing bytes

- Clause: TRN-G16 (RFC 4253 section 7.1)
- Preconditions: None.
- Input: A KEXINIT with one extra byte after the reserved field.
- Expected: Disconnect with PROTOCOL_ERROR.

## TC-NEG-029 Truncated KEXINIT

- Clause: TRN-38 (RFC 4253 section 7.1); TRN-G6 (RFC 4253 section 6)
- Preconditions: None.
- Input: A KEXINIT cut inside the cookie, inside a list and before the flag.
- Expected: Disconnect with PROTOCOL_ERROR in each case, with no unhandled exception.

## TC-NEG-030 Plugged-in algorithms negotiate like built-ins

- Clause: TRN-12 (RFC 4251 section 6); TRN-41, TRN-44 (RFC 4253 section 7.1); TRN-G30 (RFC 4253 sections 7.1 and
  11.1)
- Preconditions: A consumer registers a method and a cipher with private names on both sides, ahead of the built-ins.
- Input: One connection with both on both sides; one with them removed on one side and another common entry; one
  with them removed and nothing else in common.
- Expected: The first chooses the private names, the second the next common entry, and the third disconnects with
  KEY_EXCHANGE_FAILED.

## TC-NEG-031 Removed built-ins

- Clause: TRN-40 (RFC 4253 section 7.1); TRN-45 (RFC 4253 section 7.1); GoldBull design: the refusal at start
- Preconditions: A configuration that removes every algorithm of one category.
- Input: Host start.
- Expected: The host stops at start, because an empty list could not be sent.
