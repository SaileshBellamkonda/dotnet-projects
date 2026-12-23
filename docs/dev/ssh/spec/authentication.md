# SSH authentication requirements

Requirements of the `ssh-userauth` service and of GSS-API key exchange, paraphrased from the documents below. Each
requirement has an id, a strength (the source's RFC 2119 keyword) and a source.

Sources: RFC 4251 (architecture), RFC 4013 (string preparation), RFC 5656 (elliptic curves), RFC 4252 (authentication protocol), RFC 4256 (keyboard-interactive), RFC 4462 (GSS-API authentication and
key exchange) and RFC 8732 (GSS-API key exchange with SHA-2). RSA signature names are in
[the algorithm requirements](algorithms.md), `server-sig-algs` in [the transport requirements](transport.md).

Strength "Design" marks a GoldBull design choice: its source column names the section or gap that supports
or explains it, or says "GoldBull design" when no document does. A rule the source states without a keyword is
listed as MUST, and advice worded without a keyword as SHOULD.

## Framework

Every request is SSH_MSG_USERAUTH_REQUEST (50): `string user name` (UTF-8), `string service name`,
`string method name`, then method fields.

| Message | Number | Fields | Source |
|---|---|---|---|
| USERAUTH_REQUEST | 50 | above | RFC 4252 section 5 |
| USERAUTH_FAILURE | 51 | `name-list` methods that can continue, `boolean partial success` | RFC 4252 section 5.1 |
| USERAUTH_SUCCESS | 52 | none | RFC 4252 section 5.1 |
| USERAUTH_BANNER | 53 | `string message` (UTF-8), `string language tag` | RFC 4252 section 5.4 |
| method specific | 60 to 79 | reused between methods; only the server sends them in RFC 4252 | RFC 4252 section 6 |

| Id | Strength | Requirement | Source |
|---|---|---|---|
| AUT-1 | MUST | The server decides which methods can continue; the client may try them in any order. | RFC 4252 section 4 |
| AUT-2 | MUST NOT | `none` is never listed as supported. A client may send it to get the list. | RFC 4252 sections 4 and 5.2 |
| AUT-3 | MUST | Reject `none` unless the user needs no authentication, and then accept it. | RFC 4252 section 5.2 |
| AUT-4 | SHOULD | Time out authentication and disconnect; 10 minutes is recommended. | RFC 4252 section 4 |
| AUT-5 | SHOULD | Limit failed attempts per connection (20 recommended), then disconnect. | RFC 4252 section 4 |
| AUT-81 | Design | Public key queries have their own limit per connection, 20 by default and configurable. | AUT-G4 |
| AUT-6 | MUST | Check user and service name in every request; reset collected state when either changes, or disconnect. | RFC 4252 section 5 |
| AUT-7 | MUST NOT | Never accept a request for a service that does not exist or a user that does not exist. | RFC 4252 section 5 |
| AUT-8 | MAY | For an unknown user, disconnect or answer with a plausible method list. | RFC 4252 section 5 |
| AUT-9 | SHOULD | Reject a method it does not recognize; sending one is not an error. | RFC 4252 section 5 |
| AUT-10 | MUST | A server treats a new request as abandoning the running one and sends no FAILURE for the abandoned one. | RFC 4252 sections 5 and 5.1 |
| AUT-11 | MUST | Process requests in order, answering each failure before starting the next. | RFC 4252 section 5.1 |
| AUT-12 | MUST NOT | A client sends no new request before the previous one was answered. | RFC 4252 section 5.1, AUT-G15 |
| AUT-13 | MUST | `partial success` is true only if this request succeeded and more is needed. | RFC 4252 section 5.1 |
| AUT-14 | SHOULD | Leave methods already completed out of the list, unless they are needed again. | RFC 4252 section 5.1 |
| AUT-15 | MUST | Send SUCCESS once, when authentication is complete, not after each step. | RFC 4252 section 5.1 |
| AUT-16 | SHOULD | Silently ignore authentication requests after SUCCESS. | RFC 4252 sections 5.1 and 5.3 |
| AUT-17 | MUST | Pass the client's later non-authentication messages to the started service. | RFC 4252 section 5.1 |
| AUT-18 | MUST | A message numbered 80 or higher before success, recognized or not, is an error: disconnect (AUT-G17). | RFC 4252 section 6 |
| AUT-19 | MUST | Where the server has a local policy, apply it to every granted access. | RFC 4251 section 9.4.3 |
| AUT-20 | SHOULD | Disable secret-based methods without confidentiality, and password change without integrity. | RFC 4251 section 9.4.1, RFC 4252 section 8 |

## Banner

| Id | Strength | Requirement | Source |
|---|---|---|---|
| AUT-21 | MAY | The server sends banners at any time between the start of authentication and success. | RFC 4252 section 5.4 |
| AUT-22 | SHOULD | The client shows banners by default and may let the user turn that off. | RFC 4252 section 5.4 |
| AUT-23 | SHOULD | Escape control characters (TRN-21) before showing a banner. Lines are separated by CR LF. | RFC 4252 section 5.4 |

## Public key

| Id | Strength | Requirement | Source |
|---|---|---|---|
| AUT-24 | REQUIRED | `publickey` is implemented by everyone. | RFC 4252 section 7 |
| AUT-25 | MUST | Accept only if the key may authenticate this user and the signature verifies. | RFC 4252 section 7 |
| AUT-26 | MAY | A request with `boolean FALSE`, algorithm name and key blob asks whether the key would do. | RFC 4252 section 7 |
| AUT-27 | MUST | Answer a query with FAILURE or PK_OK (60) carrying the same name and blob. | RFC 4252 section 7 |
| AUT-28 | MUST | A signed request is `boolean TRUE`, algorithm name, key blob, signature. It may be sent directly. | RFC 4252 section 7 |
| AUT-29 | MUST | The algorithm need not be the one negotiated for the host key; reject unsupported ones. | RFC 4252 section 7 |
| AUT-83 | MUST | A `publickey` or `hostbased` signature covers the session identifier and every request field, in the layouts of this page; one made over another session or before a field was changed is refused. | RFC 4252 sections 7 and 9 |

The signed data is `string session identifier`, `byte 50`, `string user`, `string service`, `string "publickey"`,
`boolean TRUE`, `string algorithm name`, `string public key` (RFC 4252 section 7).

A signer used here is given the data and returns a signature blob for a named algorithm; the private key never has to
leave it.

## Password

| Id | Strength | Requirement | Source |
|---|---|---|---|
| AUT-30 | SHOULD | Support `password`. Request: `boolean FALSE`, `string password` (UTF-8). | RFC 4252 section 8 |
| AUT-31 | MUST | The client converts the password to UTF-8; the server converts it to its own encoding. | RFC 4252 section 8 |
| AUT-32 | SHOULD | Normalize non-ASCII passwords and user names; a server that stores them uses RFC 4013. | RFC 4252 section 8 |
| AUT-33 | SHOULD | Disable `password` when there is no encryption; disable change without encryption or MAC. | RFC 4252 section 8 |
| AUT-34 | SHOULD | Answer an expired password with PASSWD_CHANGEREQ (60): `string prompt`, `string language`. | RFC 4252 section 8 |
| AUT-35 | MUST NOT | An expired password never authenticates. | RFC 4252 section 8 |
| AUT-36 | MAY | A change request is `boolean TRUE`, `string old`, `string new`, even unasked. | RFC 4252 section 8 |
| AUT-37 | MUST | Answer it with SUCCESS, FAILURE or PASSWD_CHANGEREQ. | RFC 4252 section 8 |

Meaning of the answers to a change (section 8): SUCCESS, changed and authenticated; FAILURE with partial success,
changed and more needed; FAILURE without it, not changed; PASSWD_CHANGEREQ, new password not acceptable.

## Host-based

| Id | Strength | Requirement | Source |
|---|---|---|---|
| AUT-38 | OPTIONAL | Request: algorithm, host key blob, client FQDN, client user name, signature. | RFC 4252 section 9 |
| AUT-39 | MUST | The server verifies the key belongs to the named host, the user may log in and the signature verifies. | RFC 4252 section 9 |
| AUT-40 | RECOMMENDED | Also check that the network address matches the client host name. | RFC 4252 section 9 |
| AUT-41 | SHOULD | A client refuses to load a host private key file that ordinary users can read. | RFC 4252 section 9 |

The signed data is `session identifier`, `byte 50`, `user`, `service`, `"hostbased"`, host key algorithm, host key
blob, client host name, client user name, each encoded as in the request (RFC 4252 section 9).

## Keyboard-interactive

Request: `string "keyboard-interactive"`, `string language tag`, `string submethods`.

| Message | Number | Fields | Source |
|---|---|---|---|
| INFO_REQUEST | 60 | `name`, `instruction`, `language tag`, `uint32 num-prompts`, then `string prompt`, `boolean echo` | RFC 4256 sections 3.2 and 5 |
| INFO_RESPONSE | 61 | `uint32 num-responses`, then that many `string response` (UTF-8) | RFC 4256 sections 3.4 and 5 |

| Id | Strength | Requirement | Source |
|---|---|---|---|
| AUT-42 | SHOULD | The language tag is deprecated and sent empty. | RFC 4256 section 3.1 |
| AUT-43 | MUST | The client sends empty submethods unless the user configured a preference. | RFC 4256 section 3.1 |
| AUT-44 | MUST | The server answers the request with SUCCESS, FAILURE or INFO_REQUEST. | RFC 4256 section 3.1 |
| AUT-45 | SHOULD NOT | Do not fail at once on a bad user or service name; prompt as usual and fail after a delay. | RFC 4256 section 3.1 |
| AUT-46 | MUST | A server has at most one INFO_REQUEST outstanding; a client handles successive ones in turn. | RFC 4256 sections 3 and 3.2 |
| AUT-47 | MUST | `name` and `instruction` may be empty; prompts may not. | RFC 4256 section 3.2 |
| AUT-48 | MUST | A response with `num-prompts` 0 is still sent, with 0 responses; name and instruction are shown. | RFC 4256 sections 3.2 and 3.4 |
| AUT-49 | MUST | The server fails a response whose count differs from the prompt count. Order matches the prompts. | RFC 4256 section 3.4 |
| AUT-50 | MUST | The client handles newlines in `instruction` and passes empty answers on. | RFC 4256 section 3.3 |
| AUT-51 | SHOULD | Echo each answer as its flag says; when in doubt, mask. | RFC 4256 section 3.3 |
| AUT-52 | SHOULD | Show at least 30 characters of names and prompts, mark truncation and escape control characters (TRN-21). | RFC 4256 section 3.3 |
| AUT-53 | SHOULD NOT | After a failed check, send FAILURE, not another request. A delay of about 2 seconds is suggested. | RFC 4256 section 3.4 |

## GSS-API authentication

.NET 10 offers GSS-API through `NegotiateAuthentication`, including `ComputeIntegrityCheck` and
`VerifyIntegrityCheck` for the message integrity codes below.

| Message | Number | Fields | Source |
|---|---|---|---|
| request `gssapi-with-mic` | 50 | `uint32 n`, then n `string` mechanism OIDs (DER) | RFC 4462 section 3.2 |
| GSSAPI_RESPONSE | 60 | `string` selected OID | RFC 4462 section 3.3 |
| GSSAPI_TOKEN | 61 | `string` token | RFC 4462 section 3.4 |
| GSSAPI_EXCHANGE_COMPLETE | 63 | none | RFC 4462 section 3.6 |
| GSSAPI_ERROR | 64 | `uint32 major`, `uint32 minor`, `string message`, `string language` | RFC 4462 section 3.8 |
| GSSAPI_ERRTOK | 65 | `string` token | RFC 4462 section 3.9 |
| GSSAPI_MIC | 66 | `string MIC` | RFC 4462 section 3.5 |

| Id | Strength | Requirement | Source |
|---|---|---|---|
| AUT-54 | MUST | The client lists OIDs in preference order; the server takes the first it supports or fails. | RFC 4462 section 3.2 |
| AUT-55 | MUST | An empty user name is allowed when the GSS exchange yields one; the name must be authorized. | RFC 4462 sections 3.1 and 3.2 |
| AUT-56 | MUST | A new USERAUTH_REQUEST discards the GSS context. | RFC 4462 section 3.1 |
| AUT-57 | MUST | The client requests integrity; delegation only when the user asks; mutual authentication is not needed. | RFC 4462 section 3.4 |
| AUT-58 | MUST | Send further tokens only when GSS returns non-empty ones. | RFC 4462 section 3.4 |
| AUT-59 | MUST | With integrity available, the client ends with GSSAPI_MIC; without it, with EXCHANGE_COMPLETE. | RFC 4462 sections 3.5 and 3.6 |
| AUT-60 | MUST | The server fails either message if the context is incomplete or the message does not fit its integrity. | RFC 4462 sections 3.5 and 3.6 |
| AUT-61 | MAY | The server refuses contexts without integrity protection. | RFC 4462 section 3.6 |
| AUT-62 | MUST | A token is sent before the final MIC or completion message. | RFC 4462 sections 3.5 and 3.6 |
| AUT-63 | MUST | An error message precedes an error token; after the server's ERRTOK comes FAILURE. | RFC 4462 section 3.9 |
| AUT-64 | MUST NOT | After a client's ERRTOK the server sends no FAILURE; the client sends a new request or disconnects. | RFC 4462 section 3.9 |
| AUT-65 | MUST | A server that sent an error message ignores the client's UNIMPLEMENTED for it. | RFC 4462 sections 3.8 and 3.9 |

The MIC of `gssapi-with-mic` covers `string session identifier`, `byte 50`, `string user`, `string service`,
`string "gssapi-with-mic"`.

`gssapi-keyex` is one request: `string "gssapi-keyex"` followed by `string MIC` over the same fields with that method
name (RFC 4462 section 4).

| Id | Strength | Requirement | Source |
|---|---|---|---|
| AUT-66 | MUST NOT | Use `gssapi-keyex` only when the first key exchange was a GSS method, with that first context. | RFC 4462 section 4 |
| AUT-67 | MUST | A server fails `gssapi-keyex` otherwise, and on a bad MIC. | RFC 4462 section 4 |
| AUT-68 | SHOULD NOT | The client tries `gssapi-keyex` at most once. | RFC 4462 section 4 |
| AUT-69 | MUST NOT | SPNEGO is not used as the mechanism. | RFC 4462 section 7.3 |
| AUT-70 | MUST NOT | Do not build the target name from the results of insecure DNS queries; it is the host-based name `host@` plus the server name. | RFC 4462 section 7.1 |
| AUT-82 | SHOULD NOT | Do not use GSS methods when the target name cannot be determined securely. | RFC 4462 section 7.1 |
| AUT-71 | SHOULD NOT | Give no channel bindings. | RFC 4462 section 7.2 |

## GSS-API key exchange

Method names are a prefix followed by the base64 of the MD5 of the DER-encoded mechanism OID (RFC 4462 section 2.3,
RFC 8732 sections 4 and 5).

| Prefix | Status | RFC 9142 | Source |
|---|---|---|---|
| `gss-nistp256-sha256-`, `gss-nistp384-sha384-`, `gss-nistp521-sha512-` | modern | SHOULD | RFC 8732 section 5.2 |
| `gss-group14-sha256-` to `gss-group18-sha512-` | not offered | SHOULD or MAY | RFC 8732 section 4 |
| `gss-curve25519-sha256-`, `gss-curve448-sha512-` | not offered | SHOULD or MAY | RFC 8732 section 5.2 |
| `gss-group1-sha1-`, `gss-group14-sha1-`, `gss-gex-sha1-` | not offered | SHOULD NOT | RFC 8732 section 6 |

Messages: KEXGSS_INIT 30 (`string token`, `string Q_C`), KEXGSS_CONTINUE 31 (`string token`), KEXGSS_COMPLETE 32
(`string Q_S`, `string MIC`, `boolean`, then `string token` if true), KEXGSS_HOSTKEY 33 (`string K_S`), KEXGSS_ERROR
34 (as GSSAPI_ERROR). The Diffie-Hellman forms send `mpint e` and `mpint f` in place of the points; group exchange
adds GROUPREQ 40 and GROUP 41 (RFC 4462 section 6, RFC 8732 section 5.1).

| Id | Strength | Requirement | Source |
|---|---|---|---|
| AUT-72 | MUST | The client requests mutual authentication and integrity; the exchange fails if either is missing. | RFC 8732 section 5.1 |
| AUT-73 | MUST | The first client message carries its public key, exactly once. | RFC 8732 section 5.1 |
| AUT-74 | MUST | NIST points are uncompressed; a compressed point fails the exchange. Apply the RFC 5656 checks. | RFC 8732 section 5.1 |
| AUT-75 | MUST | `H = hash(V_C, V_S, I_C, I_S, K_S, Q_C, Q_S, K)`, K as mpint; `K_S` is empty without HOSTKEY. | RFC 8732 section 5.1 |
| AUT-76 | MUST | The server authenticates H with a GSS MIC, which the client verifies. | RFC 8732 section 5.1 |
| AUT-77 | MUST | A CONTINUE after the client's context completed, or a COMPLETE that does not complete it, fails. | RFC 8732 section 5.1 |
| AUT-78 | MUST | Any other GSS error fails the exchange; an error message may precede the error token. | RFC 4462 section 2.1 |
| AUT-79 | MUST | Support the `null` host key algorithm; a server lists it only when it is its sole host key algorithm. | RFC 4462 section 5 |
| AUT-80 | SHOULD NOT | A new host key seen through GSS key exchange does not cause a warning or abort. | RFC 4462 section 2.1 |

## Spec gaps

| Id | Source | Readings | Choice and reason |
|---|---|---|---|
| AUT-G1 | RFC 4252 section 6, RFC 4256 section 5 | Number 60 means PK_OK, PASSWD_CHANGEREQ, INFO_REQUEST or GSSAPI_RESPONSE. | Read 60 to 79 by the method of the outstanding request. A method declares its messages. A number from 60 to 79 that the outstanding method does not define, or any of them with no method running, is a protocol error: disconnect. |
| AUT-G2 | RFC 4252 section 6, RFC 4256 section 3.4, RFC 4462 section 3.4 | "Only the server sends method messages" against INFO_RESPONSE and GSSAPI_TOKEN. | Later methods define client messages; accept them when the method is running. Otherwise AUT-G1 applies. |
| AUT-G3 | RFC 4252 section 8 | The last answer is named `SSH_MSG_USERAUTH_CHANGEREQ`. | A typing error for PASSWD_CHANGEREQ. |
| AUT-G4 | RFC 4252 section 4 | Which failures count toward the limit, public key queries included. | Count every FAILURE. An answered query (PK_OK) is not one and has its own limit (AUT-81), so agents with many keys can probe. |
| AUT-G5 | RFC 4252 section 5 | What "flush state" covers. | Drop all partial successes when user or service changes. |
| AUT-G6 | RFC 4252 sections 5.4 and 8 | No size limits on banners, names, passwords, prompts or tokens. | Cap each string by the packet limit, cap banner count and prompt count, fail early. |
| AUT-G7 | RFC 4256 sections 3.2 and 3.4 | The count types are written `int`. | Read them as uint32, and check them against the bytes left before allocating. |
| AUT-G8 | RFC 4256 section 3.2 | A server sends an empty prompt. | Protocol error. |
| AUT-G9 | RFC 4462 section 3.2 | The order against other methods when several OIDs are offered. | Send one request per priority level, as the section suggests. |
| AUT-G10 | RFC 4462 sections 3.2 and 7.1, Microsoft Learn `NegotiateAuthenticationClientOptions.TargetName` | The target name form `host@name` against platform service names such as `host/name`. | The GSS name is `host@` plus the server name. The .NET negotiate API takes a service principal name, so the Kerberos mechanism gives it `host/` plus the server name. No other form is tried; a rejected name fails the method. |
| AUT-G11 | RFC 4462 section 7.3, Microsoft Learn `NegotiateAuthenticationClientOptions.Package` | The mechanism must not be SPNEGO; the .NET default package is `Negotiate`, which can fall back to NTLM. | Request the `Kerberos` package by name, never the default; if that fails, the method fails. |
| AUT-G12 | RFC 8732 section 5.1 | The order K is derived: the text cites an octet string conversion, H encodes K as mpint. | Encode K as mpint, as in RFC 5656. |
| AUT-G13 | RFC 8732 section 5.2 | The table writes `X22519`. | A typing error for X25519; the method is not offered. |
| AUT-G14 | RFC 4252 section 5 | Whether a disconnect or a bogus method list is right for unknown users. | Send the bogus list and fail; it hides which accounts exist. |
| AUT-G15 | RFC 4252 section 5.1 | A client MAY send several requests without waiting, and MUST NOT send another before the server answered the previous one. | Our client waits for the answer, which satisfies both; our server still processes pipelined requests in order (AUT-11). |
| AUT-G16 | RFC 4252 section 4 | No disconnect reason is named for the authentication timeout or for the attempt and query limits. | BY_APPLICATION for the timeout; NO_MORE_AUTH_METHODS_AVAILABLE for the limits. |
| AUT-G17 | RFC 4252 section 6, RFC 4253 section 11.4 | An unknown number of 80 or more before success is both an early message and an unrecognized one; no reason code is named. | AUT-18 applies: disconnect with PROTOCOL_ERROR. TRN-81 covers unknown numbers below 80, and any after success. |
| AUT-G18 | RFC 4462 sections 3.1 and 3.2 | Which user a GSS principal may log in as is left to local policy. | Without a mapping or policy that accepts the principal for the requested user, the request fails. |
| AUT-G19 | RFC 4462 sections 2.1 and 3.4 | No limit on the number of token rounds. | At most 10 rounds by default; then the method or the exchange fails. |
| AUT-G20 | RFC 4462 section 2.1 | SSH_MSG_KEXGSS_ERROR reports the GSS major and minor status, a message and a language tag; no SSH disconnect reason is named for the failed exchange. | KEY_EXCHANGE_FAILED. |
| AUT-G21 | RFC 4462 sections 3.5 and 4 | An invalid MIC is given an outcome for `gssapi-keyex` only. | GoldBull design: `gssapi-with-mic` answers FAILURE too, as section 4 does for `gssapi-keyex`. |
| AUT-G22 | RFC 4462 section 5 | Nothing says when a server may start without a host key. | GoldBull design: only when a registered key exchange method proves the server itself and needs no key; otherwise it does not start. |
| AUT-G23 | RFC 4252 section 4 | It recommends 10 minutes for authentication, which lets an unauthenticated connection be held that long. | GoldBull design: 2 minutes by default, configurable. |

## What an extension contract must express

A plugged-in authentication method needs: its name; the fields it appends to a request; its own message numbers in 60
to 79 in both directions; several round trips; access to the session identifier; the outcome (failure, partial success,
success); and whether it requires transport confidentiality or integrity.
