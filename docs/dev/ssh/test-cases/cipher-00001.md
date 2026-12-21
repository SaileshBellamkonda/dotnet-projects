# Test cases: ciphers

Clause ids are requirements of [the algorithm requirements](../spec/algorithms.md) (ALG),
[the transport requirements](../spec/transport.md) (TRN) and [the experimental requirements](../spec/experimental.md)
(EXP). Unless a case says otherwise, keys and IVs are derived by the test, the peer is a test double and a
"disconnect with X" expects SSH_MSG_DISCONNECT with reason X. Where a case names a published vector set, the vectors
are loaded from data files in the test project. The CNSA profile is RFC 9212.

## TC-CIPHER-001 Default ciphers

- Clause: The cipher table of the algorithm requirements, status modern (RFC 5647 section 6; RFC 4344 section 4)
- Preconditions: Default registration.
- Input: The offered cipher lists.
- Expected: `AEAD_AES_128_GCM`, `AEAD_AES_256_GCM`, `aes128-ctr`, `aes192-ctr` and `aes256-ctr`, and nothing marked
  legacy, experimental or forbidden.

## TC-CIPHER-002 Legacy ciphers are off

- Clause: ALG-38, ALG-39 (RFC 4253 section 6.3); ALG-G2 (RFC 4253 sections 6.3 to 6.6); TRN-G30 (RFC 4253 sections
  7.1 and 11.1)
- Preconditions: The legacy package not added; a peer offering only `aes128-cbc` and `3des-cbc`.
- Input: Negotiation.
- Expected: Neither is offered and negotiation fails with KEY_EXCHANGE_FAILED.

## TC-CIPHER-003 Forbidden and unoffered ciphers

- Clause: ALG-35 (RFC 8758 section 2); ALG-G4 (RFC 4344 section 4)
- Preconditions: All our packages added.
- Input: The registered cipher names.
- Expected: These are absent: `arcfour`, `arcfour128`, `arcfour256`, `none`, `3des-ctr`, `blowfish-cbc`,
  `blowfish-ctr`, `twofish-cbc`, `twofish128-cbc`, `twofish192-cbc`, `twofish256-cbc`, `twofish128-ctr`,
  `twofish192-ctr`, `twofish256-ctr`, `serpent128-cbc`, `serpent192-cbc`, `serpent256-cbc`, `serpent128-ctr`,
  `serpent192-ctr`, `serpent256-ctr`, `idea-cbc`, `idea-ctr`, `cast128-cbc`, `cast128-ctr`, `chacha20-poly1305` and
  `chacha20-poly1305@openssh.com`.

## TC-CIPHER-004 Forbidden cipher offered by a peer

- Clause: ALG-35 (RFC 8758 section 2); TRN-46 (RFC 4253 section 7.1); TRN-G30 (RFC 4253 sections 7.1 and 11.1)
- Preconditions: A peer that offers only `arcfour` and `none`.
- Input: KEXINIT.
- Expected: Disconnect with KEY_EXCHANGE_FAILED; no data is sent in clear.

## TC-CIPHER-005 CTR counter start

- Clause: ALG-36 (RFC 4344 section 4)
- Preconditions: AES-CTR with 128, 192 and 256 bit keys.
- Input: The CTR examples of NIST SP 800-38A appendix F.5.
- Expected: The published ciphertext. The counter starts at the IV as a big-endian integer.

## TC-CIPHER-006 CTR counter wrap

- Clause: ALG-37 (RFC 4344 section 4)
- Preconditions: An IV of all `ff`.
- Input: Two blocks of plaintext.
- Expected: The second keystream block is the encryption of an all-zero counter, computed by the test with .NET AES.

## TC-CIPHER-007 CTR across packets

- Clause: ALG-37 (RFC 4344 section 4); TRN-33 (RFC 4253 section 6.3)
- Preconditions: An AES-CTR direction.
- Input: Several packets of different sizes, then the same bytes as one buffer.
- Expected: The counter carries over and the two results are equal. The counter is never sent.

## TC-CIPHER-008 CBC chaining

- Clause: ALG-38 (RFC 4253 section 6.3); TRN-33 (RFC 4253 section 6.3)
- Preconditions: The legacy package with `aes256-cbc`.
- Input: Two packets.
- Expected: The second uses the last ciphertext block of the first as its IV. CBC matches NIST SP 800-38A F.2.

## TC-CIPHER-009 3DES form

- Clause: ALG-39 (RFC 4253 section 6.3)
- Preconditions: The legacy package with `3des-cbc` and a 24-byte key.
- Input: A block.
- Expected: Encrypt, decrypt, encrypt with the three 8-byte keys, matching .NET `TripleDES`.

## TC-CIPHER-010 Ignore before CBC data

- Clause: TRN-88 (RFC 4251 section 9.3.1)
- Preconditions: A CBC cipher where the next IV may already be visible to an observer.
- Input: Channel data.
- Expected: An IGNORE packet goes before it. With CTR or GCM none is added.

## TC-CIPHER-011 Block alignment

- Clause: TRN-24, TRN-26 (RFC 4253 section 6)
- Preconditions: AES-CTR.
- Input: Payloads of 1 to 64 bytes.
- Expected: Each packet is a multiple of 16 and at least 16 bytes before the MAC.

## TC-CIPHER-012 Directions are independent

- Clause: TRN-31 (RFC 4253 sections 6.2 to 6.4); TRN-86 (RFC 4251 section 4.3)
- Preconditions: Configuration that puts `aes128-ctr` first client to server and `aes256-ctr` first server to
  client.
- Input: Traffic both ways.
- Expected: Each direction negotiates its configured first choice and uses its own key, IV and counter.

## TC-CIPHER-013 Whole packet encrypted

- Clause: TRN-32 (RFC 4253 section 6.3)
- Preconditions: A CTR or CBC cipher.
- Input: A packet with a recognisable payload.
- Expected: The length, padding length, payload and padding are all unreadable on the wire; only the MAC follows.

## TC-CIPHER-014 Wrong key

- Clause: TRN-32 (RFC 4253 section 6.3); TRN-G6 (RFC 4253 section 6)
- Preconditions: A peer whose receive key differs by one bit.
- Input: One encrypted packet.
- Expected: A disconnect with MAC_ERROR and no plaintext released.

## TC-CIPHER-015 `none` is for debugging

- Clause: TRN-87 (RFC 4251 sections 9.3.1 and 9.3.2)
- Preconditions: A consumer plugs in a `none` cipher and a `none` MAC.
- Input: A connection.
- Expected: A warning is logged when a MAC of `none` is in effect.

## TC-CIPHER-016 AES-GCM packet layout

- Clause: ALG-40, ALG-41, ALG-42 (RFC 5647 sections 5.2, 6.3, 7.2 and 7.3); TRN-24 (RFC 5647 section 7.2)
- Preconditions: `AEAD_AES_128_GCM` and `AEAD_AES_256_GCM`.
- Input: Payloads of 1 to 48 bytes.
- Expected: The 4-byte length is clear and authenticated as associated data, padding length, payload and padding are
  encrypted with a total that is a multiple of 16, and a full 16-byte tag sits in the MAC field.

## TC-CIPHER-017 AES-GCM known answers

- Clause: ALG-40, ALG-42 (RFC 5647 sections 5.2 and 7.3)
- Preconditions: The AES-GCM vector files of NIST ACVP-Server.
- Input: Encrypt and decrypt through the cipher, with the associated data and tag length the vector gives.
- Expected: Encryption gives the published ciphertext and tag. A decryption vector marked as passing gives the
  plaintext; one marked as failing is rejected with no plaintext.

## TC-CIPHER-018 AES-GCM key derivation

- Clause: ALG-43 (RFC 5647 section 5.1)
- Preconditions: A negotiated AES-GCM cipher in both directions.
- Input: Derived material.
- Expected: A 12-byte IV from letters `A` and `B`, the key from `C` and `D`, and no MAC key is derived or used.

## TC-CIPHER-019 Invocation counter

- Clause: ALG-44 (RFC 5647 section 7.1, RFC 9212 section 8.1); ALG-45 (RFC 5647 section 4.1); ALG-G12 (RFC 5647
  section 7.1)
- Preconditions: A derived IV whose low 64 bits are all ones.
- Input: Two packets.
- Expected: The second uses a counter of zero with the fixed 4 bytes unchanged. No IV value is used twice: a repeat
  would need 2^64 packets, and rekeying comes long before.

## TC-CIPHER-020 Tag failure releases nothing

- Clause: ALG-46 (RFC 5647 section 4.2); TRN-G9 (RFC 4253 section 6.4, RFC 4251 section 9.3.3); TRN-G6 (RFC 4253
  section 6)
- Preconditions: An AES-GCM direction.
- Input: A packet with one bit flipped in the length, the ciphertext or the tag, one per run.
- Expected: No plaintext reaches the caller and the connection ends with MAC_ERROR. The one exception is a flipped
  length bit that leaves the clear length invalid, which needs no decryption to find and gives PROTOCOL_ERROR.

## TC-CIPHER-021 Truncated tag

- Clause: ALG-42, ALG-46 (RFC 5647 sections 4.2 and 5.2); TRN-G9 (RFC 4253 section 6.4, RFC 4251 section 9.3.3)
- Preconditions: An AES-GCM direction.
- Input: A stream that ends inside the tag, then one that offers 12 tag bytes followed by the next packet.
- Expected: The first ends as connection lost. The second gives a disconnect with MAC_ERROR. No plaintext is
  released.

## TC-CIPHER-022 GCM names stay in cipher lists

- Clause: ALG-47 (draft-miller-sshm-aes-gcm-01 section 2)
- Preconditions: The experimental GCM names added.
- Input: Our KEXINIT.
- Expected: `aes128-gcm`, `aes256-gcm` and the `@openssh.com` forms appear in the cipher lists and in no MAC list.

## TC-CIPHER-023 MAC negotiation skipped

- Clause: ALG-48 (draft-miller-sshm-aes-gcm-01 section 2, ALG-G16)
- Preconditions: A negotiated `aes256-gcm` and MAC lists with nothing in common.
- Input: KEXINIT for one direction and then both.
- Expected: The connection succeeds without a MAC, whether the GCM name was first or later in the lists.

## TC-CIPHER-024 AEAD_AES names choose both or neither

- Clause: ALG-49 (RFC 5647 section 5.1); TRN-G30 (RFC 4253 sections 7.1 and 11.1)
- Preconditions: A peer lists `AEAD_AES_256_GCM` as a cipher but a different MAC, and the reverse.
- Input: KEXINIT.
- Expected: Disconnect with KEY_EXCHANGE_FAILED. Both lists picking the same name succeed.

## TC-CIPHER-025 The `@openssh.com` names

- Clause: ALG-G11 (RFC 5647 section 5.1, draft-miller-sshm-aes-gcm-01 section 2)
- Preconditions: The experimental names added.
- Input: A connection with each.
- Expected: Each name is negotiated, its packets have the layout of TC-CIPHER-016 and the MAC lists are ignored as
  in TC-CIPHER-023.

## TC-CIPHER-026 Experimental GCM names are off

- Clause: ALG-47 (draft-miller-sshm-aes-gcm-01 section 2); TRN-G30 (RFC 4253 sections 7.1 and 11.1)
- Preconditions: The experimental names not added; a peer offering only them.
- Input: Negotiation.
- Expected: Negotiation fails with KEY_EXCHANGE_FAILED; `AEAD_AES_*_GCM` are unaffected by the opt-in.

## TC-CIPHER-027 A plugged-in cipher declares its shape

- Clause: ALG-G14 (draft-ietf-sshm-chacha20-poly1305-04 sections 6 and 7); EXP-90, EXP-91, EXP-92 (the same draft,
  sections 5 to 7); ALG-75 (ALG-G14); the ChaCha20-Poly1305 list after ALG-75 (draft-ietf-sshm-chacha20-poly1305-04
  sections 5 to 7); GoldBull design: the test cipher
- Preconditions: A test cipher that declares 64 bytes of key, no IV, a separately encrypted length, a 16-byte tag,
  that it replaces the MAC, and that the length does not count toward alignment.
- Input: A connection that negotiates it, with traffic both ways.
- Expected: It gets 64 derived bytes, the sequence number of each packet, the length bytes alone before the rest
  arrives, and no MAC is negotiated.

## TC-CIPHER-028 Plugged-in cipher with strict key exchange

- Clause: EXP-93 (draft-ietf-sshm-chacha20-poly1305-04 section 10); GoldBull design: reporting the removal at start
- Preconditions: The test cipher of TC-CIPHER-027 is registered.
- Input: A connection with a peer that supports strict key exchange; then a configuration that also removes strict
  key exchange.
- Expected: The connection uses strict key exchange together with the cipher. The second configuration is reported
  at start.

## TC-CIPHER-029 A cipher that declares nothing

- Clause: ALG-G14 (draft-ietf-sshm-chacha20-poly1305-04 sections 6 and 7); TRN-72 (RFC 4344 section 3.2); ALG-75
  (ALG-G14); GoldBull design: the refusal at start
- Preconditions: A consumer cipher with no key length, block size or tag length.
- Input: Host start.
- Expected: The host stops at start.

## TC-CIPHER-030 CNSA key exchange

- Clause: ALG-58, ALG-66 (RFC 9212 section 5); ALG-G1 (RFC 9142 sections 3.2.2 and 4); ALG-G17 (RFC 9212 section 5);
  TRN-G30 (RFC 4253 sections 7.1 and 11.1)
- Preconditions: The CNSA profile on.
- Input: Our lists. Run 1: a peer offering `ecdh-sha2-nistp256`, `diffie-hellman-group14-sha256` and hybrids only.
  Run 2: a plugged-in `diffie-hellman-group16-sha512` is added on our side and the peer offers only that.
- Expected: Of the three methods the profile allows, we offer only `ecdh-sha2-nistp384` without a plug-in, since
  finite-field groups are not available. Run 1 ends in KEY_EXCHANGE_FAILED. In run 2 the profile keeps the
  plugged-in method and it is negotiated.

## TC-CIPHER-031 CNSA host and user keys

- Clause: ALG-59, ALG-60, ALG-62 (RFC 9212 sections 5, 7.1 and 7.2)
- Preconditions: The profile on.
- Input: nistp256 and nistp521 ECDSA keys, RSA of 2048, 3072 and 4096 bits, and a host key not yet in the store.
- Expected: Only `ecdsa-sha2-nistp384` and `rsa-sha2-512` with 3072 or 4096 bits are accepted, and there is no trust
  on first use.

## TC-CIPHER-032 CNSA ciphers and MACs

- Clause: ALG-61 (RFC 9212 section 5); TRN-G30 (RFC 4253 sections 7.1 and 11.1)
- Preconditions: The profile on, without and with the experimental opt-in.
- Input: Our lists and a peer offering AES-CTR with HMAC.
- Expected: `AEAD_AES_256_GCM` as cipher and MAC, or with the opt-in `aes256-gcm@openssh.com` and no MAC. The peer
  disconnects with KEY_EXCHANGE_FAILED.

## TC-CIPHER-033 CNSA rekey and secrets

- Clause: ALG-63, ALG-64 (RFC 9212 sections 6 and 9); TRN-G30 (RFC 4253 sections 7.1 and 11.1)
- Preconditions: The profile on, and a peer whose rekey KEXINIT offers only another cipher.
- Input: A rekey.
- Expected: Negotiation fails with KEY_EXCHANGE_FAILED; the cipher does not change. Ephemeral keys are new and
  disposed after use.

## TC-CIPHER-034 CNSA authentication methods

- Clause: ALG-65 (RFC 9212 section 7.2)
- Preconditions: The profile on.
- Input: A client with keyboard-interactive and host-based configured, and a server with them enabled.
- Expected: Only `publickey` and `password` are offered and used, and the client sends no `none` request.

## TC-CIPHER-035 Profile refusal when configured wrong

- Clause: ALG-58, ALG-61 (RFC 9212 section 5); GoldBull design: the refusal at start
- Preconditions: The profile with an algorithm outside it added back by configuration.
- Input: Host start.
- Expected: The host stops at start.

## TC-CIPHER-036 New keys start a new IV

- Clause: ALG-43 (RFC 5647 section 5.1); ALG-45 (RFC 5647 section 4.1, RFC 9212 section 8.1)
- Preconditions: An AES-GCM direction with packets already sent.
- Input: A rekey.
- Expected: The first packet after NEWKEYS uses the IV derived by the new exchange, under the new key.
