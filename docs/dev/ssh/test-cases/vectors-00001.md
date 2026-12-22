# Test cases: published vector files

Clause ids are requirements of [the algorithm requirements](../spec/algorithms.md) (ALG). These cases need
vector data files of a third party in the test project, each set with its source, commit and licence.

## TC-VECTORS-001 AES-GCM known answers

- Clause: ALG-40, ALG-42 (RFC 5647 sections 5.2 and 7.3)
- Preconditions: The AES-GCM vector files of NIST ACVP-Server.
- Input: Encrypt and decrypt through the cipher, with the associated data and tag length the vector gives.
- Expected: Encryption gives the published ciphertext and tag. A decryption vector marked as passing gives the
  plaintext; one marked as failing is rejected with no plaintext.
