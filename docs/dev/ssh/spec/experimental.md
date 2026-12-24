# SSH experimental draft requirements

Requirements paraphrased from Internet-Drafts that have not become RFCs. A draft can change or lapse at any time, so
each feature here is experimental, ships apart from the RFC-based features and is off by default. Each requirement
has an id, a strength (the draft's RFC 2119 keyword) and a source.

The strict key exchange draft is covered in [the transport requirements](transport.md), and the expired drafts behind
AES-GCM names, delayed compression and SFTP in [the algorithm requirements](algorithms.md) and
[the SFTP requirements](sftp.md). Two of the AES-GCM names, `aes128-gcm@openssh.com` and `aes256-gcm@openssh.com`, are
an exception to the rule above: offered by default and not marked. Rows here also cite RFC 4253, 4648, 4716, 9212 and
10042.

Strength "Design" marks a GoldBull design choice: its source column names the section or gap that supports
or explains it, or says "GoldBull design" when no document does. A rule the source states without a keyword is
listed as MUST, and advice worded without a keyword as SHOULD.

## Pinned revisions

Read on the IETF Datatracker on 22 December 2026, when each was the latest revision. A release re-checks every
pinned revision and records changes before it keeps a draft feature.

| Short name | Feature | Draft | State |
|---|---|---|---|
| cert | Certificates | draft-ietf-sshm-cert-03 | working group, expires 21 May 2027 |
| hostkey-update | Host key rotation | draft-ietf-sshm-hostkey-update-02 | working group, expires 21 May 2027 |
| chacha | ChaCha20-Poly1305 | draft-ietf-sshm-chacha20-poly1305-04 | working group, **expired** 27 November 2026 |
| composite | Composite signatures | draft-ietf-sshm-composite-sigs-01 | working group, expires 21 May 2027 |
| sshsig | Signature files | draft-ietf-sshm-sshsig-format-00 | working group, expires 21 May 2027 |
| mldsa | ML-DSA | draft-sfluhrer-ssh-mldsa-08 | individual, expires 1 March 2027 |
| mlkem | ML-KEM alone | draft-harrison-sshm-mlkem-04 | individual, expires 21 June 2027 |
| kemauth | KEM user authentication | draft-liu-sshm-kem-userauth-00 | individual, expires 29 April 2027 |
| server-algs | Server algorithm preference | draft-bider-ssh-server-algs-00 | individual, expires 27 April 2027 |
| preauth | Pre-authentication | draft-gutmann-ssh-preauth-06 | individual, expires 4 February 2027 |
| rfc4716 draft | RFC 4716 revision | draft-josefsson-ssh-rfc4716-00 | individual, expires 21 May 2027 |
| cnsa | CNSA 2.0 profile | draft-becker-cnsa2-ssh-profile-08 | individual, expires 6 June 2027 |
| lamps | Composite construction | draft-ietf-lamps-pq-composite-sigs-19 | dated 21 April 2026 |

Drafts whose requirements are on other pages:

| Feature | Draft | State |
|---|---|---|
| Strict key exchange | draft-ietf-sshm-strict-kex-03 | working group, expires 21 May 2027 |
| AES-GCM names | draft-miller-sshm-aes-gcm-01 | expired 14 May 2026 |
| Delayed compression | draft-miller-secsh-compression-delayed-00 | dated 23 November 2006, expired |
| SFTP | draft-ietf-secsh-filexfer-02, -03, -04, -05 and -13 | expired between 2002 and 2007 |
| SFTP extensions | draft-ietf-secsh-filexfer-extensions-00 | expired 22 July 2006 |

| Id | Strength | Requirement | Source |
|---|---|---|---|
| EXP-1 | Design | Each feature on this page is off by default and marked experimental. | GoldBull design |

## Certificates

The key type strings are `ssh-rsa-cert`, `ecdsa-sha2-nistp256-cert`, `-nistp384-cert`, `-nistp521-cert`,
`ssh-dss-cert`, `ssh-ed25519-cert` and `ssh-ed448-cert`. The Ed25519 and Ed448 forms are not offered
([algorithm requirements](algorithms.md)). A blob holds the type, `string nonce`, the public key fields, `uint64` serial,
`uint32` role (1 user, 2 host), `string` identifier, `string` principals (itself a list of strings), `uint64` valid
after, `uint64` valid before, `string` critical options, `string` extensions, `string` reserved, `string` signature
key and `string` signature (section 2.1). Public key fields are `mpint e, n` for RSA and `string` curve name,
`string Q` for ECDSA.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| EXP-2 | MUST | The nonce is at least 16 bytes; 32 is typical. | cert section 2.1.1 |
| EXP-3 | MUST | The CA signature covers everything from the key type through the signature key. | cert section 2.1.1 |
| EXP-4 | MUST NOT | A certificate is not accepted as a CA key. | cert section 2.1.1 |
| EXP-5 | MUST | Verify the CA signature before any authentication or authorization decision. | cert section 3.1 |
| EXP-6 | MUST | Check form, role, validity interval, at least one accepted principal and every critical option. | cert section 3.1 |
| EXP-7 | MUST | Refuse a certificate with a critical option that is not recognised or supported. | cert sections 2.1.1 and 2.4 |
| EXP-8 | MUST | Ignore unknown extensions and any content of `reserved`. | cert sections 2.1.1 and 2.3 |
| EXP-9 | MUST | Options and extensions are name and value string pairs, sorted by name, each name once; a text value is a string nested in the value, a flag has an empty value. | cert section 2.2 |
| EXP-10 | MUST NOT | Without `permit-agent-forwarding`, `permit-port-forwarding`, `permit-pty`, `permit-user-rc` or `permit-X11-forwarding`, a server does not enable that feature. | cert section 2.3 |
| EXP-11 | MUST | `force-command` replaces the command of `exec` and `shell` and overrides the subsystem name. | cert section 2.4 |
| EXP-12 | MUST | With `source-address`, a comma list of CIDR ranges and wildcard addresses, refuse other source addresses. | cert section 2.4 |
| EXP-13 | MUST | With `verify-required`, a signature that lacks user verification is refused. | cert section 2.4 |
| EXP-14 | MUST | A host certificate has role host and lists the name or address the client used; a user certificate has role user. | cert sections 3.3 and 3.4 |
| EXP-15 | MAY | A client that cannot accept a host certificate treats it as the plain host key. | cert section 3.3 |
| EXP-16 | MUST | Signatures use the rules of the plain key type; `rsa-sha2-256-cert` and `rsa-sha2-512-cert` are negotiation names and never key types. | cert sections 2.1.5.1 and 3.2 |
| EXP-17 | SHOULD | Refuse `ssh-dss-cert` and CA signatures made with `ssh-rsa` by default, through allow lists. | cert section 6 |
| EXP-18 | SHOULD | Enforce a maximum for principals and check key value sizes. | cert sections 2.1.1 and 3.1 |
| EXP-19 | SHOULD | Offer revocation, for example a list of refused serial numbers or certificates. | cert section 6 |
| EXP-20 | RECOMMENDED | CA trust has a scope, such as a domain set, and local limits are never widened by a certificate. | cert section 6 |
| EXP-21 | MUST | The private form is key type, `string` certificate blob, then `mpint d` (ECDSA) or `mpint d, iqmp, p, q` (RSA). | cert section 2.5 |

The draft says each format equals the `-cert-v01@openssh.com` name (sections 2.1.2 to 2.1.5). The registered names
are offered beside those names, and the type string inside a blob is always the name it was signed with (Design).

## Host key rotation

Two global requests sent after user authentication (hostkey-update section 2).

| Id | Strength | Requirement | Source |
|---|---|---|---|
| EXP-22 | MUST NOT | Neither request is sent before SSH_MSG_USERAUTH_SUCCESS. | hostkey-update section 2 |
| EXP-23 | MUST | `hostkeys` carries the server's public key blobs without a reply request, each key once, at most once per connection. | hostkey-update section 2.1 |
| EXP-24 | SHOULD | A client asks for proof of keys it does not know; it MAY drop keys no longer listed. | hostkey-update section 2.1 |
| EXP-25 | MUST | `hostkeys-prove` asks for a reply and lists unique keys; the answer is failure, or one signature per key in the same order. | hostkey-update section 2.2 |
| EXP-26 | MUST | Each signature covers `string "hostkeys-prove-0"`, `string` session identifier, `string` host key. | hostkey-update section 2.2 |
| EXP-27 | MUST | Verify every signature before a new key is recorded; after a failure reply trust none of them. | hostkey-update sections 2.2 and 5.2 |
| EXP-28 | MUST | Both requests are implemented together. | hostkey-update section 5.2 |
| EXP-29 | MUST | If key exchange used an RSA algorithm, RSA proofs use the same one; `ssh-rsa` makes the request fail. With a non-RSA host key, use `rsa-sha2-256` or `rsa-sha2-512`. | hostkey-update section 2.2.1 |
| EXP-30 | MAY | Support `hostkeys-00@openssh.com` and `hostkeys-prove-00@openssh.com`; a vendor-named proof signs that vendor name. | hostkey-update sections 2.2.2 and 2.4 |
| EXP-31 | SHOULD | A peer that announced `hostkeys` (value `0`) in SSH_MSG_EXT_INFO is addressed by the standard names. | hostkey-update section 2.4 |
| EXP-32 | SHOULD | Limit the number of keys accepted in either message and keep signing free of timing leaks. | hostkey-update sections 5.3 and 5.5 |

A client that negotiates server preference also follows EXP-70 and EXP-71.

## ML-DSA

Names `ssh-mldsa-44`, `ssh-mldsa-65`, `ssh-mldsa-87`. Key blob `string` name, `string` public key (1312, 1952 or
2592 bytes); signature `string` name, `string` signature (2420, 3309 or 4627 bytes). .NET 10 provides `MLDsa`, with a
context argument on signing and verification; offer the names only when `MLDsa.IsSupported`.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| EXP-33 | MUST | Sign and verify with pure ML-DSA (FIPS 204) and an empty context. | mldsa sections 6 and 8 |
| EXP-34 | MUST | Reject a signature of the wrong length before verifying it. | mldsa section 8 |
| EXP-35 | SHOULD | Support `ssh-mldsa-65`; 44 and 87 are MAY. | mldsa section 3 |
| EXP-36 | SHOULD | A stored private key keeps its 32-byte seed form. Private key formats are outside the draft. | mldsa section 5 |

The SSHFP algorithm numbers are still to be assigned (section 9), so no SSHFP record is written for these keys.

## Composite signatures

`ssh-mldsa44-ed25519` is not offered because .NET 10 has no Ed25519. `ssh-mldsa87-p384` is built from `MLDsa` and
`ECDsa`. The .NET `CompositeMLDsa` class is marked experimental (SYSLIB5006) and its Windows support starts in
.NET 11, so it is not used.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| EXP-37 | MUST | The public key is `string` name, `string` composite key; for P-384 the composite is 2592 bytes of ML-DSA-87 key, then `string Q` (uncompressed point). | composite sections 4.1.2.1 and 4.1.3 |
| EXP-38 | MUST | The composite private key is the 32-byte ML-DSA seed then `mpint d`, sent to an agent as name, public, private. | composite sections 4.1.2.2 and 4.1.4 |
| EXP-39 | MUST | The signed bytes M' are `CompositeAlgorithmSignatures2025`, the label `COMPSIG-MLDSA87-ECDSA-P384-SHA512`, one byte of context length (0), then SHA-512 of the message. | composite sections 4.2.1 and 4.2.2 |
| EXP-40 | MUST | ML-DSA-87 signs M' with the label as its context; ECDSA P-384 signs M' with SHA-384. | composite section 4.2.2.2; lamps section 6 |
| EXP-41 | MUST | The signature value is 4627 bytes of ML-DSA, then `mpint r`, `mpint s`, inside the usual name and string form. | composite sections 4.2.2.2 and 4.2.2.3 |
| EXP-42 | MUST | Both parts verify, or the signature is rejected. | composite section 4.2.2.4 |
| EXP-43 | MUST NOT | Component keys are not shared with plain or other composite keys. | composite section 7 |
| EXP-44 | SHOULD NOT | A system that relies on strong unforgeability does not use this key type. | composite section 7 |
| EXP-45 | MUST | Certificates are `ssh-mldsa87-p384-cert`, with the composite key as one `string` after the nonce; the private form appends it as a string to the certificate blob. | composite section 5 |

## ML-KEM key exchange

Names `mlkem512-sha256`, `mlkem768-sha256`, `mlkem1024-sha384` (section 3.1), registered as MAY (section 5). Messages
SSH_MSG_KEX_KEM_INIT (30) with `string C_INIT`, the ephemeral encapsulation key, and SSH_MSG_KEX_KEM_REPLY (31) with
`string K_S`, `string S_REPLY` (ciphertext) and the signature. Offer them only when `MLKem.IsSupported`.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| EXP-46 | MUST | The server checks the length of `C_INIT` and the FIPS 203 section 7.2 key checks; failure disconnects with KEY_EXCHANGE_FAILED. | mlkem section 3 |
| EXP-47 | MUST | The client checks the ciphertext length and the FIPS 203 section 7.3 checks; failure disconnects the same way. | mlkem section 3 |
| EXP-48 | MUST | H hashes V_C, V_S, I_C, I_S, K_S, C_INIT, S_REPLY and K_PQ, each as a `string`, with the hash function the method name ends with. | mlkem section 3 |
| EXP-49 | MUST | Keys derive as in RFC 4253 section 7.2 with K_PQ encoded as a `string`. | mlkem sections 3 and 3.1 |

## KEM user authentication

Method `publickey-kem`. The request carries user, service, the method, `string` algorithm and `string` public key
blob, with no probe flag. The server answers SSH_MSG_USERAUTH_KEM_CHALLENGE (60) with algorithm, blob and `string`
ciphertext; the client answers SSH_MSG_USERAUTH_KEM_RESPONSE (61) with `string ca` (section 4.1).

| Algorithm | Public key format | Key bytes | Ciphertext bytes |
|---|---|---|---|
| `ssh-mlkem-512-hmac-sha256` | `ssh-mlkem-512` | 800 | 768 |
| `ssh-mlkem-768-hmac-sha256` | `ssh-mlkem-768` | 1184 | 1088 |
| `ssh-mlkem-1024-hmac-sha256` | `ssh-mlkem-1024` | 1568 | 1568 |

The blob is `string` format name, `string` encapsulation key (section 5.2).

| Id | Strength | Requirement | Source |
|---|---|---|---|
| EXP-50 | MUST | The server checks algorithm, key form and authorization before it encapsulates; the key passes the FIPS 203 section 7.2 checks and matches the algorithm. | kemauth sections 4.1 and 5 |
| EXP-51 | MUST | The challenge repeats algorithm and blob byte for byte, with a new encapsulation every time. | kemauth section 4.1 |
| EXP-52 | MUST | The client checks both echoes, the ciphertext length and the FIPS 203 section 7.3 checks, and otherwise sends no response. | kemauth sections 4.1, 4.3 and 5.2 |
| EXP-53 | MUST | `ca` is HMAC-SHA256, keyed with the 32-byte shared secret, over `ssh-publickey-kem-client-auth` (raw), `string` session identifier, the request payload, the challenge payload and byte 61. | kemauth sections 4.2 and 5.3 |
| EXP-54 | MUST | Compare `ca` in constant time, check its length, and check again that the key is still authorized. | kemauth section 4.2 |
| EXP-55 | MUST | Reject any of the three messages that carries trailing bytes. | kemauth section 4.1 |
| EXP-56 | MUST | One pending challenge per attempt, bound to user, service, algorithm, blob and ciphertext; it is used once and dropped on a new request, timeout or disconnect. | kemauth section 4.3 |
| EXP-57 | MUST | A wrong value fails with partial success false; a right one succeeds or returns partial success true when more factors are needed. | kemauth section 4.3 |
| EXP-58 | SHOULD | A response with no pending challenge disconnects; it never authenticates. | kemauth section 4.3 |
| EXP-59 | SHOULD | Support ML-KEM-768; 512 and 1024 are MAY. | kemauth section 5.1 |
| EXP-60 | MUST NOT | A client or server that requires this method does not fall back to a method it disallows. | kemauth sections 6 and 7.3 |
| EXP-61 | SHOULD | Bound attempts, encapsulation work and pending state, and erase secrets. | kemauth sections 4.3 and 7.2 |

`server-sig-algs` does not cover these names (section 6). Certificates and the agent are outside the draft. Appendix A
gives a test vector with fixed encapsulation randomness, which `MLKem` does not let a caller set.

## Server algorithm preference

| Id | Strength | Requirement | Source |
|---|---|---|---|
| EXP-62 | MAY | A client puts `server-algs-c`, a server `server-algs-s`, in `kex_algorithms`; neither sends the other's. | server-algs section 3.1 |
| EXP-63 | MUST | Recognise the peer's indicator at any position, and never select it as a method or guess with it. | server-algs section 3.1 |
| EXP-64 | MUST | Apply only when both indicators are in the two KEXINIT messages of the same round. | server-algs section 3.2 |
| EXP-65 | MUST | Then the server's order replaces the client's for the eight algorithm lists; other selection rules stay. | server-algs section 4 |
| EXP-66 | MUST | A cipher with its own authentication needs no common MAC, and a failed negotiation ends without a retry in client order. | server-algs section 4 |
| EXP-67 | MUST | If both were in the first exchange, other two-sided negotiations such as `delay-compression` use server order; `server-sig-algs` is unaffected. | server-algs section 7 |
| EXP-68 | MUST | Guessed packet rules do not change. | server-algs section 8 |
| EXP-69 | MUST | The exchange hash uses the KEXINIT payloads exactly as sent. | server-algs section 10 |
| EXP-70 | MUST NOT | After a client sent `server-algs-c` in the first exchange, a server that knows this draft does not limit the host keys it publishes to the algorithms the client listed. | server-algs section 6 |
| EXP-71 | MUST | A client that sent it accepts a host key advertisement that also holds keys with other algorithms. | server-algs section 6 |

A client MAY ignore those keys (section 6). The client SHOULD leave out host key algorithms for which it has no trusted key or CA (section 6).

## Pre-authentication

A shared secret is proved in the identification string comments before any SSH message.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| EXP-72 | MUST | The server comment starts with `C=` and a new 64-bit random challenge in base64 without padding (11 characters); the client comment starts with `R=` and the response; other entries follow a comma. | preauth section 3 |
| EXP-73 | MUST | The HMAC key is SHA-256 of `string` challenge and `string` secret; the response is the base64, without padding, of the first 8 bytes of HMAC-SHA256 of the challenge as sent. | preauth section 3 |
| EXP-74 | Design | Without a correct response the server closes the connection and sends no SSH message; the response is compared in constant time. | preauth sections 2.1 and 3 |
| EXP-75 | SHOULD NOT | The secret is not a password or other authentication value. | preauth section 3 |
| EXP-76 | SHOULD | Limit the rate of failed attempts. | preauth section 7 |

The draft warns that an on-path observer can test guesses of the secret offline (section 7), so the secret needs high
entropy. It has no test vectors yet (section 4).

## Signature files

The SSHSIG blob is the 6 bytes `SSHSIG`, `uint32` version 1, `string` public key, `string` namespace, `string`
reserved, `string` hash algorithm and `string` signature (section 4). The signature covers `SSHSIG`, `string`
namespace, `string` reserved, `string` hash algorithm and `string` H(message) (section 5).

| Id | Strength | Requirement | Source |
|---|---|---|---|
| EXP-77 | MUST | The armored form starts with `-----BEGIN SSH SIGNATURE-----` and ends with `-----END SSH SIGNATURE-----`; bytes that are hashed or compared use LF line ends. Base64 SHOULD wrap at 76 characters. | sshsig section 3 |
| EXP-78 | MUST | Reject a higher version and an empty namespace; the hash is `sha256` or `sha512`; RSA uses `rsa-sha2-256` or `rsa-sha2-512`, never `ssh-rsa`. | sshsig sections 4 and 7 |
| EXP-79 | RECOMMENDED | Verify with a locally trusted key; the embedded key only helps to find it. | sshsig section 7 |
| EXP-80 | Design | The caller states the expected namespace and the accepted algorithms; a different namespace fails. | sshsig sections 4 and 7 |

Verifiers ignore a non-empty `reserved` value (sections 4 and 5).

## RFC 4716 revision

The draft keeps the file format of RFC 4716, whose requirements are KEY-9 to KEY-17 in
[the key requirements](keys.md).

| Id | Strength | Requirement | Source |
|---|---|---|---|
| EXP-81 | MUST | The body may hold a certificate blob as well as a public key blob. | rfc4716 draft section 3.4 |

Its fingerprint is still MD5 (section 4); KEY rules for the SHA-256 default stay.

## CNSA 2.0 profile

A separate optional profile from the RFC 9212 one in [the algorithm requirements](algorithms.md). The draft states
that it is not an IETF standard and has no consensus (section 1). It needs both `MLKem` and `MLDsa` support. Its `mlkem1024-sha384` is ML-KEM alone, not the hybrid
`mlkem1024nistp384-sha384`. `aes256-gcm@openssh.com` is offered by default.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| EXP-82 | MUST | Only `mlkem1024-sha384`, `ssh-mldsa-87`, and `AEAD_AES_256_GCM` or `aes256-gcm@openssh.com` are negotiated, each first in its list. | cnsa sections 4.1, 5.2, 5.3 and 5.4 |
| EXP-83 | MUST | Cipher and MAC are `AEAD_AES_256_GCM` both, or `aes256-gcm@openssh.com` with no MAC; the tag is 16 bytes and no counter value repeats. | cnsa sections 5.4 and 7 |
| EXP-84 | MUST NOT | No key exchange value is used twice. | cnsa section 5.2 |
| EXP-85 | MUST NOT | No trust on first use of a host key; keys SHOULD come with certificates. | cnsa section 5.3 |
| EXP-86 | MUST | Users authenticate, SHOULD by public key with `ssh-mldsa-87` and MAY by password; `hostbased`, `keyboard-interactive` and `none` are not used. | cnsa section 6 |
| EXP-87 | SHOULD | Both sides use `server-sig-algs`; a server that sends it MUST list `ssh-mldsa-87`. | cnsa section 6 |
| EXP-88 | MUST NOT | A rekey does not change the cipher algorithms. | cnsa section 8 |

## ChaCha20-Poly1305

Not offered: the class library has no SSH form of the cipher, and the draft has expired. A consumer can plug it in,
so the cipher contract must be able to express the following.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| EXP-89 | MUST | 64 key bytes: the first 32 encrypt the packet body, the last 32 the 4-byte length. | chacha section 6 |
| EXP-90 | MUST | The nonce is the sequence number as a `uint64`; block counter 0 for the length and the Poly1305 key, 1 onwards for the body. | chacha section 6 |
| EXP-91 | MUST | The tag covers encrypted length and body and is checked, in constant time, before the body is decrypted. | chacha section 7 |
| EXP-92 | MUST | No separate MAC is negotiated. | chacha section 5 |
| EXP-93 | MUST | A plugged-in ChaCha20-Poly1305 cipher is used with strict key exchange or another Terrapin mitigation whenever the peer supports one. | chacha section 10 |

## Spec gaps

| Id | Where | Silent or ambiguous | Choice and reason |
|---|---|---|---|
| EXP-G1 | cert section 2.1.1 | Whether the validity bounds are inclusive. | Valid when `after <= now < before`; all ones never ends. The narrower reading at the end of life. |
| EXP-G2 | cert section 2.4 | No syntax for wildcard addresses. | CIDR, or `*` and `?` over the canonical text; anything else, and an empty list, matches nothing. Fails closed. |
| EXP-G3 | cert section 3.3 | Case and wildcard rules for host principals. | Exact match, ignoring ASCII case for host names; no wildcards. The draft asks for presence in the list. |
| EXP-G4 | cert sections 2.1.1 and 3.1 | An empty principal list. | Refused, since no principal can be accepted. |
| EXP-G5 | cert section 2.2 | What a receiver does with unsorted or repeated names. | Refuse: the certificate is not well formed. |
| EXP-G6 | cert section 3.3 | Downgrade to a plain key is optional. | The key is then trusted only by the plain key rules, and the certificate failure is logged. |
| EXP-G7 | hostkey-update sections 2.1 and 2.3 | Whether certificates may be advertised, and what a second advertisement means. | Plain keys only; other entries and later advertisements are ignored. Section 2.3 lists plain formats. |
| EXP-G8 | composite sections 4.1 and 4.1.2.1 | The general text follows the lamps raw concatenation; the layout shows `string Q`. | `string Q`; the draft's example key length (2693 bytes) agrees. |
| EXP-G9 | composite section 4.2.2.2 | The ECDSA hash is not stated. | SHA-384, from the lamps algorithm definition the draft maps. |
| EXP-G10 | mlkem section 3 | RFC 4253 section 7.2 encodes K as `mpint`, the draft hashes a `string`. | `string` in both places, as RFC 10042 does. |
| EXP-G11 | kemauth section 8 | Names and the registry are provisional. | Use the draft's names, experimental only; a later revision may change them. |
| EXP-G12 | server-algs section 11 | The indicators are unregistered names without `@domain`. | Send them only when the feature is enabled. |
| EXP-G13 | preauth section 3 | The base64 alphabet is not named, and `+` and `/` are not alphanumeric. | The RFC 4648 section 4 alphabet, without padding. |
| EXP-G14 | preauth section 3 | Which challenge bytes go into the key derivation. | The 11 characters as sent, as for the HMAC input. |
| EXP-G15 | preauth section 3 | A client that sends its line first cannot answer. | With the feature on, the client waits for the server's line. |
| EXP-G16 | sshsig section 4 | The text says the blob is encoded as a string before base64; the example has no outer length. | No outer length, following the example. |
| EXP-G17 | sshsig section 3 | Reading CR LF, and data after the blob or footer. | Accept CR LF on read and write LF; reject trailing blob bytes. |
| EXP-G18 | cnsa section 4.1 | Two cipher names are both to be first. | A caller orders the two; either order passes. |
| EXP-G19 | cnsa sections 4.1 and 6 | Compression is not named, and `none` authentication is barred although clients use it to list methods. | Offer compression `none`; send no `none` request under the profile. |
| EXP-G20 | cnsa section 5.4 | The set lists an empty MAC list, while RFC 4253 section 7.1 has each algorithm list name at least one. | Offer `AEAD_AES_256_GCM` as the MAC name; it is ignored when the other cipher is chosen. |
| EXP-G21 | hostkey-update sections 5.3 and 5.5 | EXP-32 asks for a limit on the number of keys and gives no value. | GoldBull design: a setting, 16 keys by default and from 1 to 1024. A larger advertisement is ignored and a larger proof request fails. |
| EXP-G22 | hostkey-update section 2.1 | A client MAY drop keys no longer listed; nothing is said of the key the connection used. | Removal is off by default and never removes the key in use. |
| EXP-G23 | hostkey-update section 2.2.1 | With a non-RSA host key either RSA hash may sign a proof. | `rsa-sha2-512`. |
| EXP-G24 | sshsig section 3 | Whether text after the armor footer affects the signature. | It is not part of the signature block and is not read. |
| EXP-G25 | cert section 2.1.1 | What a receiver does with a nonce under 16 bytes. | Refuse the certificate. |
| EXP-G26 | preauth section 3 | No minimum length for the shared secret. | GoldBull design: at least 16 bytes; a shorter one stops the start. |
| EXP-G27 | kemauth sections 4.1 and 4.3 | No reason code where the draft rejects a message or disconnects. | PROTOCOL_ERROR. |
| EXP-G28 | cert section 2.1.1, EXP-18 | A receiver should enforce a maximum for principals; no number is given. | 256 principals of at most 256 bytes each by default (GoldBull design). |
| EXP-G29 | cert sections 2.3 and 2.4 | An empty value for a flag is described per option, not as a general rule. | Refuse a certificate in which a known flag has a value. |
| EXP-G30 | hostkey-update section 2.2, EXP-27 | Trusting none is stated for a failed request; for signatures the draft says to verify each. | One bad signature rejects every key of that proof. |
| EXP-G31 | composite section 7, EXP-44 | It warns systems that rely on strong unforgeability and states no rule about identifiers. | Signature bytes are never used as identifiers. |
| EXP-G32 | kemauth sections 4.3 and 7.2, EXP-61 | It asks for bounds and names no numbers. | 6 attempts per connection and 60 seconds per challenge by default (GoldBull design). |
| EXP-G33 | RFC 4716 section 3.4, rfc4716 draft section 3.4 | RFC 4716 already allows a certificate format identifier in the body. | The stable key package reads public key blobs only, as a matter of packaging; certificate bodies come with the certificate package. |
| EXP-G34 | cert section 2.3 | `permit-port-forwarding` speaks of TCP forwarding only. | The server forwards TCP only, so without it every forwarding of the server is refused. A channel type of a consumer is for its handler to judge. |
| EXP-G35 | cert section 2.4 | Nothing is said of an empty `force-command`, one with a null byte, or a server that cannot run it. | An empty one runs nothing, one with a null byte refuses the certificate, and nothing else runs in its place. |
| EXP-G36 | cert section 2.4 | Whether `source-address` may hold a plain address, and how one is compared. | A plain address is compared by value, a wildcard with the canonical text; a network with bits beyond its prefix names nobody. |
| EXP-G37 | cert section 2.4 | `verify-required` speaks of key types that are not offered. | No signature here says that the user was verified, so such a certificate is refused. |
| EXP-G38 | RFC 9987 section 5.6.1, cert section 3.2 | The RSA signature flags are stated for `ssh-rsa` keys only. | They apply to `ssh-rsa-cert` keys too, which would otherwise sign with SHA-1 only. |
| EXP-G39 | cert sections 2.1.1 and 3.1, EXP-18 | No key sizes are given. | GoldBull design: RSA from 2048 to 16384 bits, DSA from 1024 to 3072 bits with a 160-bit subgroup (section 6 says SSH DSA uses a fixed 1024-bit key; the 1024 to 3072 range is our own design), ECDSA points on their curve. |
| EXP-G40 | cert section 6, EXP-20 | The scope of an authority is recommended without a form, and domain names are its only example. | Patterns with `*` and `?` over the principal that is accepted, a user name as well as a host name; an authority without any is refused unless it is allowed every name. |
| EXP-G41 | cert section 3.3, EXP-15 | The downgrade to the plain key is for a certificate the client cannot verify; a revoked one and one of another role are not named. | Neither is downgraded: the host is refused. |
| EXP-G42 | cert section 6, EXP-19 | No mechanism revokes a certificate, and nothing says when a client looks. | Serial numbers, a replaceable checker and revoked known-hosts keys, at every host key check and before a kept connection is used again. A certificate that has only run out ends no kept connection. |
| EXP-G43 | cert section 6 | How a client comes to trust an authority. | By the trust options, within their scope, and by a known-hosts authority entry for its host and port only. |
| EXP-G44 | sshsig sections 4 and 7 | Certificates as signing keys are not addressed, and a signer may answer with another algorithm than it was asked for. | A signature that names another algorithm makes no file, so a certificate signer makes none. |
| EXP-G45 | sshsig sections 3 and 7 | No maximum size of a signature file is given. | 256 KiB (GoldBull design). |
| EXP-G46 | sshsig sections 4 and 7, EXP-78 | Only `ssh-rsa` is named as the RSA algorithm that is not allowed. | `x509v3-ssh-rsa` also signs with SHA-1 and is refused with it. |
| EXP-G47 | preauth section 3 | What a client that holds a secret does when the server sends no challenge, or one of another form. | It connects without answering; the proof says nothing about the server. |
| EXP-G48 | preauth sections 2.1 and 7 | How a server turns away a client it refuses for its own limits, before any answer. | The connection is closed without an identification line or a message. |
| EXP-G60 | hostkey-update sections 2.1 and 5.1 | Which connections a client may learn keys from is left to it. | Only one whose plain host key the verifier trusted by itself and the known-hosts store of the client holds; not after an unknown-key policy accepted it, nor after a certificate. |
| EXP-G61 | hostkey-update section 2.1 | Nothing is said of a listed key that the client holds as revoked. | It is neither asked for nor added. A revocation that only the verifier knows applies when the key is presented. |
| EXP-G62 | GoldBull design | The connection hooks that carry the feature are plug-ins and may fail. | A hook that fails takes no part in that connection and is logged; what the connection checks is unchanged. |
