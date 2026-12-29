# Test cases: certificates

Clause ids are requirements of [the experimental requirements](../spec/experimental.md) (EXP), pinned to
draft-ietf-sshm-cert-03. Unless a case says otherwise, the certificate package is added and turned on on both sides,
the test builds and signs certificates with its own authority, the server and the client trust that authority, time is
controlled, the user certificate has principal `alice` and the host certificate lists `server.example.com`.
"Refused" means USERAUTH_FAILURE for a user certificate and the client disconnect HOST_KEY_NOT_VERIFIABLE for a host
certificate.

## TC-CERT-001 Off unless added and turned on

- Clause: EXP-1 (GoldBull design)
- Preconditions: One peer pair without the package and one with it added but not turned on.
- Input: Read the offered host key algorithms, then present a user certificate.
- Expected: No certificate name is offered and the certificate gets USERAUTH_FAILURE.

## TC-CERT-002 User certificate per key type

- Clause: EXP-6 (cert section 3.1); EXP-16 (cert sections 2.1.5.1 and 3.2); the key type paragraph (cert section
  2.1)
- Preconditions: RSA 3072, nistp256, nistp384 and nistp521 user certificates.
- Input: Authenticate with each.
- Expected: Each succeeds; the RSA one is sent under `rsa-sha2-512-cert` with type string `ssh-rsa-cert` inside the
  blob.

## TC-CERT-003 Vendor names

- Clause: the names paragraph after the certificate requirements; GoldBull design
- Preconditions: A peer that offers only vendor forms such as `ssh-rsa-cert-v01@openssh.com` and
  `ecdsa-sha2-nistp256-cert-v01@openssh.com`.
- Input: Authenticate with a certificate signed under the vendor name.
- Expected: Success, and the type string inside the blob is the vendor name.

## TC-CERT-004 Ed25519 certificate types

- Clause: the key type paragraph (cert section 2.1)
- Preconditions: No plugged-in Ed25519 type.
- Input: A `ssh-ed25519-cert` user certificate.
- Expected: USERAUTH_FAILURE; the name is never offered.

## TC-CERT-005 Host certificate

- Clause: EXP-14 (cert sections 3.3 and 3.4)
- Preconditions: A client with no plain key for the server.
- Input: Connect to `server.example.com`.
- Expected: The host is accepted through the authority.

## TC-CERT-006 Changed field

- Clause: EXP-3 (cert section 2.1.1); EXP-5 (cert section 3.1)
- Preconditions: A valid user certificate.
- Input: Copies with one byte changed in turn in the nonce, serial, role, principals, validity, options and
  signature key.
- Expected: Each is refused on the authority signature, before the principals are looked at.

## TC-CERT-007 Untrusted authority

- Clause: EXP-5 (cert section 3.1); EXP-20 (cert section 6); GoldBull design: an authority that is not trusted is
  refused
- Preconditions: A user certificate signed by an authority the server does not trust.
- Input: Authenticate.
- Expected: Refused.

## TC-CERT-008 Signature by the certified key

- Clause: EXP-5 (cert section 3.1); AUT-25 of [the authentication requirements](../spec/authentication.md) (RFC 4252
  section 7)
- Preconditions: A valid user certificate.
- Input: A request signed with another private key.
- Expected: USERAUTH_FAILURE.

## TC-CERT-009 Certificate used as authority

- Clause: EXP-4 (cert section 2.1.1)
- Preconditions: A certificate whose signature key is itself a certificate blob.
- Input: Present it.
- Expected: Refused as malformed.

## TC-CERT-010 Role mismatch

- Clause: EXP-14 (cert sections 3.3 and 3.4); EXP-6 (cert section 3.1)
- Preconditions: A host certificate and a user certificate, both valid.
- Input: Use the host certificate for authentication and the user certificate as a host key.
- Expected: Both are refused.

## TC-CERT-011 Validity bounds

- Clause: EXP-G1 (cert section 2.1.1)
- Preconditions: A certificate valid after 1000 and before 2000.
- Input: Present it at 999, 1000, 1999 and 2000.
- Expected: Refused, accepted, accepted and refused in that order.

## TC-CERT-012 Never ending certificate

- Clause: EXP-G1 (cert section 2.1.1)
- Preconditions: `valid before` of all one bits.
- Input: Present it with the clock set 100 years ahead.
- Expected: Accepted.

## TC-CERT-013 Principal not listed

- Clause: EXP-6 (cert section 3.1)
- Preconditions: A certificate with principals `bob` and `carol`.
- Input: Authenticate as `alice`.
- Expected: USERAUTH_FAILURE.

## TC-CERT-014 Empty principal list

- Clause: EXP-G4 (cert sections 2.1.1 and 3.1)
- Preconditions: A user and a host certificate with no principal.
- Input: Present each.
- Expected: Each is refused.

## TC-CERT-015 Host name matching

- Clause: EXP-G3 (cert section 3.3)
- Preconditions: Certificates listing `SERVER.Example.com` and `*.example.com`.
- Input: Connect to `server.example.com` with each.
- Expected: The first is accepted; the second is refused.

## TC-CERT-016 Unknown critical option

- Clause: EXP-7 (cert sections 2.1.1 and 2.4)
- Preconditions: A critical option `no-such-option@example.com`.
- Input: Present the certificate.
- Expected: Refused.

## TC-CERT-017 Unknown extension and reserved content

- Clause: EXP-8 (cert sections 2.1.1 and 2.3)
- Preconditions: An unknown extension and 16 bytes in `reserved`.
- Input: Present the certificate.
- Expected: Accepted.

## TC-CERT-018 Order and repetition of options

- Clause: EXP-9 (cert section 2.2); EXP-G5 (cert section 2.2); EXP-G29 (cert sections 2.3 and 2.4)
- Preconditions: Signed certificates with options out of order, one extension twice and a flag with a value.
- Input: Present each.
- Expected: Each is refused as not well formed.

## TC-CERT-019 Missing permissions

- Clause: EXP-10 (cert section 2.3)
- Preconditions: A user certificate with no extension; policy allows everything.
- Input: `pty-req`, `tcpip-forward`, `direct-tcpip`, `agent-req` and `x11-req`.
- Expected: Each is refused.

## TC-CERT-020 Granted permissions

- Clause: EXP-10 (cert section 2.3); EXP-20 (cert section 6)
- Preconditions: A certificate with `permit-pty` and `permit-port-forwarding`; a policy that denies forwarding.
- Input: `pty-req` and `direct-tcpip`.
- Expected: The terminal is granted; the forwarding is refused by the local policy.

## TC-CERT-021 Forced command

- Clause: EXP-11 (cert section 2.4)
- Preconditions: `force-command` of `backup`.
- Input: `exec rm -rf /`, a `shell` and the SFTP subsystem, each on its own session.
- Expected: `backup` runs each time and nothing else does.

## TC-CERT-022 Source address

- Clause: EXP-12 (cert section 2.4); EXP-G2 (cert section 2.4)
- Preconditions: `source-address` of `192.0.2.0/24,2001:db8::/32`.
- Input: Authenticate from `192.0.2.9`, `2001:db8::9` and `198.51.100.9`.
- Expected: The first two succeed and the third fails.

## TC-CERT-023 Source address wildcard and bad entries

- Clause: EXP-G2 (cert section 2.4)
- Preconditions: Certificates with `192.0.2.?`, with an empty list and with `not-an-address`.
- Input: Authenticate with each from `192.0.2.9`.
- Expected: The first succeeds; the other two fail.

## TC-CERT-024 Verification required

- Clause: EXP-13 (cert section 2.4)
- Preconditions: `verify-required` on an nistp256 certificate.
- Input: A normal signature.
- Expected: USERAUTH_FAILURE.

## TC-CERT-025 Host certificate that cannot be accepted

- Clause: EXP-15 (cert section 3.3); EXP-G6 (cert section 3.3)
- Preconditions: An expired host certificate; the store trusts the plain key inside it.
- Input: Connect.
- Expected: The connection proceeds on the plain key rules and the certificate failure is logged.

## TC-CERT-026 Host certificate and unknown plain key

- Clause: EXP-G6 (cert section 3.3); KEY-63 of [the key requirements](../spec/keys.md) (RFC 4251 sections 4.1 and
  9.3.4)
- Preconditions: An untrusted authority and no stored plain key.
- Input: Connect.
- Expected: HOST_KEY_NOT_VERIFIABLE.

## TC-CERT-027 Weak authority signature and DSA

- Clause: EXP-17 (cert section 6)
- Preconditions: Default allow lists.
- Input: A certificate signed by the authority with `ssh-rsa`, and a `ssh-dss-cert`.
- Expected: Both are refused.

## TC-CERT-028 Weak forms turned on

- Clause: EXP-17 (cert section 6); GoldBull design: the allow lists are settings
- Preconditions: `ssh-rsa` added to the authority algorithms and `ssh-dss` to the key types.
- Input: The certificates of TC-CERT-027.
- Expected: Both are accepted.

## TC-CERT-029 Principal limits

- Clause: EXP-18 (cert sections 2.1.1 and 3.1); EXP-G28 (cert section 2.1.1)
- Preconditions: Default limits.
- Input: Certificates with 256 and 257 principals, and with a principal of 256 and of 257 bytes.
- Expected: The first of each pair is processed and the second refused.

## TC-CERT-030 Key value sizes

- Clause: EXP-18 (cert sections 2.1.1 and 3.1); ALG-9 of [the algorithm requirements](../spec/algorithms.md) (RFC
  5656 section 4)
- Preconditions: The configured minimum RSA size of 2048 bits.
- Input: A certificate over an RSA 1024 key, and one with a point off its curve.
- Expected: Both are refused.

## TC-CERT-031 Revocation

- Clause: EXP-19 (cert section 6)
- Preconditions: A revocation list with serial 7.
- Input: Certificates with serial 7 and 8.
- Expected: Serial 7 is refused and serial 8 is accepted.

## TC-CERT-032 Authority scope

- Clause: EXP-20 (cert section 6)
- Preconditions: An authority trusted for `*.corp.example.com` only.
- Input: Its certificate for `db.corp.example.com` and for `db.other.example.com`.
- Expected: The first is accepted and the second refused.

## TC-CERT-033 Short nonce

- Clause: EXP-2 (cert section 2.1.1); EXP-G25 (cert section 2.1.1)
- Preconditions: A signed certificate with a nonce of 15 bytes, and one of 16.
- Input: Present each.
- Expected: The first is refused and the second accepted.

## TC-CERT-034 Private key form

- Clause: EXP-21 (cert section 2.5)
- Preconditions: An RSA and an ECDSA certificate with their private keys.
- Input: Encode each private form, parse it and add it to the agent of this library.
- Expected: The fields are the type, the certificate blob and then `mpint d, iqmp, p, q` for RSA and `mpint d` for
  ECDSA, and the agent signs.

## TC-CERT-035 Truncated and oversized blob

- Clause: EXP-6 (cert section 3.1); GoldBull design
- Preconditions: A raw client.
- Input: A certificate cut after each field in turn, one with trailing bytes and one with a field length of
  4294967295.
- Expected: Each gets USERAUTH_FAILURE and no exception leaves the connection.
