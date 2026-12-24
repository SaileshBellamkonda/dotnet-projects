# SSH key requirements

Requirements for host key verification through DNS, public key files, certificates, the public key subsystem, the
agent protocol and the key files of this library. Paraphrased from RFC 4251 (architecture), RFC 5280 (certificate paths), RFC 4255, 6594 and 7479 (SSHFP), RFC 4716 (public
key file), RFC 6187 (X.509 certificates), RFC 4819 and 7076 (public key subsystem), RFC 9987 (agent) and RFC 7468
(PKCS#8 text form). Each requirement has an id, a strength (the source's RFC 2119 keyword) and a source. Key blob encodings and signature formats are in the algorithm requirements.

Strength "Design" marks a GoldBull design choice: its source column names the section or gap that supports
or explains it, or says "GoldBull design" when no document does. A rule the source states without a keyword is
listed as MUST, and advice worded without a keyword as SHOULD.

## Host keys in DNS (SSHFP)

The SSHFP record (type 44) holds an algorithm number, a fingerprint type and the digest of the public key blob
(RFC 4255 sections 3 to 3.2).

| Algorithm | Key | Source |
|---|---|---|
| 1 | RSA | RFC 4255 section 3.1.1 |
| 2 | DSS | RFC 4255 section 3.1.1 |
| 3 | ECDSA | RFC 6594 section 3.2.1 |
| 4 | Ed25519 | RFC 7479 section 2 |

Fingerprint type 1 is SHA-1 (RFC 4255 section 3.1.2) and 2 is SHA-256 (RFC 6594 section 3.1.1).

| Id | Strength | Requirement | Source |
|---|---|---|---|
| KEY-1 | MAY | A client looks up SSHFP records and accepts the key on a matching algorithm and fingerprint. | RFC 4255 section 2.1 |
| KEY-2 | MUST | Both the algorithm number and the digest of the key match. | RFC 4255 section 2.3 |
| KEY-3 | MUST NOT | Trust no key from a record that DNSSEC did not authenticate. | RFC 4255 section 2.4 |
| KEY-4 | MUST | A client that does not validate DNSSEC itself reaches the validating resolver over a secure transport. | RFC 4255 section 2.4 |
| KEY-5 | SHOULD | The order of verification methods (local file, DNS) is configurable. | RFC 4255 section 2.2 |
| KEY-6 | SHOULD | With names that are not fully qualified, check the local file first. | RFC 4255 sections 2.2 and 4 |
| KEY-7 | SHOULD | Support SHA-256 fingerprints. | RFC 6594 section 4.1 |
| KEY-8 | MUST | Prefer SHA-256 over SHA-1; a SHA-256 mismatch rejects the key without trying SHA-1. | RFC 6594 section 4.1 |

The .NET class library has no DNSSEC-aware resolver, so the lookup is a pluggable resolver that reports whether the
answer was validated (Design).

## Public key files

| Id | Strength | Requirement | Source |
|---|---|---|---|
| KEY-9 | MUST | First line `---- BEGIN SSH2 PUBLIC KEY ----`, last line `---- END SSH2 PUBLIC KEY ----`. | RFC 4716 section 3.2 |
| KEY-10 | MUST NOT | No line is longer than 72 bytes without its terminator. | RFC 4716 sections 3, 3.3 and 3.4 |
| KEY-11 | SHOULD | Read CR, LF and CRLF line ends; write the platform's own. | RFC 4716 section 3.1 |
| KEY-12 | MUST | Headers are `Tag: value`; tags are at most 64 bytes, case-insensitive ASCII. | RFC 4716 section 3.3 |
| KEY-13 | MUST | Header values are UTF-8 of at most 1024 bytes; a trailing `\` continues the line. | RFC 4716 section 3.3 |
| KEY-14 | MUST | Ignore unknown headers. `x-` tags are private. | RFC 4716 sections 3.3 and 3.3.3 |
| KEY-15 | SHOULD | Preserve unknown headers when rewriting a file. | RFC 4716 section 3.3 |
| KEY-16 | MUST | A `Comment` value works with or without surrounding quotes; matching quotes are removed. | RFC 4716 section 3.3.2 |
| KEY-17 | MUST | The body is base64 of the public key blob (`string` format name, then key data). | RFC 4716 section 3.4; certificate bodies: EXP-G33 of the experimental requirements |

The fingerprint of RFC 4716 section 4 is the MD5 of the key blob, written as 16 colon-separated hex octets. It is
for comparison with old tools only.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| KEY-68 | Design | The default fingerprint of this library is SHA-256. | RFC 6594 section 4.1 |

## X.509 certificates

The names are `x509v3-ssh-dss`, `x509v3-ssh-rsa`, `x509v3-rsa2048-sha256` and `x509v3-ecdsa-sha2-[identifier]`.
The key blob is `string name`, `uint32` certificate count, that many DER certificates as `string`, `uint32` OCSP
count and that many DER OCSP responses (RFC 6187 sections 2 and 2.1).

| Id | Strength | Requirement | Source |
|---|---|---|---|
| KEY-18 | MUST | The sender's certificate is first and matches the algorithm; each next one certifies the one before. | RFC 6187 section 2.1 |
| KEY-19 | MUST | All intermediates are sent; the root may be left out. | RFC 6187 section 2.1 |
| KEY-20 | MUST NOT | No more OCSP responses than certificates; their order is free. | RFC 6187 section 2.1 |
| KEY-21 | MUST | Verify the chain per RFC 5280 against configured trust roots. | RFC 6187 section 2.1 |
| KEY-22 | SHOULD | Do not use revoked certificates. Log the attempt with time, certificate identity and address. | RFC 6187 section 5 |
| KEY-23 | RECOMMENDED | Reject a certificate whose issuer uses OCSP when no response can be had; log it. | RFC 6187 sections 2.1 and 5 |
| KEY-24 | MUST | A present KeyUsage has `digitalSignature` set. | RFC 6187 section 2.2.1 |
| KEY-25 | MUST | A present ExtendedKeyUsage is honoured: client `1.3.6.1.5.5.7.3.21`, server `.22`. | RFC 6187 section 2.2.2 |
| KEY-26 | MUST | Hash the certificate and OCSP bytes exactly as sent. | RFC 6187 section 4 |
| KEY-27 | RECOMMENDED | Match the server name against dNSName or iPAddress entries of the subject alternative name. | RFC 6187 section 4 |
| KEY-28 | MUST | `x509v3-rsa2048-sha256` keys are at least 2048 bits. | RFC 6187 section 3.3 |

Signatures are those of the matching plain algorithm, except that `x509v3-rsa2048-sha256` signs with SHA-256 and
names the signature `rsa2048-sha256`. Mapping a certificate to a user name is local policy (RFC 6187 section 4).

## Public key subsystem

Subsystem `publickey` (version 2, RFC 4819) and `publickey@p6r.com` (version 3 with certificates and namespaces,
RFC 7076). Every packet is `uint32 length`, `string name`, data.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| KEY-29 | MUST | Both sides first send `version`, use the lower one and send it only once. | RFC 4819 section 3.4 |
| KEY-30 | MUST | The client waits for the acknowledgement before the next request. | RFC 4819 section 3.2 |
| KEY-31 | MUST | Every request ends with a `status` (code, description, language), after its data. | RFC 4819 sections 3.3 and 4.3 |
| KEY-32 | MUST | An unknown request gets a status and does not close the subsystem. | RFC 4819 section 3.3 |
| KEY-33 | MUST | Operations act only on the authenticated user's keys. | RFC 4819 sections 3 and 5 |
| KEY-34 | SHOULD | Refuse the subsystem to users who may not use it, such as a restricted key. | RFC 4819 section 3.1 |
| KEY-35 | MUST | An unimplemented critical attribute fails the add with ATTRIBUTE_NOT_SUPPORTED. | RFC 4819 section 4.1 |
| KEY-36 | MUST | `add` without overwrite on an existing key returns KEY_ALREADY_PRESENT. | RFC 4819 section 4.1 |
| KEY-37 | MUST | A connection from a host outside the `from` list is denied. | RFC 4819 section 4.1 |
| KEY-38 | SHOULD | A client cannot override restrictions an administrator set by overwriting a key. | RFC 4819 section 5 |
| KEY-39 | SHOULD | Offer to disable password authentication once the first key is added. | RFC 4819 section 1 |
| KEY-40 | MUST | A certificate add or remove that the user may not do, and any other action against the access controls, returns ACTION_NOT_AUTHORIZED (195). | RFC 7076 sections 4.1, 4.2 and 6 |
| KEY-67 | MUST | A user who may not create the namespace an add request names gets CANNOT_CREATE_NAMESPACE (196). | RFC 7076 sections 4.1 and 5.1 |
| KEY-41 | MUST | `add-certificate` and `remove-certificate` carry exactly one `namespace`. | RFC 7076 sections 4.1 and 4.2 |

Requests are `add`, `remove`, `list` and `listattributes` (RFC 4819 section 4), plus `add-certificate`,
`remove-certificate`, `list-certificates` and `list-namespaces` (RFC 7076 section 4). Version 3 adds an attribute
list to `remove` and `list` (RFC 7076 section 5). The namespace `ssh` is the default, names are UTF-8 of at most
300 characters (RFC 7076 section 3.3).

Attributes (RFC 4819 section 4.1): `comment`, `comment-language` (directly after its comment), `command-override`,
`subsystem`, `x11`, `shell`, `exec`, `agent`, `env`, `from`, `port-forward`, `reverse-forward`. Restricting ones
SHOULD be critical. An empty `command-override` denies `exec` and `shell`; an empty `subsystem`, `port-forward` or
`reverse-forward` list denies all of that kind.

Status codes: 0 success, 1 access denied, 2 storage exceeded, 3 version not supported, 4 key not found, 5 key not
supported, 6 key already present, 7 general failure, 8 request not supported, 9 attribute not supported (RFC 4819
section 3.3.1), 192 certificate not found, 193 certificate not supported, 194 certificate already present, 195
action not authorized, 196 cannot create namespace (RFC 7076 section 3.1).

## Agent protocol

A message is `uint32 length`, `byte type`, contents. The client asks and the agent replies in order (RFC 9987
sections 3 and 5).

| Request | Number | Reply | Number | Source |
|---|---|---|---|---|
| REQUEST_IDENTITIES | 11 | IDENTITIES_ANSWER | 12 | RFC 9987 section 5.5 |
| SIGN_REQUEST (`key`, `data`, `flags`) | 13 | SIGN_RESPONSE | 14 | RFC 9987 section 5.6 |
| ADD_IDENTITY, ADD_ID_CONSTRAINED | 17, 25 | SUCCESS or FAILURE | 6, 5 | RFC 9987 section 5.2 |
| REMOVE_IDENTITY, REMOVE_ALL_IDENTITIES | 18, 19 | SUCCESS or FAILURE | 6, 5 | RFC 9987 section 5.4 |
| ADD_SMARTCARD_KEY (and constrained), REMOVE | 20, 26, 21 | SUCCESS or FAILURE | 6, 5 | RFC 9987 sections 5.2.6 and 5.4 |
| LOCK, UNLOCK (`passphrase`) | 22, 23 | SUCCESS or FAILURE | 6, 5 | RFC 9987 section 5.7 |
| EXTENSION (`string name`, data) | 27 | SUCCESS, EXTENSION_FAILURE, EXTENSION_RESPONSE | 6, 28, 29 | RFC 9987 section 5.8 |

Numbers 0 to 4, 7 to 10, 15, 16 and 24 are reserved and 240 to 255 are private (RFC 9987 section 8.1.1).

| Id | Strength | Requirement | Source |
|---|---|---|---|
| KEY-42 | MUST | Unknown or unsupported requests get FAILURE. | RFC 9987 section 5.1 |
| KEY-43 | MUST | An unknown key type in an add request gets FAILURE. | RFC 9987 section 5.2 |
| KEY-44 | MUST | An unknown constraint aborts parsing and refuses the request. | RFC 9987 section 5.2.7 |
| KEY-45 | SHOULD | Adding a present key replaces its constraints with the new ones. | RFC 9987 section 5.2 |
| KEY-46 | SHOULD | Honour remove-all and token removal regardless of policy. | RFC 9987 section 5.4 |
| KEY-47 | MUST | A sign request with unsupported flags or a refused confirmation gets FAILURE. | RFC 9987 section 5.6 |
| KEY-48 | MUST | A locked agent does no signing until unlocked with the same passphrase. | RFC 9987 section 5.7 |
| KEY-49 | SHOULD | After a wrong unlock passphrase, delay the next attempt, longer as failures follow one another. | RFC 9987 section 10 |
| KEY-50 | SHOULD | Only the owner can reach the agent endpoint (socket permissions or pipe security). | RFC 9987 sections 6 and 10 |
| KEY-51 | SHOULD | Load only trusted token provider libraries, and keep them away from other keys. | RFC 9987 section 10 |
| KEY-52 | Design | Clear private key buffers when a key is removed or the agent stops. Protection against dumps and debuggers is left to deployment. | RFC 9987 section 10 (memory exposure); GoldBull design (clearing) |
| KEY-53 | MUST | Private extension and constraint names use `name@domain`. | RFC 9987 sections 5.2.7.3 and 5.8 |
| KEY-66 | Design | An agent message over 256 KiB, configurable, closes the connection. | KEY-G8 |
| KEY-69 | MUST | A key added with a lifetime constraint is removed when that time has passed. | RFC 9987 section 5.2.7.1 |
| KEY-70 | MUST | A key added with the confirm constraint signs only after the user confirms that use; a refused confirmation gets FAILURE. | RFC 9987 sections 5.2.7.2 and 5.6 |
| KEY-71 | Design | The agent endpoint is not opened when its access cannot be limited to its owner. | RFC 9987 section 10 |
| KEY-72 | Design | A forwarded agent socket on a server is reachable only by the user of the session and is removed when the session ends. | RFC 9987 section 10 (access); GoldBull design (removal) |
| KEY-81 | MUST | REQUEST_IDENTITIES is answered with IDENTITIES_ANSWER: a count and, for each key, its blob and comment. | RFC 9987 section 5.5 |
| KEY-82 | MUST | An add request carries the key type name and then the key data of that type, in the order given below. | RFC 9987 section 5.2 |
| KEY-83 | MUST | A sign request is answered with SIGN_RESPONSE holding a signature over exactly the data sent. | RFC 9987 section 5.6 |
| KEY-84 | MUST | The agent answers requests in the order it receives them. | RFC 9987 sections 3 and 5 |
| KEY-85 | MUST | Signature flag 0x02 asks for `rsa-sha2-256` and 0x04 for `rsa-sha2-512`. | RFC 9987 sections 5.6.1 and 8.3 |
| KEY-86 | MUST | REMOVE_IDENTITY removes the key with the given blob and no other, and is answered with SUCCESS; for a key that is not held the answer is FAILURE. | RFC 9987 section 5.4 |
| KEY-87 | SHOULD | The `query` extension is answered with EXTENSION_RESPONSE holding `query` and the supported extension names. | RFC 9987 section 5.8.1 |
| KEY-88 | SHOULD | A supported extension that fails is answered with EXTENSION_FAILURE. | RFC 9987 section 5.8 |
| KEY-89 | MUST | The agent forwarding request goes on a session channel before the program starts. | RFC 9987 section 7.2 |
| KEY-90 | MUST | A LOCK of a locked agent and an UNLOCK of an agent that is not locked get FAILURE. | RFC 9987 section 5.7 |

Constraints are lifetime (1, `uint32` seconds), confirm (2) and extension (255, `string name`, data). Signature
flags are 0x02 for `rsa-sha2-256` and 0x04 for `rsa-sha2-512`, valid for `ssh-rsa` keys only (RFC 9987 sections
5.6.1, 8.2 and 8.3). The `query` extension lists supported extensions (section 5.8.1).

Key data in add requests (RFC 9987 section 5.2): DSA `p, q, g, y, x`; ECDSA `string curve`, `string Q`, `mpint d`;
RSA `n, e, d, iqmp, p, q`; EdDSA `string ENC(A)`, `string k || ENC(A)`. The endpoint is a Unix domain socket or a
Windows named pipe, commonly named by `SSH_AUTH_SOCK` (section 6).

### Agent forwarding

| Id | Strength | Requirement | Source |
|---|---|---|---|
| KEY-54 | MUST | A server's support is advertised by `agent-forward` version `0` in EXT_INFO when it accepts the standard names. | RFC 9987 section 7.1 |
| KEY-55 | SHOULD | Use `agent-req` and `agent-connect` only when advertised; else `auth-agent-req@openssh.com` and `auth-agent@openssh.com`. | RFC 9987 sections 7.2 and 7.3 |
| KEY-56 | MUST | A client refuses agent channels it did not request or want. | RFC 9987 section 7.3 |
| KEY-57 | SHOULD NOT | Agent forwarding is off by default. | RFC 9987 section 10 |
| KEY-58 | SHOULD | The client accepts several concurrent agent channels. | RFC 9987 section 7.3 |

The request goes on a session channel before the program starts (section 7.2).

## Private keys, known hosts and authorized keys

The formats below are our own choices. No RFC above defines them.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| KEY-59 | Design | Private keys are read and written as PKCS#8 with label `PRIVATE KEY` or `ENCRYPTED PRIVATE KEY`. | RFC 7468 sections 10 and 11 |
| KEY-60 | Design | Written private keys are encrypted unless the caller asks otherwise: PKCS#8 with PBES2, AES-256-CBC and PBKDF2 with HMAC-SHA-256, 600000 iterations by default. | GoldBull design |
| KEY-61 | Design | A key file is created readable by its owner only. | GoldBull design |
| KEY-62 | Design | A known-hosts store maps host name and port to trusted host keys, certificate authorities and revoked keys. | RFC 4251 section 4.1 |
| KEY-63 | Design | An unknown host key is rejected unless the caller's policy accepts it; a changed key is always reported as a distinct failure. A key seen through a GSS key exchange is the exception (AUT-80). | RFC 4251 sections 4.1 and 9.3.4; RFC 4462 section 2.1 |
| KEY-64 | Design | An authorized-keys store maps a user to public keys with the attributes of the public key subsystem. | RFC 4819 section 4.1 |
| KEY-65 | Design | Both stores are public contracts, so consumers can replace them; the file implementations are versioned text formats of our own, with one entry per line. | GoldBull design |

The known-hosts and authorized-keys line formats of other products are not used or read.

## Signers

A signer signs with a key it holds: an agent, a certificate store, a PKCS#11 module or one a consumer writes
([authentication requirements](authentication.md)).

| Id | Strength | Requirement | Source |
|---|---|---|---|
| KEY-73 | Design | A signer is asynchronous and cancellable: it gets the data and an algorithm name and returns the signature blob. No operation exports the private key. | GoldBull design |
| KEY-74 | Design | A signer states the algorithms its key can sign; a request for any other fails without using the key. | GoldBull design |
| KEY-75 | Design | The certificate store signer uses the keys of certificates the caller selects by thumbprint in the platform store, keys marked as not exportable included. | GoldBull design |
| KEY-76 | Design | A PKCS#11 signer loads only the module path set in configuration, never one named by a peer or a key file. | KEY-51 |
| KEY-77 | Design | The PKCS#11 PIN comes from a caller callback, is never logged and is cleared after use. | GoldBull design |
| KEY-78 | Design | A missing key, a wrong PIN, a module that cannot be loaded and a removed token each fail with their own error, which names the thumbprint, label or module path concerned; a wrong PIN is not tried again unasked. | GoldBull design |
| KEY-79 | Design | Calls on one token session are serialized. | GoldBull design |
| KEY-80 | MUST | A PKCS#11 ECDSA signature, r followed by s, is converted to the two mpint values of the SSH form, each without unneeded leading bytes. | RFC 5656 section 3.1.2; RFC 4251 section 5; OASIS PKCS#11 Mechanisms v3.0 section 2.3.1 |

## Spec gaps

| Id | Source | Readings | Choice and reason |
|---|---|---|---|
| KEY-G1 | RFC 4255 section 2 | Whether several records, or records of unknown types, affect the result. | Any matching record with the best supported type accepts; unknown types are skipped. |
| KEY-G2 | RFC 4255 section 2.1 | Whether records that match no key reject the connection. | A validated record set for the algorithm with no match rejects. |
| KEY-G3 | RFC 4716 section 3.3 | Lines over the limits when reading. | Reject, with limits on the file size. |
| KEY-G4 | RFC 6187 section 2.1 | No limit on certificate count or size. | Caller-set limits, by default 10 certificates of at most 16384 bytes each; refuse beyond them. |
| KEY-G5 | RFC 6187 section 2.1 | It cites the replaced RFC 2560 for OCSP and does not say how far a stapled response is trusted. | GoldBull design: use a stapled response only after its signature, the certificate it names and its time are verified, else treat it as absent and apply the configured revocation policy; unverified data never counts as proof of good standing. |
| KEY-G6 | RFC 4819 section 3.2 | No maximum packet length. | Caller-set limit, 256 KiB by default; close the channel beyond it. |
| KEY-G7 | RFC 7076 section 5.2 | The `critical` flag on `remove` and `list` attributes has no stated effect. | An unimplemented critical attribute fails the request. |
| KEY-G8 | RFC 9987 section 5 | No maximum message length. | 256 KiB by default; close the connection beyond it. |
| KEY-G9 | RFC 9987 section 5.7 | What a locked agent returns to a key list request. | An empty list. |
| KEY-G10 | RFC 9987 section 7.1 | KEY-54 ties the advertisement to the standard names only. | Advertise when the server accepts the standard names, and accept both sets. |
| KEY-G11 | RFC 7468 sections 10 and 11 | No size limit for a PKCS#8 input. | The same limit as for the other key files. |
| KEY-G12 | RFC 7468 section 11, KEY-60 | No maximum for the PBKDF2 iteration count of an encrypted PKCS#8 file, so a hostile file costs unbounded work. | A configurable maximum, 10000000 by default, checked before any derivation. |
| KEY-G13 | RFC 9987 section 5 | No time limit for a reply and no limit for the number of identities. | The client waits 60 seconds by default for a reply, then fails the operation and closes the agent connection. It checks the count against the bytes left and takes at most 2048 identities by default. |
| KEY-G14 | RFC 9987 sections 7 and 10 | A forwarded channel carries the full protocol, so the remote host can add or lock keys. | Over a forwarded channel, listing, signing, the query extension and removal (KEY-46) are served; adding, locking, unlocking and token adds get FAILURE. A setting passes every request. |
| KEY-G15 | RFC 6187 sections 3.1 and 3.2 | `x509v3-ssh-dss` and `x509v3-ssh-rsa` sign with SHA-1. | Legacy: off by default, like `ssh-dss` and `ssh-rsa`. |
| KEY-G16 | RFC 4819 section 3.4 | Which peer versions are not supported. | A version below 2: send status SSH_PUBLICKEY_VERSION_NOT_SUPPORTED, as the section says to, then close the subsystem. |
| KEY-G17 | RFC 6187 section 4 | Mapping a certificate to a user is left to policy. | With no mapping configured, no certificate authenticates a user; a chain that verifies is not enough. |
| KEY-G18 | RFC 6187 section 4, KEY-27 | Matching the server name is only recommended. | The client refuses a server certificate whose names do not match; a setting turns the check off. |
| KEY-G19 | RFC 9987 section 5.6.1, RFC 4253 section 6.6 | The two RSA flags are named, no default is given for a request with neither, and both bits can be set. | Our reading: neither flag asks for the signature of the key type, `ssh-rsa`, which uses SHA-1; it gets FAILURE unless `ssh-rsa` is enabled. Both flags at once get FAILURE. |
| KEY-G20 | RFC 9987 section 5.7 | What a locked agent does with adds and removals. | While locked, adds get FAILURE and removal is honoured (KEY-46). |
| KEY-G21 | RFC 9987 section 10 | Increasing delays are given as an example, with no step. | One second longer for each failure in a row; a successful unlock starts again at one second. |
| KEY-G22 | RFC 6187 section 2.1, RFC 6960 sections 3.2 and 4.2.2.2 | Which OCSP responses count: how old, how signed and by whom is partly left to the client. | GoldBull design: signed with SHA-2 by the issuer or a responder it delegated, whose own revocation is not checked; times within five minutes of the clock, and without a next update no older than that; HTTP or HTTPS, no redirects, at most 65536 bytes, ten signers and three responders. A request may take 10 seconds, a setting, and a pooled connection to a responder is used for five minutes. |
| KEY-G23 | RFC 6187 section 2.2.2 | Whether `anyExtendedKeyUsage` covers the Secure Shell purposes is not said. | A present ExtendedKeyUsage names the Secure Shell purpose itself. |
| KEY-G24 | RFC 4255 section 2.1 | No bound on the lookup or on the size of an answer. | GoldBull design: the verifier stops after 5 seconds and drops an answer of more than 64 records; both are settings. Either gives no result. |
| KEY-G25 | RFC 4255 section 2.1 | Records are published for a name; a host given as an address is not addressed. | GoldBull design: an address is not looked up and DNS gives no result. |
| KEY-G26 | RFC 4819 section 5 | A client must not override an administrator's presets; how one is recognised is not said. | GoldBull design: without an access policy, a key with attributes or an expiry time whose owner is not the user is neither replaced nor removed. |
| KEY-G27 | RFC 4819 section 4.4 | A compulsory attribute is applied whatever the client asks; no value for it is said. | GoldBull design: one that refuses something gets the empty value, which refuses all of its kind; any other has to come from the client, else ACCESS_DENIED. |
| KEY-G28 | RFC 7076 sections 3.3 and 5.1 | Which namespaces a server's public keys can go in. | GoldBull design: the key store holds the keys that log in, so keys are in `ssh` only; another namespace gets ACTION_NOT_AUTHORIZED, or CANNOT_CREATE_NAMESPACE when it does not exist. |
| KEY-G29 | RFC 4819 section 3.2, RFC 7076 section 4 | No limit on attributes, certificates or the length of a whole answer. | Settings: 32 attributes per request and 100 certificates per user on the server, 16 MiB per answer on the client. |
| KEY-G30 | RFC 6187 section 2.1 | It does not say what to do with a certificate that names no OCSP responder and comes with no response. | GoldBull design: refused, since nobody can say whether it was revoked; the checker can be told to accept it. |

## What an extension contract must express

Ed25519 keys are not offered, since .NET has no Ed25519 type. A plugged-in key type must express: its name, public
blob encoding and parsing, signature format, fingerprint input, and its private key form for files and the agent.
