# Test cases: host key rotation

Clause ids are requirements of [the experimental requirements](../spec/experimental.md) (EXP), pinned to
draft-ietf-sshm-hostkey-update-02. Unless a case says otherwise, the rotation package is added and turned on on both
sides, the server has an nistp256 and an RSA host key, the client trusts the nistp256 key only and the connection used
it.

## TC-ROTATE-001 Not installed or not turned on

- Clause: EXP-1 (GoldBull design)
- Preconditions: A client without the package and a server with it, then the reverse.
- Input: Authenticate and keep the connection open.
- Expected: The client store is unchanged, the connection stays and no proof request is sent.

## TC-ROTATE-002 Advertisement after authentication

- Clause: EXP-22 (hostkey-update section 2); EXP-23 (hostkey-update section 2.1)
- Preconditions: The server has three host keys, one configured twice.
- Input: Authenticate.
- Expected: After USERAUTH_SUCCESS the server sends one `hostkeys` request without a reply request, with each of the
  three keys once, and never a second one.

## TC-ROTATE-003 Request before authentication

- Clause: EXP-22 (hostkey-update section 2); AUT-18 of [the authentication requirements](../spec/authentication.md)
  (RFC 4252 section 6); GoldBull design: the client disconnects, where the source binds the server
- Preconditions: A raw server.
- Input: It sends `hostkeys` before USERAUTH_SUCCESS.
- Expected: The client disconnects with PROTOCOL_ERROR and records nothing.

## TC-ROTATE-004 New key proven and stored

- Clause: EXP-24 (hostkey-update section 2.1); EXP-25 (hostkey-update section 2.2); EXP-27 (hostkey-update sections
  2.2 and 5.2)
- Preconditions: The client does not know the RSA key.
- Input: The advertisement arrives.
- Expected: The client sends `hostkeys-prove` for the RSA key, verifies the proof and then adds the key to its
  store.

## TC-ROTATE-005 All keys known

- Clause: EXP-24 (hostkey-update section 2.1)
- Preconditions: The client knows both keys.
- Input: The advertisement arrives.
- Expected: No proof is requested and the store is unchanged.

## TC-ROTATE-006 Signed data

- Clause: EXP-26 (hostkey-update section 2.2)
- Preconditions: A proof request for two keys.
- Input: Build each preimage in the test from `hostkeys-prove-0`, the session identifier and the key.
- Expected: Each signature, in request order, verifies over its preimage.

## TC-ROTATE-007 Proof from another session

- Clause: EXP-26 (hostkey-update section 2.2); EXP-27 (hostkey-update sections 2.2 and 5.2)
- Preconditions: A raw server that replays the proof of an earlier connection.
- Input: Answer the proof request with it.
- Expected: The client adds no key and keeps the old store.

## TC-ROTATE-008 One bad signature

- Clause: EXP-27 (hostkey-update sections 2.2 and 5.2); EXP-G30 (hostkey-update section 2.2)
- Preconditions: Two new keys.
- Input: The answer holds one good and one changed signature.
- Expected: Neither key is added.

## TC-ROTATE-009 Unproven key advertised

- Clause: EXP-27 (hostkey-update sections 2.2 and 5.2)
- Preconditions: A raw server that advertises a key it does not hold.
- Input: It answers the proof request with failure.
- Expected: The key is not added.

## TC-ROTATE-010 Wrong number of signatures

- Clause: EXP-25 (hostkey-update section 2.2)
- Preconditions: A proof request for two keys.
- Input: Answers with one and with three signatures.
- Expected: No key is added.

## TC-ROTATE-011 Server refuses bad proof requests

- Clause: EXP-25 (hostkey-update section 2.2)
- Preconditions: A raw client.
- Input: `hostkeys-prove` naming a key the server does not have, and one naming the same key twice.
- Expected: Each gets REQUEST_FAILURE and nothing is signed.

## TC-ROTATE-012 Both requests are answered

- Clause: EXP-28 (hostkey-update section 5.2)
- Preconditions: A server with the feature on.
- Input: Receive its advertisement and ask for proof of a listed key.
- Expected: REQUEST_SUCCESS with the signature.

## TC-ROTATE-013 RSA algorithm follows the key exchange

- Clause: EXP-29 (hostkey-update section 2.2.1); EXP-G23 (hostkey-update section 2.2.1)
- Preconditions: Connections whose key exchange used `rsa-sha2-256`, `ssh-rsa` and `ecdsa-sha2-nistp256`.
- Input: Ask for proof of an RSA key on each.
- Expected: The first proof uses `rsa-sha2-256`, the second request fails and the third proof uses `rsa-sha2-512`.

## TC-ROTATE-014 Vendor names

- Clause: EXP-30 (hostkey-update sections 2.2.2 and 2.4)
- Preconditions: A peer that sends `hostkeys-00@openssh.com`.
- Input: The client asks for proof with `hostkeys-prove-00@openssh.com`.
- Expected: The signed data holds the vendor name and the key is added after it verifies.

## TC-ROTATE-015 Names follow the announcement

- Clause: EXP-31 (hostkey-update section 2.4)
- Preconditions: A client that announced `hostkeys` with value `0` in EXT_INFO, then one that announced nothing.
- Input: Authenticate.
- Expected: The first gets one `hostkeys` request and no vendor request, the second one `hostkeys-00@openssh.com`
  request. A client with the package announces `hostkeys`.

## TC-ROTATE-016 Keys no longer listed

- Clause: EXP-24 (hostkey-update section 2.1); EXP-G22 (hostkey-update section 2.1)
- Preconditions: The store holds an old key the server no longer lists.
- Input: Connect with default settings, then with removal on.
- Expected: The old key stays in the first run and is removed in the second.

## TC-ROTATE-017 The key in use is kept

- Clause: EXP-G22 (hostkey-update section 2.1)
- Preconditions: Removal on; the advertisement leaves out the key this connection used.
- Input: Process it.
- Expected: That key stays in the store.

## TC-ROTATE-018 Certificates and repeated advertisements

- Clause: EXP-G7 (hostkey-update sections 2.1 and 2.3)
- Preconditions: An advertisement holding a certificate and a new plain key, then a second advertisement with
  another key.
- Input: Process both.
- Expected: Only the plain key of the first is proven; the certificate and the whole second request are ignored.

## TC-ROTATE-019 Number of keys

- Clause: EXP-32 (hostkey-update sections 5.3 and 5.5); EXP-G21 (hostkey-update sections 5.3 and 5.5)
- Preconditions: The setting `maximum advertised keys` set to 8.
- Input: Advertisements with 8 and with 9 keys, and a proof request for 9 keys.
- Expected: The 8 keys are processed; the advertisement of 9 is ignored and the proof request of 9 gets
  REQUEST_FAILURE.

## TC-ROTATE-020 Store is not writable

- Clause: GoldBull design
- Preconditions: A store double whose update throws.
- Input: A proven new key.
- Expected: The connection continues and the failure is logged.

## TC-ROTATE-021 Default number of keys

- Clause: EXP-32 (hostkey-update sections 5.3 and 5.5); EXP-G21 (hostkey-update sections 5.3 and 5.5)
- Preconditions: Default settings.
- Input: Advertisements with 16 and with 17 keys, and proof requests for 16 and for 17 keys.
- Expected: The 16 keys are processed in both; the advertisement of 17 is ignored and the proof request for 17 gets
  REQUEST_FAILURE.

## TC-ROTATE-022 Key accepted by the unknown-key policy

- Clause: EXP-G60 (GoldBull design)
- Preconditions: A store that holds nothing and a policy that accepts and records unknown keys.
- Input: The server advertises the key of the connection and another one.
- Expected: No proof request is sent and the other key is not added.

## TC-ROTATE-023 Trust the store does not hold

- Clause: EXP-G60 (GoldBull design)
- Preconditions: A verifier that trusts a key the store does not hold; a connection that showed a certificate.
- Input: The server advertises keys.
- Expected: Nothing is asked for and nothing is added.

## TC-ROTATE-024 Revoked key

- Clause: EXP-G61 (GoldBull design)
- Preconditions: The store marks one of the server's other keys revoked.
- Input: The server advertises it with a new key.
- Expected: The proof request holds the new key only, and only that one is added.

## TC-ROTATE-025 Client checks the hash of an RSA proof

- Clause: EXP-29 (hostkey-update section 2.2.1)
- Preconditions: The key exchange used `rsa-sha2-512`.
- Input: A proof of a new RSA key signed with `rsa-sha2-512`, then one signed with `rsa-sha2-256`.
- Expected: The first is added; the second is not.

## TC-ROTATE-026 Another hook fails

- Clause: EXP-G62 (GoldBull design)
- Preconditions: On both sides a second connection hook that throws when it is attached, asked for its handlers or
  started, or that answers a request name rotation answers.
- Input: Authenticate.
- Expected: The connection stays, the failure is logged and rotation still adds the new key.

## TC-ROTATE-027 Authorization of proof requests

- Clause: GoldBull design
- Preconditions: An authorization policy that denies the global request `hostkeys-prove`.
- Input: A proof request.
- Expected: REQUEST_FAILURE and nothing is signed.

## TC-ROTATE-028 No removal after a failed proof

- Clause: EXP-27 (hostkey-update sections 2.2 and 5.2)
- Preconditions: Removal of unlisted keys turned on.
- Input: An advertisement with a new key and without a recorded one; the proof fails.
- Expected: Nothing is removed.

## TC-ROTATE-029 Limit of the server of one name

- Clause: GoldBull design
- Preconditions: A client and a server of one name, registered in both orders; only the server takes one key at most.
- Input: The client's server advertises two keys, one of them new.
- Expected: The new key is added.

## TC-ROTATE-030 Limit of the client of one name

- Clause: GoldBull design
- Preconditions: A server and a client of one name, registered in both orders; only the client takes one key at most.
- Input: A request to prove two keys of the server.
- Expected: REQUEST_SUCCESS.

## TC-ROTATE-031 Limit set for both sides

- Clause: GoldBull design
- Preconditions: A limit of one key set on a builder for both sides, and a server of that name.
- Input: A request to prove two keys of the server.
- Expected: REQUEST_FAILURE.

## TC-ROTATE-032 Proof by the authority

- Clause: OPS-101; draft-ietf-sshm-hostkey-update-02 section 2.2
- Preconditions: The server authority of one connection with a client peer. Somebody is logged in.
- Input: A proof of the host key.
- Expected: The signature verifies over the session identifier of the connection.

## TC-ROTATE-033 Proof refused by the authority

- Clause: OPS-101; draft-ietf-sshm-hostkey-update-02 section 2.2
- Preconditions: The server authority of one connection with a client peer.
- Input: Proofs before login, of another key, and of one key twice.
- Expected: Nothing is signed.

## TC-ROTATE-034 Hook given nothing that signs

- Clause: OPS-101; GoldBull design
- Preconditions: The contracts of the hook and of the authority.
- Input: Their properties.
- Expected: No signer.
