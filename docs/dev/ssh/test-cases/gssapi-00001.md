# Test cases: GSS-API authentication and key exchange

Clause ids are requirements of [the authentication requirements](../spec/authentication.md) (AUT) and [the transport
requirements](../spec/transport.md) (TRN). Unless a case says otherwise, the GSS package is added on both sides, the
GSS context is a test double, the mechanism is Kerberos V5 (OID 1.2.840.113554.1.2.2), the server maps the principal
of `alice` to the user `alice` and the server's defaults apply. From TC-GSSAPI-040 on, the key exchange method is
`gss-nistp256-sha256-` and "fails" means that the side that finds the error disconnects with KEY_EXCHANGE_FAILED.

## TC-GSSAPI-001 Method absent without the package

- Clause: AUT-54 (RFC 4462 section 3.2); GoldBull design: the package is separate
- Preconditions: A server without the GSS package.
- Input: A `none` request, then a `gssapi-with-mic` request.
- Expected: The method list names neither `gssapi-with-mic` nor `gssapi-keyex`, and the second request gets
  USERAUTH_FAILURE.

## TC-GSSAPI-002 Successful authentication with integrity

- Clause: AUT-54 (RFC 4462 section 3.2); AUT-59 (RFC 4462 sections 3.5 and 3.6); the MIC paragraph
- Preconditions: A context that completes in two tokens and offers integrity.
- Input: The request for `alice`, the tokens and GSSAPI_MIC over the session identifier, byte 50, `alice`,
  `ssh-connection` and `gssapi-with-mic`.
- Expected: GSSAPI_RESPONSE names the Kerberos OID, then USERAUTH_SUCCESS.

## TC-GSSAPI-003 Server takes the first supported mechanism

- Clause: AUT-54 (RFC 4462 section 3.2)
- Preconditions: The server supports Kerberos only.
- Input: A request listing an unknown OID, then Kerberos.
- Expected: GSSAPI_RESPONSE names Kerberos.

## TC-GSSAPI-004 No supported mechanism

- Clause: AUT-54 (RFC 4462 section 3.2)
- Preconditions: The server supports Kerberos only.
- Input: A request listing only an unknown OID.
- Expected: USERAUTH_FAILURE and no GSS context is created.

## TC-GSSAPI-005 One request per preference level

- Clause: AUT-G9 (RFC 4462 section 3.2)
- Preconditions: A client configured with two mechanisms and public key authentication ranked between them.
- Input: The server refuses every attempt.
- Expected: The client sends the first mechanism, then `publickey`, then a second `gssapi-with-mic` request with the
  second mechanism.

## TC-GSSAPI-006 SPNEGO is never selected

- Clause: AUT-69 (RFC 4462 section 7.3)
- Preconditions: A raw client.
- Input: A request listing the SPNEGO OID and then Kerberos; a second request listing SPNEGO alone.
- Expected: The first is answered with Kerberos; the second gets USERAUTH_FAILURE.

## TC-GSSAPI-007 Client asks for the Kerberos package by name

- Clause: AUT-G11 (RFC 4462 section 7.3)
- Preconditions: A platform double that records the package name, then one where Kerberos is unavailable.
- Input: Authenticate with GSS.
- Expected: The recorded name is `Kerberos`; when it is unavailable the method fails and no other package is tried.

## TC-GSSAPI-008 Target name

- Clause: AUT-70 (RFC 4462 section 7.1); AUT-G10 (RFC 4462 sections 3.2 and 7.1)
- Preconditions: The client connects to `server.example.com`.
- Input: Authenticate with GSS.
- Expected: The target name handed to GSS is exactly `host@server.example.com`, and the .NET negotiate API gets the
  service principal name `host/server.example.com`.

## TC-GSSAPI-009 Rejected target name

- Clause: AUT-G10 (RFC 4462 sections 3.2 and 7.1)
- Preconditions: A context double that rejects the target name.
- Input: Authenticate with GSS.
- Expected: The method fails and no second name form is tried.

## TC-GSSAPI-010 Alias resolved by DNS

- Clause: AUT-70 (RFC 4462 section 7.1)
- Preconditions: `alias.example.com` is a DNS alias of `real.example.com`.
- Input: Connect to `alias.example.com` and authenticate with GSS.
- Expected: The target name is `host@alias.example.com`; no DNS answer changes it.

## TC-GSSAPI-011 No secure target name

- Clause: AUT-82 (RFC 4462 section 7.1)
- Preconditions: The client connects to an IP address with no configured server name.
- Input: Authenticate with GSS and a password configured.
- Expected: No `gssapi-with-mic` request is sent; the client goes on to `password`.

## TC-GSSAPI-012 No channel bindings

- Clause: AUT-71 (RFC 4462 section 7.2)
- Preconditions: A context double that records its options.
- Input: Authenticate with GSS.
- Expected: No channel binding is passed on either side.

## TC-GSSAPI-013 Integrity requested and no delegation by default

- Clause: AUT-57 (RFC 4462 section 3.4)
- Preconditions: A context double that records the requested flags.
- Input: Authenticate with default settings.
- Expected: Integrity is requested and delegation is not; mutual authentication is not required.

## TC-GSSAPI-014 Delegation on request

- Clause: AUT-57 (RFC 4462 section 3.4)
- Preconditions: The client setting that delegates credentials is on.
- Input: Authenticate.
- Expected: The context is created with delegation requested.

## TC-GSSAPI-015 Empty token is not sent

- Clause: AUT-58 (RFC 4462 section 3.4)
- Preconditions: A context that completes with an empty last output.
- Input: Authenticate.
- Expected: After the last server token the client sends GSSAPI_MIC and no empty GSSAPI_TOKEN.

## TC-GSSAPI-016 Last token goes before the MIC

- Clause: AUT-62 (RFC 4462 sections 3.5 and 3.6)
- Preconditions: A context that completes on the client with a non-empty output token.
- Input: Authenticate.
- Expected: The client sends GSSAPI_TOKEN and then GSSAPI_MIC.

## TC-GSSAPI-017 Context without integrity

- Clause: AUT-59 (RFC 4462 sections 3.5 and 3.6)
- Preconditions: A context that offers no integrity; a server that accepts such contexts.
- Input: Authenticate.
- Expected: The client ends with GSSAPI_EXCHANGE_COMPLETE and the server answers USERAUTH_SUCCESS.

## TC-GSSAPI-018 Server requires integrity

- Clause: AUT-61 (RFC 4462 section 3.6)
- Preconditions: A server set to refuse contexts without integrity.
- Input: A completed context without integrity and EXCHANGE_COMPLETE.
- Expected: USERAUTH_FAILURE.

## TC-GSSAPI-019 Completion message although integrity is available

- Clause: AUT-60 (RFC 4462 sections 3.5 and 3.6)
- Preconditions: A completed context with integrity.
- Input: GSSAPI_EXCHANGE_COMPLETE.
- Expected: USERAUTH_FAILURE.

## TC-GSSAPI-020 MIC although there is no integrity

- Clause: AUT-60 (RFC 4462 sections 3.5 and 3.6)
- Preconditions: A completed context without integrity.
- Input: GSSAPI_MIC.
- Expected: USERAUTH_FAILURE.

## TC-GSSAPI-021 MIC before the context is complete

- Clause: AUT-60 (RFC 4462 sections 3.5 and 3.6)
- Preconditions: A context that needs one more token.
- Input: GSSAPI_MIC.
- Expected: USERAUTH_FAILURE.

## TC-GSSAPI-022 Wrong MIC

- Clause: AUT-60 (RFC 4462 sections 3.5 and 3.6); the MIC paragraph; AUT-G21 (RFC 4462 sections 3.5 and 4)
- Preconditions: A completed context with integrity.
- Input: GSSAPI_MIC with one byte changed, and one computed over another session identifier.
- Expected: Each gets USERAUTH_FAILURE.

## TC-GSSAPI-023 New request discards the context

- Clause: AUT-56 (RFC 4462 section 3.1)
- Preconditions: A half built context.
- Input: A new `gssapi-with-mic` request, then a token that belongs to the first context.
- Expected: The second request starts a new context; the old token fails it with USERAUTH_FAILURE.

## TC-GSSAPI-024 Empty user name

- Clause: AUT-55 (RFC 4462 sections 3.1 and 3.2); AUT-G18 (RFC 4462 sections 3.1 and 3.2)
- Preconditions: A server set to take the user from the principal.
- Input: A request with an empty user name from the principal of `alice`.
- Expected: The session is authenticated as `alice`.

## TC-GSSAPI-025 Principal with no mapping

- Clause: AUT-G18 (RFC 4462 sections 3.1 and 3.2)
- Preconditions: No mapping or policy accepts the principal `mallory@EXAMPLE.COM`.
- Input: A completed exchange with a good MIC for the user `alice`.
- Expected: USERAUTH_FAILURE.

## TC-GSSAPI-026 Principal of another user

- Clause: AUT-G18 (RFC 4462 sections 3.1 and 3.2)
- Preconditions: The principal of `alice` is mapped to `alice` only.
- Input: A completed exchange that asks for the user `root`.
- Expected: USERAUTH_FAILURE.

## TC-GSSAPI-027 Server side GSS failure

- Clause: AUT-63 (RFC 4462 section 3.9); GoldBull design: the server sends the error message
- Preconditions: A server context that fails with an output token and a status text.
- Input: The first client token.
- Expected: The server sends GSSAPI_ERROR, then GSSAPI_ERRTOK, then USERAUTH_FAILURE.

## TC-GSSAPI-028 Client error token

- Clause: AUT-64 (RFC 4462 section 3.9)
- Preconditions: A client context that fails with an output token.
- Input: The client sends GSSAPI_ERRTOK, then a `password` request.
- Expected: No USERAUTH_FAILURE answers the error token; the first answer is the one to the `password` request.

## TC-GSSAPI-029 Unimplemented for the error message

- Clause: AUT-65 (RFC 4462 sections 3.8 and 3.9)
- Preconditions: A server that has sent GSSAPI_ERROR.
- Input: SSH_MSG_UNIMPLEMENTED for that message.
- Expected: The server ignores it and the connection continues.

## TC-GSSAPI-030 Token rounds are bounded

- Clause: AUT-G19 (RFC 4462 sections 2.1 and 3.4)
- Preconditions: A server context double that needs a set number of client tokens; the default of 10 rounds.
- Input: One exchange that needs 10 tokens and one that needs 11.
- Expected: The first succeeds; in the second the eleventh token gets USERAUTH_FAILURE.

## TC-GSSAPI-031 Failure counts toward the limit

- Clause: AUT-5 (RFC 4252 section 4); AUT-G4 (RFC 4252 section 4); AUT-G16 (RFC 4252 section 4); GoldBull design:
  reaching the limit disconnects
- Preconditions: The limit of failed attempts set to 3.
- Input: Three failed GSS attempts.
- Expected: After the third the server disconnects with NO_MORE_AUTH_METHODS_AVAILABLE.

## TC-GSSAPI-032 Method message with no GSS method running

- Clause: AUT-G1 (RFC 4252 section 6, RFC 4256 section 5)
- Preconditions: No method outstanding.
- Input: GSSAPI_TOKEN (61).
- Expected: Disconnect with PROTOCOL_ERROR.

## TC-GSSAPI-033 Mechanism count larger than the request

- Clause: AUT-54 (RFC 4462 section 3.2); GoldBull design: PROTOCOL_ERROR before anything is allocated for the count
- Preconditions: A raw client.
- Input: A `gssapi-with-mic` request with a mechanism count of 4294967295 and one OID.
- Expected: Disconnect with PROTOCOL_ERROR before anything is allocated for the count.

## TC-GSSAPI-034 Keyex after a GSS key exchange

- Clause: AUT-66 (RFC 4462 section 4); the gssapi-keyex paragraph
- Preconditions: The first key exchange used a GSS method.
- Input: A `gssapi-keyex` request with a MIC from that context over the session identifier, byte 50, user, service
  and `gssapi-keyex`.
- Expected: USERAUTH_SUCCESS.

## TC-GSSAPI-035 Keyex after another key exchange

- Clause: AUT-67 (RFC 4462 section 4)
- Preconditions: The first key exchange was `ecdh-sha2-nistp256`.
- Input: A `gssapi-keyex` request.
- Expected: USERAUTH_FAILURE.

## TC-GSSAPI-036 Keyex with a wrong MIC

- Clause: AUT-67 (RFC 4462 section 4)
- Preconditions: The first key exchange used a GSS method.
- Input: A `gssapi-keyex` request with one MIC byte changed.
- Expected: USERAUTH_FAILURE.

## TC-GSSAPI-037 Client does not use keyex after another first exchange

- Clause: AUT-66 (RFC 4462 section 4)
- Preconditions: The first key exchange was not a GSS method and a later one was.
- Input: The client authenticates with GSS configured.
- Expected: No `gssapi-keyex` request is sent.

## TC-GSSAPI-038 Keyex is tried once

- Clause: AUT-68 (RFC 4462 section 4)
- Preconditions: A server that refuses `gssapi-keyex` and lists it again.
- Input: The client authenticates.
- Expected: Exactly one `gssapi-keyex` request is sent in the connection.

## TC-GSSAPI-039 Against a real KDC

- Clause: AUT-54 (RFC 4462 section 3.2); AUT-72 (RFC 8732 section 5.1); GoldBull design: skipped with a reason
  without a KDC
- Preconditions: A test KDC with a principal for the user and the host service.
- Input: One connection with `gssapi-with-mic`, one with GSS key exchange and `gssapi-keyex`.
- Expected: Both authenticate the user.

## TC-GSSAPI-040 Method name

- Clause: the method name paragraph (RFC 4462 section 2.3, RFC 8732 sections 4 and 5)
- Preconditions: The Kerberos V5 mechanism.
- Input: Read the offered `kex_algorithms`.
- Expected: Each GSS name is its prefix followed by the base64 of the MD5 of the DER encoded OID, as computed by the
  test.

## TC-GSSAPI-041 Offered methods

- Clause: the prefix table (RFC 8732 sections 4, 5.2 and 6); AUT-G13 (RFC 8732 section 5.2)
- Preconditions: The GSS package with its defaults.
- Input: Read the offered `kex_algorithms`.
- Expected: The GSS names use the prefixes `gss-nistp256-sha256-`, `gss-nistp384-sha384-` and `gss-nistp521-sha512-`
  and no other.

## TC-GSSAPI-042 Peer offers only refused methods

- Clause: the prefix table (RFC 8732 section 6); TRN-G30 of the transport requirements
- Preconditions: A raw peer.
- Input: A KEXINIT whose only key exchange is `gss-group1-sha1-` with the Kerberos suffix.
- Expected: Negotiation fails and the connection ends with KEY_EXCHANGE_FAILED.

## TC-GSSAPI-043 Successful exchange without a host key message

- Clause: AUT-73 (RFC 8732 section 5.1); AUT-75 (RFC 8732 section 5.1); AUT-76 (RFC 8732 section 5.1)
- Preconditions: A context that completes in one round.
- Input: KEXGSS_INIT, then KEXGSS_COMPLETE with `Q_S`, the MIC over H and the last token.
- Expected: Both sides compute the same H with an empty `K_S` and reach NEWKEYS.

## TC-GSSAPI-044 Public key sent once over several rounds

- Clause: AUT-73 (RFC 8732 section 5.1)
- Preconditions: A context that needs three rounds.
- Input: Run the exchange and record the client messages.
- Expected: `Q_C` appears in KEXGSS_INIT only; the later messages are KEXGSS_CONTINUE with a token.

## TC-GSSAPI-045 Missing client key

- Clause: AUT-73 (RFC 8732 section 5.1); AUT-G20 (RFC 4462 section 2.1)
- Preconditions: A raw client.
- Input: KEXGSS_INIT with an empty `Q_C`.
- Expected: The server fails the exchange.

## TC-GSSAPI-046 No mutual authentication

- Clause: AUT-72 (RFC 8732 section 5.1)
- Preconditions: A client context that completes without mutual authentication.
- Input: Run the exchange.
- Expected: The client fails the exchange.

## TC-GSSAPI-047 No integrity

- Clause: AUT-72 (RFC 8732 section 5.1)
- Preconditions: A client context that completes without integrity.
- Input: Run the exchange.
- Expected: The client fails the exchange.

## TC-GSSAPI-048 Compressed point

- Clause: AUT-74 (RFC 8732 section 5.1)
- Preconditions: A raw client, then a raw server.
- Input: A `Q_C`, and in the second run a `Q_S`, in compressed form.
- Expected: The receiving side fails the exchange.

## TC-GSSAPI-049 Point off the curve

- Clause: AUT-74 (RFC 8732 section 5.1)
- Preconditions: A raw peer.
- Input: An uncompressed point that is not on nistp256.
- Expected: The receiving side fails the exchange before it derives a secret.

## TC-GSSAPI-050 Secret is hashed as mpint

- Clause: AUT-75 (RFC 8732 section 5.1); AUT-G12 (RFC 8732 section 5.1)
- Preconditions: Fixed ephemeral keys whose shared secret has its top bit set.
- Input: Run the exchange and compute H in the test.
- Expected: The test value with `K` as mpint equals the H that the MIC covers.

## TC-GSSAPI-051 Wrong MIC from the server

- Clause: AUT-76 (RFC 8732 section 5.1); AUT-G20 (RFC 4462 section 2.1)
- Preconditions: A completed context.
- Input: KEXGSS_COMPLETE with one MIC byte changed.
- Expected: The client fails the exchange and sends no NEWKEYS.

## TC-GSSAPI-052 Continue after the client context completed

- Clause: AUT-77 (RFC 8732 section 5.1)
- Preconditions: A client context that is complete.
- Input: The server sends KEXGSS_CONTINUE.
- Expected: The client fails the exchange.

## TC-GSSAPI-053 Complete that does not complete

- Clause: AUT-77 (RFC 8732 section 5.1)
- Preconditions: A client context that still needs a token.
- Input: KEXGSS_COMPLETE with no token.
- Expected: The client fails the exchange.

## TC-GSSAPI-054 Error message and error token

- Clause: AUT-78 (RFC 4462 section 2.1); AUT-G20 (RFC 4462 section 2.1); TRN-21 (RFC 4253 section 4.2, RFC 4251
  section 9.2)
- Preconditions: A server context that fails.
- Input: The server sends KEXGSS_ERROR with a status text holding control characters, then the error token.
- Expected: The exchange fails with KEY_EXCHANGE_FAILED and the client's error shows the text with the control
  characters escaped.

## TC-GSSAPI-055 Host key message

- Clause: AUT-75 (RFC 8732 section 5.1); the message paragraph (RFC 4462 section 6, RFC 8732 section 5.1)
- Preconditions: A server with an nistp256 host key.
- Input: The server sends KEXGSS_HOSTKEY before KEXGSS_COMPLETE.
- Expected: Both sides hash that blob as `K_S` and the exchange completes.

## TC-GSSAPI-056 New host key is not a warning

- Clause: AUT-80 (RFC 4462 section 2.1); KEY-63 of [the key requirements](../spec/keys.md) (RFC 4462 section 2.1)
- Preconditions: A client whose store holds no key for the server, and one whose store holds another key for it.
- Input: A GSS exchange with a host key message.
- Expected: Both connections proceed with neither a host key failure nor a warning.

## TC-GSSAPI-057 Server without a host key

- Clause: AUT-79 (RFC 4462 section 5)
- Preconditions: A server with the GSS package and no host key; a server with one host key.
- Input: Read each server's `server_host_key_algorithms`.
- Expected: The first lists `null` alone; the second does not list `null`.

## TC-GSSAPI-058 Null host key with a GSS method

- Clause: AUT-79 (RFC 4462 section 5)
- Preconditions: A server that offers only `null`.
- Input: The client connects with GSS configured.
- Expected: The exchange completes.

## TC-GSSAPI-059 Null host key with another method

- Clause: AUT-79 (RFC 4462 section 5); GoldBull design: no unauthenticated exchange
- Preconditions: A raw server that offers `null` with `ecdh-sha2-nistp256`.
- Input: The client connects.
- Expected: The client never accepts `null` for a method without server authentication; the connection ends with
  KEY_EXCHANGE_FAILED.

## TC-GSSAPI-060 Rounds are bounded in key exchange

- Clause: AUT-G19 (RFC 4462 sections 2.1 and 3.4); AUT-G20 (RFC 4462 section 2.1)
- Preconditions: A server that keeps sending KEXGSS_CONTINUE; the default of 10 rounds.
- Input: Run the exchange.
- Expected: The client fails the exchange at the eleventh round.

## TC-GSSAPI-061 Re-exchange with a GSS method

- Clause: AUT-66 (RFC 4462 section 4)
- Preconditions: A connection set up with a GSS method and not yet authenticated.
- Input: A re-exchange, then a `gssapi-keyex` request.
- Expected: The re-exchange uses a new context, and the MIC of the request is made with the first context and
  accepted.

## TC-GSSAPI-062 Plugged-in finite field method

- Clause: the message paragraph (RFC 4462 section 6, RFC 8732 section 5.1); the extension contract table of [the
  algorithm requirements](../spec/algorithms.md)
- Preconditions: A consumer method registered under a `gss-group14-sha256-` name on two test peers.
- Input: Run the exchange.
- Expected: The method can send and receive numbers 30 to 34, 40 and 41, obtain a MIC over H from the context and
  complete.

## TC-GSSAPI-063 Server library without a host key

- Clause: AUT-79, AUT-G22 (RFC 4462 section 5)
- Preconditions: A server built with the server library, a GSS key exchange method and no host key.
- Input: Start it; a client with the GSS method connects, then a client without it.
- Expected: The server starts. The first client gets `null` and a server proved by the exchange; the second cannot
  connect, as the two sides agree on no algorithm.
