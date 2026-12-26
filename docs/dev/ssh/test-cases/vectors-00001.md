# Test cases: published vector files

Clause ids are requirements of [the algorithm requirements](../spec/algorithms.md) (ALG). These cases need
vector data files of a third party in the test project, each set with its source, commit and licence.

## TC-VECTORS-001 AES-GCM known answers

- Clause: ALG-40, ALG-42 (RFC 5647 sections 5.2 and 7.3)
- Preconditions: The AES-GCM vector files of NIST ACVP-Server (`ACVP-AES-GCM-1.0`) and of Wycheproof
  (`aes_gcm_test.json`).
- Input: Encrypt and decrypt NIST groups 1 and 3, and the Wycheproof groups with a 128-bit or 256-bit key, a 96-bit
  IV and a 128-bit tag, with the associated data the vector gives. The associated data of an SSH
  packet is always its 4-byte length field and no vector has that length, so the vectors go through the AES-GCM
  instance that the cipher keys for a direction, after a check that its nonce is the vector's IV.
- Expected: Encryption gives the published ciphertext and tag. A decryption vector marked as passing or `valid` gives
  the plaintext; one marked as failing or `invalid` is rejected with no plaintext. The Wycheproof set has no
  `acceptable` vector, and the test fails if one appears.
- Out of scope: NIST groups 2 and 4 have a 120-bit IV and a 32-bit tag, and the other Wycheproof groups (183 of 316
  vectors) have a 192-bit key or an IV of another size than 96 bits, among them the zero-length IV; SSH has a 96-bit nonce and a 128-bit tag
  (RFC 5647 sections 6 and 7.1).
- Limits: NIST groups 1 and 3 have an empty plaintext and 128-bit keys only; the encryption of data and AES-256 are
  checked by the Wycheproof set. The packet layout of ALG-40 is checked by TC-CIPHER-016.
