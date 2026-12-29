# Test cases: ML-DSA, composite keys, ML-KEM and KEM authentication

Clause ids are requirements of [the experimental requirements](../spec/experimental.md) (EXP), with the draft
revisions pinned there, and [the authentication requirements](../spec/authentication.md) (AUT). Unless a case says
otherwise, the feature under test is added and turned on on both sides and the platform reports `MLDsa.IsSupported`
or `MLKem.IsSupported` as true; cases that need them are skipped with a reason elsewhere. From TC-PQ-024 on, the
cases are about KEM user authentication: time is controlled and the server authorizes the ML-KEM-768 key of `alice`.

## TC-PQ-001 Not installed

- Clause: EXP-1 (GoldBull design); TRN-G30 of [the transport requirements](../spec/transport.md) (RFC 4253 sections
  7.1 and 11.1)
- Preconditions: Peers without the draft packages.
- Input: Read the offered algorithms and offer a raw `ssh-mldsa-65` host key, composite key and `mlkem768-sha256`.
- Expected: No such name is offered, and a peer with only those gets KEY_EXCHANGE_FAILED.

## TC-PQ-002 Platform without support

- Clause: the ML-DSA paragraph; the ML-KEM message paragraph (mlkem section 3.1); GoldBull design: the start reports
  them as unavailable
- Preconditions: A platform double reporting both support flags as false.
- Input: Turn the features on and read the offered names.
- Expected: The names are not offered and the start reports them as unavailable.

## TC-PQ-003 ML-DSA sizes and round trip

- Clause: the ML-DSA paragraph; EXP-33 (mldsa sections 6 and 8); EXP-35 (mldsa section 3)
- Preconditions: Keys for `ssh-mldsa-44`, `ssh-mldsa-65` and `ssh-mldsa-87`.
- Input: Use each as a host key and a user key.
- Expected: Public keys are 1312, 1952 and 2592 bytes, signatures 2420, 3309 and 4627 bytes, and each connection
  authenticates.

## TC-PQ-004 Empty context

- Clause: EXP-33 (mldsa sections 6 and 8)
- Preconditions: An `ssh-mldsa-65` key.
- Input: A signature made with a context of one byte, verified by the library.
- Expected: Rejected.

## TC-PQ-005 Wrong signature length

- Clause: EXP-34 (mldsa section 8)
- Preconditions: A verifier double that counts platform calls.
- Input: Signatures of 3308 and 3310 bytes for `ssh-mldsa-65`.
- Expected: Both are rejected and the platform verify is never called.

## TC-PQ-006 Wrong public key length

- Clause: the ML-DSA paragraph; GoldBull design
- Preconditions: A raw peer.
- Input: An `ssh-mldsa-87` blob with 2591 and with 2593 key bytes, and one with trailing bytes.
- Expected: Each is refused as a malformed key.

## TC-PQ-007 Seed form

- Clause: EXP-36 (mldsa section 5)
- Preconditions: A generated key.
- Input: Write it to a key file and read it back.
- Expected: The stored private part is the 32 byte seed and the key signs as before.

## TC-PQ-008 No SSHFP record

- Clause: the SSHFP paragraph (mldsa section 9)
- Preconditions: An `ssh-mldsa-65` host key and the SSHFP writer.
- Input: Ask for its records.
- Expected: No record is written and the key is reported as having no assigned number.

## TC-PQ-009 Composite key layout

- Clause: EXP-37 (composite sections 4.1.2.1 and 4.1.3); EXP-G8 (composite sections 4.1 and 4.1.2.1)
- Preconditions: A `ssh-mldsa87-p384` key.
- Input: Encode the public key.
- Expected: The composite value is 2693 bytes: 2592 bytes of ML-DSA-87 key, then `string Q` of 97 bytes.

## TC-PQ-010 Composite private key

- Clause: EXP-38 (composite sections 4.1.2.2 and 4.1.4)
- Preconditions: A composite key.
- Input: Send it to the agent of this library.
- Expected: The request holds name, public value and private value, the last being the 32 byte seed then `mpint d`.

## TC-PQ-011 Composite signed bytes

- Clause: EXP-39 (composite sections 4.2.1 and 4.2.2); EXP-40 (composite section 4.2.2.2; lamps section 6); EXP-G9
  (composite section 4.2.2.2)
- Preconditions: A signature over a fixed message.
- Input: Build M' in the test and verify both parts with the platform classes.
- Expected: ML-DSA-87 verifies over M' with the label as context, and ECDSA P-384 verifies over M' with SHA-384.

## TC-PQ-012 Composite signature layout

- Clause: EXP-41 (composite sections 4.2.2.2 and 4.2.2.3)
- Preconditions: A composite signature.
- Input: Decode it.
- Expected: The name, then one string holding 4627 bytes, `mpint r` and `mpint s` and nothing more.

## TC-PQ-013 ML-DSA half fails

- Clause: EXP-42 (composite section 4.2.2.4)
- Preconditions: A valid composite signature.
- Input: One byte changed in the ML-DSA part.
- Expected: The signature is rejected.

## TC-PQ-014 ECDSA half fails

- Clause: EXP-42 (composite section 4.2.2.4)
- Preconditions: A valid composite signature.
- Input: `r` changed; then the ECDSA part taken from a signature over another message.
- Expected: Each is rejected.

## TC-PQ-015 Composite lengths

- Clause: EXP-37 (composite sections 4.1.2.1 and 4.1.3); EXP-41 (composite sections 4.2.2.2 and 4.2.2.3); GoldBull
  design
- Preconditions: A raw peer.
- Input: Key values of 2692 and 2694 bytes; signatures of 4626 bytes, with trailing bytes and with a negative `r`.
- Expected: Each is rejected as malformed.

## TC-PQ-016 Component keys are separate

- Clause: EXP-43 (composite section 7)
- Preconditions: Key generation.
- Input: Generate two composite keys and one plain ML-DSA-87 key, and look for a way to build a composite from an
  existing key.
- Expected: No component repeats and the public API has no such constructor.

## TC-PQ-017 Signature bytes are not identifiers

- Clause: EXP-44 (composite section 7); EXP-G31 (composite section 7)
- Preconditions: An audit sink.
- Input: Authenticate twice with one composite key.
- Expected: The events identify the key by fingerprint and hold no signature bytes.

## TC-PQ-018 Composite certificate

- Clause: EXP-45 (composite section 5)
- Preconditions: The certificate and composite packages.
- Input: Issue a `ssh-mldsa87-p384-cert` and authenticate with it.
- Expected: The composite key is one string after the nonce, and authentication succeeds.

## TC-PQ-019 ML-KEM exchange

- Clause: EXP-48 (mlkem section 3); EXP-49 (mlkem sections 3 and 3.1); EXP-G10 (mlkem section 3)
- Preconditions: Each of `mlkem512-sha256`, `mlkem768-sha256` and `mlkem1024-sha384` in turn.
- Input: Run the exchange with fixed traffic and compute H and the keys in the test.
- Expected: Both sides agree with the test, with `K_PQ` encoded as a string in H and in the derivation.

## TC-PQ-020 Bad encapsulation key

- Clause: EXP-46 (mlkem section 3)
- Preconditions: A raw client.
- Input: `C_INIT` one byte short, one byte long and one that fails the FIPS 203 modulus check.
- Expected: Each gets DISCONNECT KEY_EXCHANGE_FAILED before anything is encapsulated.

## TC-PQ-021 Bad ciphertext

- Clause: EXP-47 (mlkem section 3)
- Preconditions: A raw server.
- Input: `S_REPLY` one byte short and one byte long.
- Expected: The client disconnects with KEY_EXCHANGE_FAILED.

## TC-PQ-022 Ciphertext for another key

- Clause: EXP-48 (mlkem section 3); EXP-47 (mlkem section 3); TRN-G31 of [the transport
  requirements](../spec/transport.md) (RFC 5656 section 4, RFC 4253 section 11.1)
- Preconditions: A raw server.
- Input: A well formed ciphertext for another encapsulation key.
- Expected: The host signature check fails and the connection ends with KEY_EXCHANGE_FAILED.

## TC-PQ-023 Hybrids stay first

- Clause: GoldBull design; EXP-1 (GoldBull design)
- Preconditions: Pure ML-KEM turned on with default order.
- Input: Negotiate with a peer offering both a hybrid and a pure method.
- Expected: The hybrid method is chosen.

## TC-PQ-024 Not installed

- Clause: EXP-1 (GoldBull design); EXP-G11 (kemauth section 8)
- Preconditions: A server without the package.
- Input: A `publickey-kem` request.
- Expected: USERAUTH_FAILURE, and the method list does not name it.

## TC-PQ-025 Successful authentication

- Clause: EXP-51 (kemauth section 4.1); EXP-53 (kemauth sections 4.2 and 5.3); EXP-59 (kemauth section 5.1)
- Preconditions: `ssh-mlkem-768-hmac-sha256`.
- Input: Request, challenge and response; the test recomputes `ca`.
- Expected: The challenge repeats algorithm and blob, `ca` equals the test value and the server answers
  USERAUTH_SUCCESS.

## TC-PQ-026 Other parameter sets

- Clause: EXP-59 (kemauth section 5.1); the algorithm table (kemauth section 5.1)
- Preconditions: Authorized ML-KEM-512 and ML-KEM-1024 keys.
- Input: Authenticate with each.
- Expected: Keys are 800 and 1568 bytes, ciphertexts 768 and 1568 bytes, and both succeed.

## TC-PQ-027 Unauthorized key

- Clause: EXP-50 (kemauth sections 4.1 and 5)
- Preconditions: A server double that counts encapsulations.
- Input: A request with a key that is not authorized.
- Expected: USERAUTH_FAILURE and no encapsulation.

## TC-PQ-028 Key that does not fit the algorithm

- Clause: EXP-50 (kemauth sections 4.1 and 5)
- Preconditions: A raw client.
- Input: An `ssh-mlkem-512` blob under the 768 algorithm, a key of 1183 bytes and one that fails the modulus check.
- Expected: Each gets USERAUTH_FAILURE with no encapsulation.

## TC-PQ-029 Fresh ciphertext

- Clause: EXP-51 (kemauth section 4.1)
- Preconditions: Two requests in turn.
- Input: Compare the challenges.
- Expected: The ciphertexts differ.

## TC-PQ-030 Challenge that does not echo

- Clause: EXP-52 (kemauth sections 4.1, 4.3 and 5.2)
- Preconditions: A raw server.
- Input: Challenges with another algorithm, another blob, a ciphertext of the wrong length.
- Expected: The client sends no response and fails the method.

## TC-PQ-031 Wrong value

- Clause: EXP-54 (kemauth section 4.2); EXP-57 (kemauth section 4.3)
- Preconditions: A pending challenge.
- Input: `ca` with one byte changed, then on a new challenge `ca` of 31 bytes.
- Expected: Each gets USERAUTH_FAILURE with partial success false.

## TC-PQ-032 Response from another session

- Clause: EXP-53 (kemauth sections 4.2 and 5.3)
- Preconditions: A response recorded on another connection.
- Input: Send it against a new challenge.
- Expected: USERAUTH_FAILURE.

## TC-PQ-033 Key removed before the response

- Clause: EXP-54 (kemauth section 4.2)
- Preconditions: A pending challenge; then the key is removed from the store.
- Input: A correct response.
- Expected: USERAUTH_FAILURE.

## TC-PQ-034 Trailing bytes

- Clause: EXP-55 (kemauth section 4.1); EXP-G27 (kemauth sections 4.1 and 4.3)
- Preconditions: A raw client, then a raw server.
- Input: A request, a challenge and a response, each with one extra byte.
- Expected: The side that receives it disconnects with PROTOCOL_ERROR.

## TC-PQ-035 Challenge is used once

- Clause: EXP-56 (kemauth section 4.3); EXP-58 (kemauth section 4.3); EXP-G27 (kemauth sections 4.1 and 4.3)
- Preconditions: A response already answered with failure.
- Input: The same response again.
- Expected: The server disconnects with PROTOCOL_ERROR and never authenticates.

## TC-PQ-036 New request drops the challenge

- Clause: EXP-56 (kemauth section 4.3)
- Preconditions: A pending challenge for `alice`.
- Input: A second KEM request, then the response to the first challenge.
- Expected: The old response gets USERAUTH_FAILURE.

## TC-PQ-037 Challenge times out

- Clause: EXP-56 (kemauth section 4.3); EXP-61 (kemauth sections 4.3 and 7.2); EXP-G32 (kemauth sections 4.3 and
  7.2)
- Preconditions: Default challenge time of 60 seconds.
- Input: A correct response at 61 seconds.
- Expected: It never authenticates.

## TC-PQ-038 Response without a challenge

- Clause: EXP-58 (kemauth section 4.3); EXP-G27 (kemauth sections 4.1 and 4.3)
- Preconditions: A KEM request that was refused.
- Input: A USERAUTH_KEM_RESPONSE.
- Expected: The server disconnects with PROTOCOL_ERROR.

## TC-PQ-039 Attempt limit

- Clause: EXP-61 (kemauth sections 4.3 and 7.2); AUT-G16 (RFC 4252 section 4); EXP-G32 (kemauth sections 4.3 and
  7.2)
- Preconditions: Default limit of 6 KEM attempts per connection.
- Input: Seven requests with the authorized key and wrong responses.
- Expected: The server encapsulates 6 times and disconnects with NO_MORE_AUTH_METHODS_AVAILABLE after the sixth
  failure.

## TC-PQ-040 Further factor

- Clause: EXP-57 (kemauth section 4.3)
- Preconditions: A policy that requires KEM and password.
- Input: A correct KEM response.
- Expected: USERAUTH_FAILURE with partial success true and `password` in the list.

## TC-PQ-041 No fallback when required

- Clause: EXP-60 (kemauth sections 6 and 7.3)
- Preconditions: A client set to require the method, with a password configured.
- Input: A server that does not offer `publickey-kem`.
- Expected: The client sends no other authentication method and reports the failure.

## TC-PQ-042 Method messages

- Clause: AUT-G1 (RFC 4252 section 6, RFC 4256 section 5); the KEM method paragraph (kemauth section 4.1)
- Preconditions: No KEM method running.
- Input: Message 61.
- Expected: Disconnect with PROTOCOL_ERROR.

## TC-PQ-043 Secrets are erased

- Clause: EXP-61 (kemauth sections 4.3 and 7.2)
- Preconditions: A test seam that exposes the shared secret buffers.
- Input: A success, a failure and a timeout.
- Expected: Each buffer is zero after use.

## TC-PQ-044 Signature list unchanged

- Clause: the paragraph after the KEM requirements (kemauth section 6)
- Preconditions: The feature on.
- Input: Read `server-sig-algs`.
- Expected: It holds no `publickey-kem` algorithm name.

## TC-PQ-045 Halves stay with their key type

- Clause: EXP-39, EXP-40 (composite sections 4.2.2.1 and 4.2.2.2); EXP-43 (composite section 7)
- Preconditions: A composite key and its ML-DSA-87 half.
- Input: A plain signature over the message and a signature over M' with no context, each as the ML-DSA half; then
  the ML-DSA half of a composite signature as an `ssh-mldsa-87` signature.
- Expected: Each is rejected.

## TC-PQ-046 Names and forms have to fit

- Clause: EXP-33, EXP-34 (mldsa sections 6 and 8); GoldBull design
- Preconditions: An `ssh-mldsa-65` key and signature.
- Input: Another set's name on the key or the signature, trailing bytes, another message, and a request to sign
  under another name.
- Expected: Each is rejected.

## TC-PQ-047 Private forms that do not fit

- Clause: EXP-36 (mldsa section 5); EXP-38 (composite sections 4.1.2.2 and 4.1.4); GoldBull design
- Preconditions: ML-DSA and composite keys.
- Input: An agent form whose seed or scalar is of another key, is short or has bytes after it; a stored composite key
  with another version or curve, or cut or extended by a byte.
- Expected: Each is refused as a damaged key, and an unchanged form is read back.

## TC-PQ-048 Support that changes

- Clause: the ML-DSA paragraph; GoldBull design
- Preconditions: Platform doubles.
- Input: A platform without support registered after the features; then a platform that loses support after the
  start.
- Expected: The start fails in the first case, and nothing verifies in the second.

## TC-PQ-049 ML-KEM messages of another form

- Clause: EXP-46, EXP-47 (mlkem section 3); GoldBull design: a message holds its fields and no more
- Preconditions: A raw client, then a raw server, with `mlkem768-sha256`.
- Input: An init with a byte after `C_INIT`, a reply where the init is due, and a reply with a byte after the
  signature.
- Expected: Each ends the connection with PROTOCOL_ERROR.

## TC-PQ-050 What the client confirms

- Clause: EXP-53 (kemauth sections 4.2 and 5.3); EXP-61 (kemauth sections 4.3 and 7.2)
- Preconditions: A raw server and a client key of each parameter set.
- Input: Challenge the client with a ciphertext for its key.
- Expected: The response is the confirmation value the server computes itself, and the client's copy of the shared
  secret is erased.

## TC-PQ-051 Success without a challenge

- Clause: EXP-52 (kemauth sections 4.1 and 5.2); GoldBull design: a client is let in only after it has answered
- Preconditions: A raw server.
- Input: USERAUTH_SUCCESS as the answer to the request.
- Expected: The client does not accept the login.

## TC-PQ-052 Restrictions of a KEM key

- Clause: EXP-50 (kemauth sections 4.1 and 5); EXP-54 (kemauth section 4.2)
- Preconditions: An authorized key with one critical restriction.
- Input: A correct KEM login.
- Expected: An unknown restriction and a source address list without the client refuse the login. A forced command is part
  of the login as it is for `publickey`.

## TC-PQ-053 Authorized keys store

- Clause: EXP-50 (kemauth sections 4.1 and 5)
- Preconditions: A server with an authorized keys store and no verifier of its own.
- Input: A request with an unknown key, then a login with the listed key.
- Expected: The unknown key is refused without encapsulation. The listed key logs in with its restrictions.

## TC-PQ-054 No key verifier

- Clause: EXP-50 (kemauth sections 4.1 and 5)
- Preconditions: A server with neither a verifier nor a store.
- Input: A KEM request.
- Expected: USERAUTH_FAILURE without encapsulation.

## TC-PQ-055 Context without a verifier

- Clause: EXP-50 (kemauth sections 4.1 and 5)
- Preconditions: An authentication context that does not implement the check of public keys.
- Input: A KEM public key.
- Expected: The key is refused.

## TC-PQ-056 Secret that was not written

- Clause: EXP-53 (kemauth section 4.2); EXP-61 (kemauth sections 4.3 and 7.2)
- Preconditions: A provider that returns without writing the shared secret.
- Input: A KEM request.
- Expected: No challenge is sent and nobody logs in.

## TC-PQ-057 Platform without ML-KEM

- Clause: EXP-59 (kemauth section 5.1)
- Preconditions: A provider that cannot encapsulate.
- Input: A KEM request.
- Expected: The method is not offered and nothing is encapsulated.

## TC-PQ-058 Unanswered challenges

- Clause: EXP-56 (kemauth section 4.3); EXP-61 (kemauth sections 4.3 and 7.2); EXP-G32 (kemauth sections
  4.3 and 7.2)
- Preconditions: A limit of KEM attempts, by default 6.
- Input: One request more than the limit, none answered.
- Expected: The server disconnects with NO_MORE_AUTH_METHODS_AVAILABLE and has encapsulated no more than the limit. A new
  connection starts with the whole limit.

## TC-PQ-059 Bounds out of range

- Clause: EXP-61 (kemauth sections 4.3 and 7.2)
- Preconditions: A KEM server.
- Input: No attempts, no time, or more than an hour for a challenge.
- Expected: The start fails.

## TC-PQ-060 Verifier before and after the proof

- Clause: EXP-50 (kemauth sections 4.1 and 5); EXP-54 (kemauth section 4.2)
- Preconditions: A verifier that records what it is asked.
- Input: A correct KEM login.
- Expected: It is asked about the same key, algorithm and user twice, as a query and then not as one.
