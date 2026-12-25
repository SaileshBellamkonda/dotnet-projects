# Test cases: signature files

Clause ids are requirements of [the experimental requirements](../spec/experimental.md) (EXP), pinned to
draft-ietf-sshm-sshsig-format-00. Unless a case says otherwise, the signature package is added, the signer holds an
nistp256 key that the verifier trusts, the namespace is `file@example.com` and the hash is `sha512`.

## TC-SIG-001 Not available without the package

- Clause: EXP-1 (GoldBull design)
- Preconditions: An application that references the stable packages only.
- Input: Look for a signature file type.
- Expected: None exists; the package and its types carry the experimental mark.

## TC-SIG-002 Sign and verify

- Clause: EXP-77 (sshsig section 3); EXP-80 (sshsig sections 4 and 7); the blob paragraph (sshsig sections 4 and 5)
- Preconditions: A message of 100 bytes.
- Input: Sign, then verify with the namespace and accepted algorithms stated.
- Expected: Verification succeeds and reports the signing key.

## TC-SIG-003 Each key type

- Clause: EXP-78 (sshsig sections 4 and 7)
- Preconditions: RSA 3072, nistp384 and nistp521 keys, with `sha256` and `sha512`.
- Input: Sign and verify with each.
- Expected: All verify, and each RSA signature carries the algorithm that was asked for.

## TC-SIG-004 Blob layout

- Clause: the blob paragraph (sshsig sections 4 and 5); EXP-G16 (sshsig section 4)
- Preconditions: A signature over a fixed message.
- Input: Decode the base64 in the test.
- Expected: The bytes start with `SSHSIG`, version 1 and then the fields in order, with no outer length.

## TC-SIG-005 Signed data

- Clause: the blob paragraph (sshsig sections 4 and 5)
- Preconditions: A signature over a fixed message.
- Input: Build the preimage in the test and verify with the platform class.
- Expected: The signature verifies over `SSHSIG`, namespace, reserved, hash name and H(message).

## TC-SIG-006 Armor

- Clause: EXP-77 (sshsig section 3)
- Preconditions: A signature.
- Input: Write it.
- Expected: It starts with `-----BEGIN SSH SIGNATURE-----`, ends with `-----END SSH SIGNATURE-----`, wraps base64 at
  76 and uses LF.

## TC-SIG-007 CR LF on read

- Clause: EXP-G17 (sshsig section 3)
- Preconditions: The file of TC-SIG-006 with CR LF line ends.
- Input: Verify.
- Expected: Success.

## TC-SIG-008 Higher version

- Clause: EXP-78 (sshsig sections 4 and 7)
- Preconditions: A blob with version 2.
- Input: Verify.
- Expected: Rejected as an unsupported version.

## TC-SIG-009 Empty namespace

- Clause: EXP-78 (sshsig sections 4 and 7)
- Preconditions: None.
- Input: Sign with an empty namespace, and verify a built file that has one.
- Expected: Both are refused.

## TC-SIG-010 Hash and RSA algorithm not allowed

- Clause: EXP-78 (sshsig sections 4 and 7)
- Preconditions: Built files that name `sha1` as hash, and `ssh-rsa` as signature algorithm.
- Input: Verify each.
- Expected: Each is rejected even though the signature itself is correct.

## TC-SIG-011 Namespace confusion

- Clause: EXP-80 (sshsig sections 4 and 7); the blob paragraph (sshsig sections 4 and 5)
- Preconditions: A valid signature made for namespace `email@example.com`.
- Input: Verify expecting `file@example.com`, and one whose namespace field was edited to `file@example.com`.
- Expected: Both fail.

## TC-SIG-012 Algorithm not accepted

- Clause: EXP-80 (sshsig sections 4 and 7)
- Preconditions: A caller that accepts `rsa-sha2-512` only.
- Input: A valid nistp256 signature.
- Expected: Rejected.

## TC-SIG-013 Untrusted embedded key

- Clause: EXP-79 (sshsig section 7)
- Preconditions: A file signed by a key that is not trusted.
- Input: Verify.
- Expected: Rejected, although the signature matches the embedded key.

## TC-SIG-014 Changed message

- Clause: the blob paragraph (sshsig sections 4 and 5)
- Preconditions: A signature over a message.
- Input: Verify against the message with one byte changed, and against it with CR LF line ends in place of LF.
- Expected: Both fail.

## TC-SIG-015 Reserved value

- Clause: the reserved paragraph (sshsig sections 4 and 5)
- Preconditions: A correctly signed blob with a non-empty `reserved` value.
- Input: Verify.
- Expected: Success.

## TC-SIG-016 Trailing data

- Clause: EXP-G17 (sshsig section 3); EXP-G24 (sshsig section 3)
- Preconditions: A blob with one extra byte, and a file with text after the footer.
- Input: Verify each.
- Expected: The extra blob byte is rejected; the text after the footer does not change the result of the block read.

## TC-SIG-017 Large message

- Clause: the blob paragraph (sshsig sections 4 and 5); GoldBull design: the input is streamed
- Preconditions: A 1 GiB stream.
- Input: Sign and verify it.
- Expected: Both succeed with memory that does not grow with the input.

## TC-SIG-018 Damaged input

- Clause: EXP-77 (sshsig section 3); GoldBull design
- Preconditions: Missing header, bad base64, a truncated blob and a length field of 4294967295.
- Input: Verify each.
- Expected: Each is rejected as malformed with no other exception.
