# SSH algorithm and key exchange requirements

Requirements for key exchange, host key and signature, cipher, MAC and compression algorithms, paraphrased from the
documents below. Packet framing and negotiation are in [the transport requirements](transport.md). Each requirement
has an id, a strength (the source's RFC 2119 keyword) and a source.

Sources:

- RFC 4253, 4344, 4419, 4432, 5647, 5656, 6668, 8268, 8332, 8709, 8731, 8758, 9142, 9212, 9941, 10042
- RFC 8732, GSS-API key exchange: its methods are covered with authentication
- RFC 1950 and 1951, the zlib and deflate formats
- draft-miller-sshm-aes-gcm-01 (10 November 2025, expired 14 May 2026)
- draft-miller-secsh-compression-delayed-00 (23 November 2006, expired)
- draft-ietf-sshm-chacha20-poly1305-04 (26 May 2026, expired 27 November 2026)

The three drafts are expired. The first two are kept because the names they describe are widely deployed; as
draft-based names they are experimental and off by default all the same, except `aes128-gcm@openssh.com` and
`aes256-gcm@openssh.com`, which a project decision puts in the default set. The third is read only for what an
extension contract must be able to express.

Strength "Design" marks a GoldBull design choice: its source column names the section or gap that supports
or explains it, or says "GoldBull design" when no document does. A rule the source states without a keyword is
listed as MUST, and advice worded without a keyword as SHOULD.

## What is offered

The libraries use only algorithms that the .NET 10 class library provides
(`System.Security.Cryptography`, checked on Microsoft Learn). An algorithm it does not provide is not offered; a
consumer can add it through the public contracts.

| Provided by .NET 10 | Not provided by .NET 10 |
|---|---|
| ECDH and ECDSA on NIST P-256, P-384, P-521 | X25519 and X448 (the `X25519DiffieHellman` class is .NET 11) |
| RSA, DSA | Ed25519, Ed448 |
| ML-KEM (`MLKem`, subject to `MLKem.IsSupported`) | finite-field Diffie-Hellman, sntrup761 |
| AES (CBC, ECB, GCM), 3DES | Blowfish, Twofish, Serpent, IDEA, CAST-128, ARCFOUR |
| HMAC with SHA-1, SHA-2 and MD5 | the SSH form of ChaCha20-Poly1305 |

AES counter mode is built on the .NET AES block cipher. It is a mode of operation, not a new primitive.

`ECDiffieHellman.DeriveRawSecretAgreement` gives the raw shared secret that SSH needs. A `ChaCha20Poly1305` class
exists, but it takes a 96-bit nonce and authenticates in one fixed layout, so it cannot produce the SSH construction.

Status values: **modern** is offered by default; **legacy** is off by default and ships in a separate
legacy package that a consumer adds; **optional** is off by default, ships outside the legacy package and is used only
once a consumer registers it; **experimental** comes from an Internet-Draft, is marked experimental and is off
by default; **forbidden** is never offered; **not offered** has no implementation of ours. The two `@openssh.com` GCM
names are modern by decision, although only an expired draft names them.

## Key exchange methods

| Name | Status | RFC 9142 | Source |
|---|---|---|---|
| `mlkem768nistp256-sha256` | modern | not listed (RFC 10042: SHOULD) | RFC 10042 section 2.3.1 |
| `mlkem1024nistp384-sha384` | modern | not listed (RFC 10042: SHOULD) | RFC 10042 section 2.3.2 |
| `ecdh-sha2-nistp256`, `-nistp384`, `-nistp521` | modern | SHOULD | RFC 5656 section 6.3 |
| `rsa2048-sha256` | optional | MAY | RFC 4432 section 6 |
| `rsa1024-sha1` | forbidden | MUST NOT | RFC 4432 section 5, RFC 9142 sections 3.3 and 4 |
| `ecdh-sha2-<OID>`, other curves | not offered | MAY | RFC 5656 section 6.3 |
| `ecmqv-sha2` | not offered | MAY | RFC 5656 section 6.4 |
| `curve25519-sha256` | optional | SHOULD | RFC 8731 section 3 |
| `curve448-sha512` | not offered | MAY | RFC 8731 section 3 |
| `mlkem768x25519-sha256` | not offered | not listed (RFC 10042: SHOULD) | RFC 10042 section 2.3.3 |
| `sntrup761x25519-sha512` | not offered | not listed (RFC 9941: SHOULD) | RFC 9941 section 3 |
| `diffie-hellman-group14-sha256` | optional | MUST | RFC 8268 section 3 |
| `diffie-hellman-group16-sha512` | optional | SHOULD | RFC 8268 section 3 |
| `diffie-hellman-group15-sha512`, `17` | not offered | MAY | RFC 8268 section 3 |
| `diffie-hellman-group18-sha512` | optional | MAY | RFC 8268 section 3 |
| `diffie-hellman-group-exchange-sha256` | optional | MAY | RFC 4419 section 4.2 |
| `diffie-hellman-group-exchange-sha1` | optional | SHOULD NOT | RFC 4419 section 4.1 |
| `diffie-hellman-group14-sha1` | optional | MAY | RFC 4253 section 8.2 |
| `diffie-hellman-group1-sha1` | optional | SHOULD NOT | RFC 4253 section 8.1 |
| `ext-info-c`, `ext-info-s` | marker | SHOULD | RFC 9142 section 3.5 |

| Id | Strength | Requirement | Source |
|---|---|---|---|
| ALG-1 | MAY | Methods not listed in RFC 9142 may be implemented. | RFC 9142 sections 3 and 4 |
| ALG-2 | Design | SHA-1 methods are never in a default list; when a consumer adds one, it goes last. | RFC 9142 sections 1.1 and 3.4 |
| ALG-3 | SHOULD | Default lists hold no method below 112 bits of security strength. | RFC 9142 section 3 |

## ECDH and ECDSA curves

| Id | Strength | Requirement | Source |
|---|---|---|---|
| ALG-4 | MUST | Support nistp256, nistp384 and nistp521. | RFC 5656 section 10.1 |
| ALG-5 | MUST | Name these three by those strings, not by OID. | RFC 5656 section 6.1 |
| ALG-6 | SHOULD | Let an administrator disable any curve. | RFC 5656 section 8.1 |
| ALG-7 | MUST | The hash is SHA-256 up to 256 bits, SHA-384 up to 384 bits, SHA-512 above. | RFC 5656 section 6.2.1 |

## ECDH key exchange

Messages: client SSH_MSG_KEX_ECDH_INIT (30) with `string Q_C`; server SSH_MSG_KEX_ECDH_REPLY (31) with
`string K_S`, `string Q_S`, `string signature`. The exchange hash is over `string V_C, V_S, I_C, I_S, K_S, Q_C, Q_S`
and `mpint K`, where the identification strings exclude CR and LF and `I_C`, `I_S` are the KEXINIT payloads.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| ALG-8 | MUST | Send uncompressed points and reject compressed ones. | RFC 5656 section 4, ALG-G3 |
| ALG-9 | MUST | Validate every received public key; a failure fails the exchange. | RFC 5656 section 4 |
| ALG-10 | MUST | K is the x coordinate of the shared point, taken as an integer. | RFC 5656 section 4 |
| ALG-11 | MUST | The server signs H with its host key; the client verifies it. | RFC 5656 section 4 |
| ALG-12 | SHOULD | Use a new ephemeral key for each exchange and dispose of it when the exchange ends. | RFC 5656 section 9 |

## ML-KEM hybrid key exchange

Messages: SSH_MSG_KEX_HYBRID_INIT (30) with `string C_INIT` = ML-KEM public key then ECDH public key;
SSH_MSG_KEX_HYBRID_REPLY (31) with `string K_S`, `string S_REPLY` = ML-KEM ciphertext then ECDH public key,
`string signature`.

| Method | ML-KEM | ECDH | HASH | K_CL length |
|---|---|---|---|---|
| `mlkem768nistp256-sha256` | 768 | nistp256 | SHA-256 | 32 |
| `mlkem1024nistp384-sha384` | 1024 | nistp384 | SHA-384 | 48 |
| `mlkem768x25519-sha256` (not offered) | 768 | X25519 | SHA-256 | 32 |

| Id | Strength | Requirement | Source |
|---|---|---|---|
| ALG-13 | MUST | The server checks the length of C_INIT and runs the FIPS 203 encapsulation key checks. | RFC 10042 section 2.1 |
| ALG-14 | MUST | The client checks the length of S_REPLY before decapsulating. | RFC 10042 section 2.1 |
| ALG-15 | MUST | A failed check or decapsulation disconnects with KEY_EXCHANGE_FAILED. | RFC 10042 section 2.1 |
| ALG-16 | MUST | Check the ECDH part as the standalone method does. | RFC 10042 section 2.1 |
| ALG-17 | MUST | `K = HASH(K_PQ \|\| K_CL)`, both fixed-length big-endian byte arrays, not mpints. | RFC 10042 section 2.4 |
| ALG-18 | MUST | H is over `string V_C, V_S, I_C, I_S, K_S, C_INIT, S_REPLY, K`; K is a string. | RFC 10042 section 2.5 |
| ALG-19 | MUST | Keys are derived as in RFC 4253 section 7.2 with K encoded as a string. | RFC 10042 section 2.5 |
| ALG-20 | REQUIRED | Generate new ECDH and ML-KEM keys for every connection and encapsulate anew for every exchange. | RFC 10042 section 5 |

## RSA key exchange

Optional. It gives no forward secrecy (RFC 9142 section 5). The server sends first: SSH_MSG_KEXRSA_PUBKEY (30) with
`string K_S`, `string K_T`; the client answers SSH_MSG_KEXRSA_SECRET (31) with `string` encrypted secret; the server
ends with SSH_MSG_KEXRSA_DONE (32) with `string signature`.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| ALG-21 | MUST | K_T is encoded as `ssh-rsa` and has at least 2048 bits for `rsa2048-sha256`. | RFC 4432 sections 4 and 6 |
| ALG-22 | MUST | The client picks K in `0 <= K < 2^(KLEN - 2*HLEN - 49)` and encrypts it as an mpint. | RFC 4432 section 4 |
| ALG-23 | MUST | Encrypt with RSAES-OAEP, MGF1 with the method hash, empty label. | RFC 4432 section 4 |
| ALG-24 | MUST | A decryption error disconnects, and should use KEY_EXCHANGE_FAILED. | RFC 4432 section 4 |
| ALG-25 | MUST | H is over `V_C, V_S, I_C, I_S, K_S, K_T`, the encrypted secret (strings) and `mpint K`. | RFC 4432 section 4 |
| ALG-26 | SHOULD | Use a transient key for as few exchanges as possible; never reuse it as a host key. | RFC 4432 section 8 |

## Public key and signature algorithms

| Name | Status | Key format | Source |
|---|---|---|---|
| `rsa-sha2-512` | modern | `ssh-rsa` | RFC 8332 section 3 |
| `rsa-sha2-256` | modern | `ssh-rsa` | RFC 8332 section 3 |
| `ecdsa-sha2-nistp256`, `384`, `521` | modern | same as name | RFC 5656 section 3 |
| `ssh-rsa` (SHA-1) | legacy | `ssh-rsa` | RFC 4253 section 6.6 |
| `ssh-dss` (SHA-1) | legacy | `ssh-dss` | RFC 4253 section 6.6 |
| `ssh-ed25519` | optional | same as name | RFC 8709 section 3 |
| `ssh-ed448` | not offered | same as name | RFC 8709 section 3 |
| `pgp-sign-rsa`, `pgp-sign-dss` | not offered | OpenPGP | RFC 4253 section 6.6 |

Encodings:

| Name | Public key blob | Signature |
|---|---|---|
| `ssh-rsa` family | `string "ssh-rsa"`, `mpint e`, `mpint n` | `string name`, `string S` |
| `ssh-dss` | `string "ssh-dss"`, `mpint p, q, g, y` | `string "ssh-dss"`, `string` of r then s, 160 bits each |
| `ecdsa-sha2-*` | `string "ecdsa-sha2-id"`, `string id`, `string Q` | `string name`, `string` holding `mpint r`, `mpint s` |

| Id | Strength | Requirement | Source |
|---|---|---|---|
| ALG-76 | MUST | Public key blobs and signatures of these names are encoded as the table above shows. | RFC 4253 section 6.6, RFC 5656 section 3.1 |

| Id | Strength | Requirement | Source |
|---|---|---|---|
| ALG-27 | MUST | `rsa-sha2-256` and `-512` sign with RSASSA-PKCS1-v1_5 and SHA-256 or SHA-512. | RFC 8332 section 3 |
| ALG-28 | MUST | S is as long as the RSA modulus. A verifier may accept a shorter S with leading zeros dropped. | RFC 8332 section 3 |
| ALG-29 | MUST | The signature name matches the algorithm name in the authentication request. | RFC 8332 section 3.2 |
| ALG-30 | MUST | For a host key, the server sends the `ssh-rsa` blob and the negotiated signature name. | RFC 8332 section 3.1 |
| ALG-31 | SHOULD | A server that accepts `rsa-sha2-*` sends `server-sig-algs`. | RFC 8332 section 3.3 |
| ALG-32 | MAY | Without `server-sig-algs`, a client may fall back to `ssh-rsa`. Ours does so only with legacy enabled. | RFC 8332 section 3.3 |
| ALG-33 | MUST | ECDSA uses the SHA-2 hash of ALG-7. | RFC 5656 section 3.1.1 |
| ALG-34 | Design | RSA keys below 2048 bits are refused; with legacy enabled, keys of 1024 bits or more are accepted under `ssh-rsa`, and the `rsa-sha2` names keep 2048. | RFC 9142 sections 1.2.3 and 3, ALG-G5 |
| ALG-74 | Design | RSA keys above 16384 bits are refused. | ALG-G5 |

Signing operates on H, or on the authentication data, and the algorithm applies its own hash (RFC 4253 section 8).

## Ciphers

| Name | Status | Key, IV, block (bytes) | Source |
|---|---|---|---|
| `aes128-gcm`, `aes256-gcm` | experimental | 16 or 32, 12, 16 | draft-miller-sshm-aes-gcm-01 section 2 |
| `aes128-gcm@openssh.com`, `aes256-gcm@openssh.com` | modern | as above | draft-miller-sshm-aes-gcm-01 section 2 |
| `AEAD_AES_128_GCM`, `AEAD_AES_256_GCM` | modern | as above | RFC 5647 section 6 |
| `aes128-ctr`, `aes192-ctr`, `aes256-ctr` | modern | 16, 24 or 32, 16, 16 | RFC 4344 section 4 |
| `aes128-cbc`, `aes192-cbc`, `aes256-cbc` | legacy | 16, 24 or 32, 16, 16 | RFC 4253 section 6.3 |
| `3des-cbc` | legacy | 24, 8, 8 | RFC 4253 section 6.3 |
| `3des-ctr` | not offered | 24, 8, 8 | RFC 4344 section 4 |
| `arcfour`, `arcfour128`, `arcfour256` | forbidden | stream | RFC 8758 section 2 |
| `none` | forbidden | none | RFC 4253 section 6.3 |
| Blowfish, Twofish, Serpent, IDEA, CAST-128 names | not offered | | RFC 4253 section 6.3, RFC 4344 section 4 |
| `chacha20-poly1305`, `chacha20-poly1305@openssh.com` | not offered | 64, 0, see below | draft-ietf-sshm-chacha20-poly1305-04 |

| Id | Strength | Requirement | Source |
|---|---|---|---|
| ALG-35 | MUST NOT | The `arcfour` ciphers are not used. | RFC 8758 section 2 |
| ALG-36 | SHOULD | CTR: the counter starts at the IV as a big-endian integer of one block. | RFC 4344 section 4 |
| ALG-37 | MUST | CTR: increment once per block, wrap modulo 2^L, carry over between packets; the counter is not sent. | RFC 4344 section 4 |
| ALG-38 | MUST | CBC uses one IV per direction, chained across packets. 3DES uses outer chaining. | RFC 4253 section 6.3 |
| ALG-39 | MUST | 3DES is three-key encrypt, decrypt, encrypt with 8 key bytes each. | RFC 4253 section 6.3 |
| ALG-77 | Design | Offer by default, in order: `AEAD_AES_256_GCM`, `aes256-gcm@openssh.com`, `AEAD_AES_128_GCM`, `aes128-gcm@openssh.com`, `aes256-ctr`, `aes192-ctr`, `aes128-ctr`. | RFC 4253 section 7.1, RFC 5647 section 5.1, ALG-G11 |

The order of ALG-77 puts the stronger key first, and at each strength the RFC name before the draft name. An AEAD name
is also a MAC name (ALG-49), so one stays first of all: the MAC lists then name the AEAD choices ahead of the HMAC
ones, in the order of the ciphers, and both negotiations pick the same name.

## AES-GCM

| Id | Strength | Requirement | Source |
|---|---|---|---|
| ALG-40 | MUST | The packet length is sent in clear and authenticated as associated data. | RFC 5647 sections 7.2 and 7.3 |
| ALG-41 | MUST | Encrypt padding length, payload and padding; their total is a multiple of 16. | RFC 5647 section 7.2 |
| ALG-42 | MUST | The full 16-byte tag goes in the MAC field. | RFC 5647 sections 5.2 and 6.3 |
| ALG-43 | MUST | Derive the 12-byte IV with letters `A`, `B` and the key with `C`, `D`; no MAC key. | RFC 5647 section 5.1 |
| ALG-44 | MUST | The IV is 4 fixed bytes and a 64-bit counter incremented after each packet, modulo 2^64. | RFC 5647 section 7.1, RFC 9212 section 8.1 |
| ALG-45 | MUST | No IV is used twice with a key. | RFC 5647 section 4.1, RFC 9212 section 8.1 |
| ALG-46 | MUST | Release no plaintext before the tag verifies. | RFC 5647 section 4.2 |
| ALG-47 | MUST | `aes*-gcm` names appear only in the cipher lists, never in the MAC lists. | draft-miller-sshm-aes-gcm-01 section 2 |
| ALG-48 | MUST | When such a mode is selected as the highest preference of the cipher lists, MAC negotiation is skipped, and a failure to agree on a MAC does not fail the connection. | draft-miller-sshm-aes-gcm-01 section 2, ALG-G16 |
| ALG-49 | MUST | `AEAD_AES_*_GCM` must be chosen as both cipher and MAC, or as neither. | RFC 5647 section 5.1 |

## MAC algorithms

| Name | Status | Digest, key (bytes) | Source |
|---|---|---|---|
| `hmac-sha2-256` | modern | 32, 32 | RFC 6668 section 2 |
| `hmac-sha2-512` | modern | 64, 64 | RFC 6668 section 2 |
| `hmac-sha1` | legacy | 20, 20 | RFC 4253 section 6.4 |
| `hmac-sha1-96` | legacy | 12, 20 | RFC 4253 section 6.4 |
| `hmac-md5` | legacy | 16, 16 | RFC 4253 section 6.4 |
| `hmac-md5-96` | legacy | 12, 16 | RFC 4253 section 6.4 |
| `none` | forbidden | 0, 0 | RFC 4253 section 6.4 |

| Id | Strength | Requirement | Source |
|---|---|---|---|
| ALG-50 | MUST | A `-96` MAC sends the first 96 bits of the HMAC. | RFC 4253 section 6.4 |
| ALG-51 | RECOMMENDED | Support `hmac-sha2-256`. `hmac-sha2-512` is optional. | RFC 6668 section 2 |
| ALG-52 | MAY | SHA-2 MACs may be preferred over the REQUIRED `hmac-sha1`. | RFC 6668 section 2 |

## Compression

| Name | Status | Starts | Source |
|---|---|---|---|
| `none` | modern | always | RFC 4253 section 6.2 |
| `zlib@openssh.com` | experimental | after user authentication | draft-miller-secsh-compression-delayed-00 section 3 |
| `zlib` | legacy | after NEWKEYS | RFC 4253 section 6.2 |
| `delay-compression` (an extension, not a name) | modern, not preferred | after user authentication | [transport](transport.md) TRN-105 to TRN-110 |

| Id | Strength | Requirement | Source |
|---|---|---|---|
| ALG-53 | MUST | zlib is RFC 1950 and 1951; the context starts after a key exchange and spans packets. | RFC 4253 section 6.2 |
| ALG-54 | MUST | Flush at the end of each packet so all its data is output. | RFC 4253 section 6.2 |
| ALG-55 | MUST | A `zlib@openssh.com` server compresses every packet after USERAUTH_SUCCESS. | draft-miller-secsh-compression-delayed-00 section 3 |
| ALG-56 | MUST | The client compresses every packet it sends after receiving USERAUTH_SUCCESS. | draft-miller-secsh-compression-delayed-00 section 3 |
| ALG-57 | SHOULD | Compression stays on across later key exchanges. | draft-miller-secsh-compression-delayed-00 section 3 |

## RFC 9212 CNSA profile

The optional CNSA profile (RFC 9212) restricts an otherwise normal connection.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| ALG-58 | MUST | The key exchange is `ecdh-sha2-nistp384` or `diffie-hellman-group15` or `16-sha512`, else terminate. | RFC 9212 section 5 |
| ALG-59 | MUST | Host and user keys use `ecdsa-sha2-nistp384` or `rsa-sha2-512`. | RFC 9212 sections 5, 7.1 and 7.2 |
| ALG-60 | MUST | RSA moduli are 3072 or 4096 bits; other sizes are not accepted. | RFC 9212 sections 7.1 and 7.2 |
| ALG-61 | MUST | Cipher and MAC lists are `AEAD_AES_256_GCM` both, or `aes256-gcm@openssh.com` with no MAC. | RFC 9212 section 5 |
| ALG-62 | MUST NOT | No trust on first use of a host key. | RFC 9212 section 7.1 |
| ALG-63 | MUST NOT | A rekey does not change the cipher algorithms. | RFC 9212 section 9 |
| ALG-64 | MUST NOT | Ephemeral values are never reused, and secrets are destroyed after use. | RFC 9212 section 6 |
| ALG-65 | MUST | Only `publickey` and `password` authentication; `none` and others are not used. | RFC 9212 section 7.2 |
| ALG-66 | MUST NOT | `diffie-hellman-group14-sha256` is not used. | RFC 9212 section 5 |

Without Diffie-Hellman, our profile has `ecdh-sha2-nistp384` only, which the profile allows. Both ciphers of ALG-61
are offered by default.

## What an extension contract must express

These algorithms are not built in. A consumer can plug them in, so the contracts must be able to carry what each needs;
`Ssh.Algorithms.BouncyCastle` supplies curve25519, finite-field Diffie-Hellman and `ssh-ed25519`. No other
implementation requirement follows from this section.

| Algorithm | Messages and flow | Sizes, hash and encoding | Source |
|---|---|---|---|
| `curve25519-sha256` | ECDH messages 30, 31 | keys and secret 32 bytes, SHA-256, K as mpint | RFC 8731 section 3 |
| `curve448-sha512` | ECDH messages 30, 31 | keys and secret 56 bytes, SHA-512, K as mpint | RFC 8731 section 3 |
| `sntrup761x25519-sha512` | ECDH messages 30, 31 | Q_C 1190, Q_S 1071, SHA-512, K as string | RFC 9941 section 3 |
| `ecdh-sha2-<OID>` | ECDH messages 30, 31 | name is the prefix plus the dotted curve OID, at most 64 characters; hash by curve size | RFC 5656 sections 6.1 to 6.3 |
| `ecmqv-sha2` | messages 30, 31; implicit server authentication | the ECC host key takes part in the agreement; the reply carries an HMAC tag over H; K as mpint | RFC 5656 sections 5 and 6.4 |
| GSS-API methods | 30 to 34, 40 and 41; token rounds | needs a GSS context and a MIC over H, see [authentication](authentication.md) | RFC 4462 section 2.1, RFC 8732 section 5.1 |
| `3des-ctr` | cipher | 24-byte key, counter mode over an 8-byte block | RFC 4344 section 4 |
| `mlkem768x25519-sha256` | hybrid messages 30, 31 | SHA-256, K as string | RFC 10042 section 2 |
| fixed-group DH | KEXDH_INIT 30, REPLY 31 | mpint e, f, K; hash by name | RFC 4253 section 8, RFC 8268 section 3 |
| group exchange | 34, 31, 32, 33: two round trips | hash by name; sizes and group in H | RFC 4419 sections 3 and 5 |
| `ssh-ed25519`, `ssh-ed448` | host key and user authentication | keys 32 or 57, signatures 64 or 114 bytes | RFC 8709 sections 4 to 6 |
| `chacha20-poly1305` | replaces cipher and MAC | see below | draft-ietf-sshm-chacha20-poly1305-04 sections 5 to 7 |

A key type such as `ssh-mldsa44-ed25519` or `ssh-ed25519-cert` uses the key type contract in
[the key requirements](keys.md), with the certificate layout of [the experimental requirements](experimental.md).

So a key exchange contract must let a method: choose its message numbers within 30 to 49; run more than one round
trip; let either side send first; add its own fields to H; pick its hash; encode K as mpint or string; declare what
host key it needs; and abort with a reason code.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| ALG-67 | MUST | Curve25519/448: K is the 32 or 56 output bytes read as a big-endian unsigned integer. | RFC 8731 section 3.1 |
| ALG-68 | MUST | Curve25519/448: abort on a wrong key length or an all-zero result. | RFC 8731 section 3 |
| ALG-69 | MUST | sntrup761: `K = SHA-512(KEM key \|\| X25519 result)`; wrong lengths abort. | RFC 9941 section 3 |
| ALG-70 | RECOMMENDED | Accept `sntrup761x25519-sha512@openssh.com` as an alias. | RFC 9941 section 3 |
| ALG-71 | MUST | DH: both public values satisfy `1 < value < p - 1`. | RFC 8268 section 4 |
| ALG-72 | MUST | Group exchange: accept K only if `1 < K < p - 1`. | RFC 4419 section 3 |
| ALG-73 | MUST NOT | Group exchange: moduli under 2048 bits are not used. | RFC 9142 section 3.2.1 |

`chacha20-poly1305` (draft-ietf-sshm-chacha20-poly1305-04), which a cipher contract must be able to express:

- 64 bytes of derived key material used as two 32-byte keys; no IV is derived (section 6).
- No MAC is negotiated and the MAC lists are ignored (section 5).
- The nonce is the packet sequence number as a 64-bit big-endian value, so the cipher needs the sequence number
  (section 6).
- The 4-byte length is encrypted with the second key and must be decrypted on its own before the rest arrives
  (sections 6 and 7).
- A 16-byte Poly1305 tag covers the encrypted length and payload; it is checked in constant time before decrypting
  (section 7).
- It depends on a Terrapin mitigation such as strict key exchange (section 10).

| Id | Strength | Requirement | Source |
|---|---|---|---|
| ALG-75 | Design | A cipher contract declares key and IV lengths, block size for padding, whether the length field counts toward that alignment, how the length is read (encrypted with the stream, clear, or separately encrypted), the tag length and whether it replaces the MAC, and it gets the sequence number per packet. | ALG-G14 |

## Spec gaps

| Id | Source | Readings | Choice and reason |
|---|---|---|---|
| ALG-G1 | RFC 9142 sections 3.2.2 and 4 | `diffie-hellman-group14-sha256` is MUST. | Not met by default: .NET 10 has no finite-field DH. `Ssh.Algorithms.BouncyCastle` adds it; without it, peers that offer only DH cannot connect. |
| ALG-G2 | RFC 4253 sections 6.3, 6.4, 6.6, 6.5 | `3des-cbc`, `hmac-sha1`, `ssh-dss` and group1/14 SHA-1 are REQUIRED; later documents deprecate SHA-1 and small DSA. | Follow the later documents: legacy or not offered, never default. |
| ALG-G3 | RFC 5656 section 4 | A receiver must accept compressed points, or compression is only the sender's option. | Send uncompressed, reject compressed: .NET has no point decompression, and field arithmetic of our own would be a hand-written primitive. |
| ALG-G4 | RFC 4344 section 4 | CTR is a mode .NET does not offer by name. | Build CTR for `aes128-ctr`, `aes192-ctr` and `aes256-ctr` on the .NET AES block cipher: a mode, not a new primitive. `3des-ctr` is not offered. |
| ALG-G5 | RFC 8332, RFC 4253 section 6.6 | No RSA size limits. | Minimum 2048 bits, or 1024 under `ssh-rsa` with legacy enabled (ALG-34); maximum 16384 to bound the cost of a peer's key (ALG-74). |
| ALG-G6 | RFC 10042 section 2.1 | The text says the client aborts after the server's checks on C_INIT. | The side that runs a check aborts; only the server receives C_INIT, so only the server can check it. |
| ALG-G7 | RFC 10042 section 2.1 | ECDH points may be compressed. | Fixed uncompressed lengths only, as ALG-G3. |
| ALG-G8 | RFC 4253 section 6.2 | "Partial flush" names a zlib mode .NET may not expose. | Flush the `ZLibStream` after each packet; every byte of the packet must be decodable from the output so far (ALG-54). |
| ALG-G9 | draft-miller-secsh-compression-delayed-00 section 3 | The server cannot know which client packets were sent before SUCCESS arrived. | Our client sends nothing else while an authentication request is unanswered; our server expects compression from the next packet. |
| ALG-G10 | draft-miller-secsh-compression-delayed-00 section 3 | Whether the stream starts fresh at activation. | It starts fresh, as the `zlib` context does. |
| ALG-G11 | RFC 5647 section 5.1, draft-miller-sshm-aes-gcm-01 section 2 | The `@openssh.com` GCM names are only mentioned, not defined, by these documents. | Treat them as identical to the draft names, including the negotiation rules. |
| ALG-G12 | RFC 5647 section 7.1 | What happens when the invocation counter would repeat. | Rekey long before; the packet limits of TRN-70 make a repeat impossible. |
| ALG-G13 | RFC 9142 section 3 | Says nothing of hybrid ML-KEM methods. | Follow RFC 10042; prefer them over plain ECDH. |
| ALG-G14 | draft-ietf-sshm-chacha20-poly1305-04 sections 6 and 7 | Padding alignment is not stated; the example aligns without the length field. | A contract declares both (above). |
| ALG-G15 | RFC 5656 section 2 and 6.2 | Example names an ECDH method `ecdsa-sha2-nistp256`. | Editorial; ECDH names are `ecdh-sha2-*` (section 6.3). |
| ALG-G16 | draft-miller-sshm-aes-gcm-01 section 2 | "Selected as the highest preference" may mean the negotiated cipher or the first entry of both lists. | The cipher negotiated for that direction, however it was ranked. |
| ALG-G17 | RFC 9212 section 5, ALG-G1 | ALG-58 names two finite-field methods that .NET 10 cannot provide. | Under the profile the libraries offer `ecdh-sha2-nistp384` only; the two group methods are accepted when a consumer plugs them in. |
| ALG-G18 | RFC 10042 sections 2.3 and 2.4 | ALG-17 does not name the hash of each hybrid method. | SHA-256 over a 32 byte K_CL for `mlkem768nistp256-sha256`; SHA-384 over a 48 byte K_CL for `mlkem1024nistp384-sha384`. |
