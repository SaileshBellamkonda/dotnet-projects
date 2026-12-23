# Test cases: external signers

Clause ids are requirements of [the key requirements](../spec/keys.md) (KEY). Unless a case says otherwise, the signer
is used for `publickey` user authentication against a server of this library that trusts its key. Certificate store
cases run on linux-x64 and win-x64 with a test certificate that the test adds and removes. PKCS#11 cases use a module
double; the cases marked "token" also run against a software token and are skipped with a reason when no module is
configured by environment variable.

## TC-SIGNER-001 Signer contract

- Clause: KEY-73 (GoldBull design)
- Preconditions: A consumer signer double holding an RSA 3072 key; a server whose `server-sig-algs` lists
  `rsa-sha2-512` first.
- Input: Authenticate.
- Expected: The signer receives the data and `rsa-sha2-512` and returns the blob; the public contract offers no call
  that returns a private key.

## TC-SIGNER-002 Signing is cancelled

- Clause: KEY-73 (GoldBull design)
- Preconditions: A signer double that waits until cancelled.
- Input: Authenticate with a token that is cancelled after the request starts.
- Expected: The call ends with cancellation and no signed request is sent.

## TC-SIGNER-003 Algorithm the key cannot sign

- Clause: KEY-74 (GoldBull design)
- Preconditions: A signer over an nistp256 key.
- Input: Ask it for `rsa-sha2-256`.
- Expected: The request fails and the key is not used.

## TC-SIGNER-004 Algorithms offered to authentication

- Clause: KEY-74 (GoldBull design)
- Preconditions: A signer that states `rsa-sha2-256` only; a server that lists `rsa-sha2-512` and `rsa-sha2-256`.
- Input: Authenticate.
- Expected: The request uses `rsa-sha2-256`.

## TC-SIGNER-005 Certificate store key

- Clause: KEY-75 (GoldBull design)
- Preconditions: RSA and nistp256 certificates in the platform store.
- Input: Select each by thumbprint and authenticate.
- Expected: Each authentication succeeds.

## TC-SIGNER-006 Key that cannot be exported

- Clause: KEY-75 (GoldBull design); KEY-73 (GoldBull design)
- Preconditions: Windows. A certificate whose key is marked as not exportable.
- Input: Authenticate with it.
- Expected: Success, with no export attempted.

## TC-SIGNER-007 Thumbprint not found

- Clause: KEY-78 (GoldBull design)
- Preconditions: No certificate with the configured thumbprint.
- Input: Authenticate.
- Expected: The signer fails with a missing key error that names the thumbprint.

## TC-SIGNER-008 Certificate without a private key

- Clause: KEY-78 (GoldBull design)
- Preconditions: A stored certificate with no private key.
- Input: Authenticate with its thumbprint.
- Expected: The signer fails with a missing key error.

## TC-SIGNER-009 Only the configured certificate is used

- Clause: KEY-75 (GoldBull design)
- Preconditions: Two certificates in the store that would both be accepted.
- Input: Configure one thumbprint and authenticate.
- Expected: Only that key is offered to the server.

## TC-SIGNER-010 Module path comes from configuration

- Clause: KEY-76 (KEY-51)
- Preconditions: A configured module path; a key file and a server message that name another path.
- Input: Use the signer.
- Expected: Only the configured module is loaded.

## TC-SIGNER-011 Module cannot be loaded

- Clause: KEY-78 (GoldBull design)
- Preconditions: A module path with no file, and one with a file that is not a library.
- Input: Create the signer.
- Expected: Each fails with a module error that names the path.

## TC-SIGNER-012 PIN from the callback

- Clause: KEY-77 (GoldBull design)
- Preconditions: A PIN callback and a log sink at trace level.
- Input: Authenticate.
- Expected: The callback is asked for the PIN, the PIN appears in no log and its buffer is zero after the login.

## TC-SIGNER-013 Wrong PIN

- Clause: KEY-78 (GoldBull design)
- Preconditions: A module double that counts login calls.
- Input: The callback returns a wrong PIN.
- Expected: The signature fails with a wrong PIN error and login was called exactly once.

## TC-SIGNER-014 Token removed

- Clause: KEY-78 (GoldBull design); KEY-77 (GoldBull design); GoldBull design: the PIN is asked for again
- Preconditions: A module double that reports the token gone at the sign call.
- Input: Sign, then insert the token again and sign once more.
- Expected: The first fails with a token removed error; the second asks for the PIN again and succeeds.

## TC-SIGNER-015 Missing key on the token

- Clause: KEY-78 (GoldBull design)
- Preconditions: A token with no key under the configured label.
- Input: Authenticate.
- Expected: The signer fails with a missing key error.

## TC-SIGNER-016 Concurrent signatures

- Clause: KEY-79 (GoldBull design)
- Preconditions: A module double that fails when two calls overlap on a session.
- Input: Twenty signatures at once.
- Expected: All succeed.

## TC-SIGNER-017 ECDSA conversion

- Clause: KEY-80 (RFC 5656 section 3.1.2, RFC 4251 section 5, OASIS PKCS#11 Mechanisms v3.0 section 2.3.1)
- Preconditions: A module double that returns `r` followed by `s`, one of them with its top bit set and one with
  leading zero bytes.
- Input: Sign with nistp256, nistp384 and nistp521.
- Expected: The SSH signature holds `r` and `s` as minimal mpint values and verifies.

## TC-SIGNER-018 Returned signature is malformed

- Clause: KEY-80 (RFC 5656 section 3.1.2, RFC 4251 section 5, OASIS PKCS#11 Mechanisms v3.0 section 2.3.1); GoldBull
  design
- Preconditions: A module double that returns an odd number of bytes for ECDSA.
- Input: Sign.
- Expected: The signature fails with an error and nothing is sent.

## TC-SIGNER-019 Token signing

- Clause: KEY-73 (GoldBull design); KEY-76 (KEY-51)
- Preconditions: Token. A software token holding an RSA key and an nistp256 key.
- Input: Authenticate with each.
- Expected: Both succeed and no private value is read from the token.

## TC-SIGNER-020 Thumbprint as a viewer shows it

- Clause: KEY-75 (GoldBull design)
- Preconditions: A stored certificate.
- Input: Create the signer with its thumbprint in lower case, spaced and led by a left-to-right mark.
- Expected: The signer uses that certificate's key.

## TC-SIGNER-021 Machine store on Linux

- Clause: KEY-78 (GoldBull design)
- Preconditions: Linux.
- Input: Create the signer for the machine's personal store.
- Expected: The signer fails with a store error, not a missing key.

## TC-SIGNER-022 Cancelled or disposed store signer

- Clause: KEY-73 (GoldBull design)
- Preconditions: A signer over a stored certificate.
- Input: Sign with a cancelled token; dispose twice; sign again.
- Expected: Cancellation, then an error for the disposed signer; the disposal does not fail.

## TC-SIGNER-023 Concurrent signatures of a store key

- Clause: KEY-73 (GoldBull design)
- Preconditions: A signer over a stored RSA certificate.
- Input: Twenty signatures at once, with `rsa-sha2-256` and `rsa-sha2-512`.
- Expected: Each verifies against the public key.

## TC-SIGNER-024 Certificate removed on Linux

- Clause: KEY-75 (GoldBull design)
- Preconditions: Linux. A signer over a stored certificate.
- Input: Remove the certificate from the store, then sign.
- Expected: The signature is made, since the signer holds the key.

## TC-SIGNER-025 Refused PIN

- Clause: KEY-78 (GoldBull design)
- Preconditions: A module double that counts login calls; a provider that gives a wrong PIN twice, then the right one.
- Input: Sign three times.
- Expected: The token sees the wrong PIN once; the second signature fails with a wrong PIN error without a login and
  the third succeeds.

## TC-SIGNER-026 No PIN

- Clause: KEY-77 (GoldBull design)
- Preconditions: A provider that gives no PIN.
- Input: Sign.
- Expected: The signature fails and the token sees no login.

## TC-SIGNER-027 RSA key on the token

- Clause: KEY-74 (GoldBull design)
- Preconditions: A module double with an RSA key.
- Input: Sign with `rsa-sha2-512` and `rsa-sha2-256`.
- Expected: Each signature verifies against the public key.

## TC-SIGNER-028 Another key after removal

- Clause: KEY-78 (GoldBull design)
- Preconditions: A module double; the token is removed and comes back with another key under the label.
- Input: Sign.
- Expected: The signature fails with a missing key error and the other key is not used.

## TC-SIGNER-029 Disposed signer

- Clause: KEY-79 (GoldBull design)
- Preconditions: A signer that has signed.
- Input: Dispose it twice, then sign.
- Expected: Its session and module are closed; signing fails.

## TC-SIGNER-030 Module name without a path

- Clause: KEY-76 (KEY-51)
- Preconditions: A configured module path that is a bare library name.
- Input: Create the signer.
- Expected: It fails with a module error; no library is searched for.

## TC-SIGNER-031 Module shared in the process

- Clause: GoldBull design
- Preconditions: A function list double that counts `C_Finalize` calls, used by two modules or already initialized by
  other code.
- Input: Dispose the modules.
- Expected: `C_Finalize` is never called.

