# Test cases: draft extensions and profiles

Clause ids are requirements of [the experimental requirements](../spec/experimental.md) (EXP), with the draft
revisions pinned there. Unless a case says otherwise, the package of the feature under test is added and turned on on
both sides, and every other setting has its default.

## TC-EXT-001 Server preference not installed

- Clause: EXP-1 (GoldBull design); EXP-G12 (server-algs section 11)
- Preconditions: One side with the package and one without.
- Input: Negotiate with client and server orders that differ.
- Expected: The side without it sends no indicator, and the client order decides.

## TC-EXT-002 Server order applies

- Clause: EXP-62 (server-algs section 3.1); EXP-64 (server-algs section 3.2); EXP-65 (server-algs section 4)
- Preconditions: Client and server list two ciphers and two MACs in opposite orders.
- Input: Negotiate.
- Expected: `server-algs-c` and `server-algs-s` are sent, and each of the eight algorithm lists is chosen in server
  order.

## TC-EXT-003 Indicator position and selection

- Clause: EXP-63 (server-algs section 3.1)
- Preconditions: A raw peer that puts its indicator first in `kex_algorithms`, with `first_kex_packet_follows`.
- Input: Negotiate.
- Expected: The indicator is recognised and is never the chosen method or the guess.

## TC-EXT-004 Own direction only

- Clause: EXP-62 (server-algs section 3.1); EXP-64 (server-algs section 3.2)
- Preconditions: A raw peer that sends the indicator of the other direction.
- Input: Negotiate with differing orders.
- Expected: The client order decides.

## TC-EXT-005 Indicator in one round only

- Clause: EXP-64 (server-algs section 3.2)
- Preconditions: A raw client that sends `server-algs-c` in the first KEXINIT but not at re-exchange.
- Input: Negotiate twice.
- Expected: Server order applies to the first round and client order to the second.

## TC-EXT-006 No common MAC with an AEAD cipher, and failure

- Clause: EXP-66 (server-algs section 4); TRN-G30 of [the transport requirements](../spec/transport.md) (RFC 4253
  section 7.1)
- Preconditions: Server order applies.
- Input: A negotiation that picks `AEAD_AES_256_GCM` with no other common MAC, then one with no common cipher.
- Expected: The first succeeds; the second ends with KEY_EXCHANGE_FAILED and is not retried in client order.

## TC-EXT-007 Other negotiations follow

- Clause: EXP-67 (server-algs section 7)
- Preconditions: Both indicators in the first exchange; `delay-compression` with two common names in opposite
  orders.
- Input: Complete authentication.
- Expected: The server order picks the compression, and `server-sig-algs` is the same as without the feature.

## TC-EXT-008 Guessed packet and exchange hash

- Clause: EXP-68 (server-algs section 8); EXP-69 (server-algs section 10)
- Preconditions: A client that sends a guessed packet.
- Input: Negotiate with a wrong guess.
- Expected: The guess is dropped under the normal rules and H covers both KEXINIT payloads exactly as sent.

## TC-EXT-009 Preference cannot bring in a weak algorithm

- Clause: EXP-65 (server-algs section 4)
- Preconditions: The server lists a legacy cipher first; the client does not list it.
- Input: Negotiate.
- Expected: The first cipher in server order that the client lists is chosen.

## TC-EXT-010 Host keys are not limited

- Clause: EXP-70 (server-algs section 6); EXP-71 (server-algs section 6)
- Preconditions: Rotation and server preference both on; the client lists `ecdsa-sha2-nistp256` only; the server
  also has an RSA key.
- Input: Authenticate.
- Expected: The server advertises both keys and the client accepts the advertisement.

## TC-EXT-011 Pre-authentication not installed

- Clause: EXP-1 (GoldBull design); EXP-74 (preauth sections 2.1 and 3)
- Preconditions: A client without the package, against a server with a secret set.
- Input: Connect.
- Expected: The server closes the connection without sending an SSH message.

## TC-EXT-012 Pre-authentication succeeds

- Clause: EXP-72 (preauth section 3); EXP-73 (preauth section 3); EXP-G14 (preauth section 3)
- Preconditions: The same secret on both sides.
- Input: Record both identification lines.
- Expected: The server comment starts with `C=` and 11 characters, the client comment with `R=` and the response
  computed by the test, and the connection proceeds.

## TC-EXT-013 Wrong or missing response

- Clause: EXP-74 (preauth sections 2.1 and 3)
- Preconditions: A raw client.
- Input: A wrong response, a response one character short and no comment.
- Expected: Each time the server closes the connection and sends no SSH message.

## TC-EXT-014 Fresh challenge

- Clause: EXP-72 (preauth section 3)
- Preconditions: 1000 connections.
- Input: Read the challenges, then replay one response on a new connection.
- Expected: All challenges differ and the replay is refused.

## TC-EXT-015 Encoding and client order

- Clause: EXP-73 (preauth section 3); EXP-G13 (preauth section 3); EXP-G14 (preauth section 3); EXP-G15 (preauth
  section 3)
- Preconditions: A server that delays its identification line.
- Input: Connect, with a challenge that holds `+` or `/`.
- Expected: The client sends nothing until the server line arrives, then computes the response over the 11 challenge
  characters as sent, without decoding them.

## TC-EXT-016 Secret strength and failure rate

- Clause: EXP-75 (preauth section 3); EXP-76 (preauth section 7); EXP-G26 (preauth section 3); OPS-43 of [the
  operations requirements](../spec/operations.md) (GoldBull design)
- Preconditions: A secret of 15 bytes; then default lockout with a good secret.
- Input: Start the server; then fail 10 times from one address.
- Expected: The short secret stops the start, and after 10 failures the address is locked out.

## TC-EXT-017 RFC 4716 revision not installed

- Clause: EXP-1 (GoldBull design); EXP-81 (rfc4716 draft section 3.4); EXP-G33 (RFC 4716 section 3.4, rfc4716 draft
  section 3.4)
- Preconditions: The stable key package only.
- Input: Read an RFC 4716 file whose body is a certificate blob.
- Expected: It is refused as an unsupported key type.

## TC-EXT-018 Certificate in an RFC 4716 file

- Clause: EXP-81 (rfc4716 draft section 3.4)
- Preconditions: The draft package and the certificate package.
- Input: Write a certificate to the file format and read it back.
- Expected: The blob is equal byte for byte.

## TC-EXT-019 Fingerprint under the revision

- Clause: KEY-68 of [the key requirements](../spec/keys.md) (RFC 6594 section 4.1)
- Preconditions: The draft package added.
- Input: Ask for the fingerprint of a key with no format given.
- Expected: The SHA-256 fingerprint is returned.

## TC-EXT-020 CNSA 2.0 not installed or unsupported

- Clause: EXP-1 (GoldBull design); GoldBull design: the platform check and the start failure
- Preconditions: No package; then the package on a platform without `MLDsa` support.
- Input: Select the profile.
- Expected: Without the package no such profile exists; on the platform without support the start fails and names
  what is missing.

## TC-EXT-021 Negotiated set

- Clause: EXP-82 (cnsa sections 4.1, 5.2, 5.3 and 5.4); EXP-83 (cnsa sections 5.4 and 7); EXP-G20 (cnsa section 5.4)
- Preconditions: The profile on both sides, with `AEAD_AES_256_GCM` ordered first.
- Input: Negotiate and transfer data.
- Expected: `mlkem1024-sha384`, `ssh-mldsa-87` and `AEAD_AES_256_GCM` are chosen, each first in its list, with a 16
  byte tag.

## TC-EXT-022 Profile refuses other peers

- Clause: EXP-82 (cnsa sections 4.1, 5.2, 5.3 and 5.4); TRN-G30 of [the transport
  requirements](../spec/transport.md) (RFC 4253 sections 7.1 and 11.1)
- Preconditions: A peer that offers `mlkem1024nistp384-sha384`, ECDSA and AES-CTR only.
- Input: Connect.
- Expected: KEY_EXCHANGE_FAILED.

## TC-EXT-023 Order of the two cipher names

- Clause: EXP-G18 (cnsa section 4.1); EXP-G19 (cnsa sections 4.1 and 6)
- Preconditions: A caller orders the two names each way.
- Input: Start and read the offered lists.
- Expected: Both orders start, and compression offers `none` only.

## TC-EXT-024 No reuse and no first use trust

- Clause: EXP-84 (cnsa section 5.2); EXP-85 (cnsa section 5.3)
- Preconditions: The profile; an unknown host key with a policy that would accept it.
- Input: Connect twice to a known host, then to the unknown one.
- Expected: The two exchanges share no key value, and the unknown host is refused.

## TC-EXT-025 Authentication methods

- Clause: EXP-86 (cnsa section 6); EXP-G19 (cnsa sections 4.1 and 6)
- Preconditions: A client configured with `hostbased`, `keyboard-interactive`, `publickey` and `password`.
- Input: Authenticate against a server that refuses everything.
- Expected: Only `publickey` with `ssh-mldsa-87` and `password` are sent, and no `none` request.

## TC-EXT-026 Signature list and rekey

- Clause: EXP-87 (cnsa section 6); EXP-88 (cnsa section 8)
- Preconditions: The profile on both sides.
- Input: Authenticate, then re-exchange keys with a peer that lists another cipher first.
- Expected: `server-sig-algs` holds `ssh-mldsa-87`, and the cipher names after the re-exchange are unchanged.

## TC-EXT-027 ChaCha20-Poly1305 is not shipped

- Clause: EXP-89 (chacha section 6); the ChaCha20-Poly1305 paragraph
- Preconditions: Every first party package added.
- Input: Read the offered ciphers.
- Expected: Neither `chacha20-poly1305` name appears.

## TC-EXT-028 Plugged-in two key cipher

- Clause: EXP-89 (chacha section 6); EXP-92 (chacha section 5)
- Preconditions: A consumer cipher double with a 64 byte key, its own tag and an encrypted length.
- Input: Register it on both sides and run a session.
- Expected: It receives 64 key bytes for each direction, decrypts the length with the last 32 and no MAC is
  negotiated for it.

## TC-EXT-029 Feature combined with strict key exchange

- Clause: GoldBull design: every draft feature keeps strict key exchange
- Preconditions: Server preference and pre-authentication on.
- Input: Connect.
- Expected: Strict key exchange is negotiated and applied as without them.

## TC-EXT-030 Off by default when added

- Clause: EXP-1 (GoldBull design)
- Preconditions: Every draft package referenced, none turned on.
- Input: Record the identification line, both KEXINIT messages and the messages after authentication.
- Expected: They equal those of a peer without the packages.

## TC-EXT-031 No hook, no change

- Clause: EXP-1 (GoldBull design)
- Preconditions: A transport with no extension that takes part before the packets.
- Input: Start a client and a server against a peer that stays silent.
- Expected: Each sends its line first, without a comment, and lists only its methods and the markers it listed before.

## TC-EXT-032 Server hook that does not accept

- Clause: EXP-74 (preauth sections 2.1 and 3)
- Preconditions: A server with an identification extension.
- Input: An extension that refuses, throws, never answers, blocks, or makes a comment that is too long or holds a line break.
- Expected: No SSH message is sent; only a refusal is reported as one.

## TC-EXT-033 Client waits for the server

- Clause: EXP-G15 (preauth section 3)
- Preconditions: A client with an identification extension.
- Input: A server line that is accepted, then one that is not.
- Expected: The client sends nothing before it has the server line, and nothing at all when it does not accept it.

## TC-EXT-034 One hook of a kind

- Clause: GoldBull design: the order of two is not defined
- Preconditions: Two extensions of one kind.
- Input: Start.
- Expected: The start fails.

## TC-EXT-035 Indicator that means something else

- Clause: EXP-63 (server-algs section 3.1)
- Preconditions: A preference of a consumer.
- Input: An indicator that is a marker, a registered method, empty or two names.
- Expected: The handshake ends.

## TC-EXT-036 Refused before the proof

- Clause: EXP-G48 (preauth sections 2.1 and 7)
- Preconditions: A server that turns a client away.
- Input: With and without an identification extension.
- Expected: With one the connection is closed without a byte; without one the line and the reason are sent.

## TC-EXT-037 Additions under the profile

- Clause: EXP-82 (cnsa sections 4.1, 5.2, 5.3 and 5.4); GoldBull design: a profile filters after registration
- Preconditions: The profile, turned on before and after the additions.
- Input: Add other algorithms, own implementations under the names of the profile, a restriction that allows
  everything, delayed compression with a method outside the profile and a new order of preference; add to the registry
  of the running host.
- Expected: Only the set of the profile is offered and its own implementations of it, the start names what was added,
  and the running registry takes nothing in.

## TC-EXT-038 Server order and a peer that prefers other names

- Clause: EXP-82 (cnsa sections 4.1, 5.2, 5.3 and 5.4)
- Preconditions: The profile on one side, a preference that lets the server's order decide, and a peer that lists
  other algorithms first.
- Input: Connect with the profile as client and as server.
- Expected: The set of the profile is chosen.

## TC-EXT-039 Methods the server refuses

- Clause: EXP-86 (cnsa section 6)
- Preconditions: A server with the profile, a policy that admits `none` and further methods, and methods that log in
  whoever asks.
- Input: Send `none`, `keyboard-interactive`, `hostbased`, `publickey-kem` and `publickey` with an ECDSA key.
- Expected: Each is refused and no method or verifier is asked.

## TC-EXT-040 A later exchange that would change a cipher

- Clause: EXP-88 (cnsa section 8)
- Preconditions: A connection of the profile with a peer that then no longer lists the cipher in use.
- Input: The peer re-exchanges keys.
- Expected: The connection ends with KEY_EXCHANGE_FAILED.

## TC-EXT-041 Pre-authentication on both sides of one application

- Clause: EXP-74 (preauth sections 2.1 and 3); GoldBull design: a client and a server of one name keep their own side
- Preconditions: A client and a server of one name in one container, each with pre-authentication and a secret of its
  own, registered in both orders.
- Input: Connect to its server without a secret, with the client's secret and with the server's; connect its client to a
  server that asks for the client's secret.
- Expected: Its server takes the peer with the server's secret only and sends the others no SSH message, and its client
  proves itself with the client's secret.

## TC-EXT-042 Pre-authentication on one side of one application

- Clause: GoldBull design: a client and a server of one name keep their own side
- Preconditions: A client and a server of one name, pre-authentication on one of them, registered in both orders.
- Input: Connect with the other side.
- Expected: The other side works as without the extension, and the side with it asks for or gives the proof.

## TC-EXT-043 Server preference on one side of one application

- Clause: EXP-72 (server-algs sections 3 and 4); GoldBull design: a client and a server of one name keep their own side
- Preconditions: A client and a server of one name, the preference on one of them, registered in both orders.
- Input: Read the key exchange names each side sends.
- Expected: Only the side that turned it on sends its indicator.

## TC-EXT-044 The sample's two names

- Clause: EXP-89 (chacha section 6); chacha section 1: the two names are one algorithm
- Preconditions: The cipher sample registered on both sides.
- Input: Run a session with `chacha20-poly1305` preferred, then with `chacha20-poly1305@openssh.com` preferred.
- Expected: Each session negotiates the preferred name in both directions and carries a request.
