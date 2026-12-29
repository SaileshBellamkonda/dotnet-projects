# Test cases: HTTP CONNECT

Clause ids are requirements and gaps of [the forwarding requirements](../spec/forwarding.md) and the other digest pages; "GoldBull design" marks behaviour of our own. Tests use loopback or in-memory carriers and a controlled time provider.

## TC-HTTPC-001 Tunnel opened

- Clause: FWD-23 (RFC 9110 section 9.3.6, RFC 9112 section 3.2.3); FWD-25 (RFC 9110 section 9.3.6)
- Preconditions: A client set to reach its server through an HTTP proxy double.
- Input: The proxy answers 200.
- Expected: The request is `CONNECT host:port` with `Host`; the SSH identification follows the header section.

## TC-HTTPC-002 IPv6 target

- Clause: FWD-23 (RFC 9110 section 9.3.6, RFC 9112 section 3.2.3); RFC 9112 section 3.2.3
- Preconditions: A client set to reach its server through an HTTP proxy double.
- Input: A target given as an IPv6 address.
- Expected: The target is written in brackets with the port.

## TC-HTTPC-003 Any 2xx

- Clause: FWD-25 (RFC 9110 section 9.3.6)
- Preconditions: A client set to reach its server through an HTTP proxy double.
- Input: The proxy answers 299.
- Expected: The tunnel starts.

## TC-HTTPC-004 Refusal status

- Clause: FWD-25 (RFC 9110 section 9.3.6); GoldBull design
- Preconditions: A client set to reach its server through an HTTP proxy double.
- Input: The proxy answers 403.
- Expected: The connect fails naming the proxy and status, and no SSH byte is sent.

## TC-HTTPC-005 Redirect is not followed

- Clause: FWD-25 (RFC 9110 section 9.3.6)
- Preconditions: A client set to reach its server through an HTTP proxy double.
- Input: The proxy answers 302.
- Expected: The connect fails.

## TC-HTTPC-006 Body framing ignored

- Clause: FWD-26 (RFC 9110 section 9.3.6)
- Preconditions: A client set to reach its server through an HTTP proxy double.
- Input: A 200 with `Content-Length: 10` and `Transfer-Encoding: chunked`, followed by the identification.
- Expected: Both fields are ignored and the identification is read as tunnel data.

## TC-HTTPC-007 Data right after the header section

- Clause: FWD-67 (RFC 9110 section 9.3.6 for bytes after the header section, the rest GoldBull design); FWD-25 (RFC 9110 section 9.3.6)
- Preconditions: A client set to reach its server through an HTTP proxy double.
- Input: The 200 and the server identification arrive in one read.
- Expected: The identification is not lost.

## TC-HTTPC-008 No data before the answer

- Clause: FWD-67 (RFC 9110 section 9.3.6 for bytes after the header section, the rest GoldBull design)
- Preconditions: A client set to reach its server through an HTTP proxy double.
- Input: The proxy delays its answer.
- Expected: The client writes nothing after the request until the 2xx.

## TC-HTTPC-009 Authentication required

- Clause: FWD-27 (RFC 9110 sections 11.7.1, 11.7.2 and 15.5.8)
- Preconditions: A client set to reach its server through an HTTP proxy double. Credentials are configured.
- Input: 407 with `Proxy-Authenticate: Basic`, then 200.
- Expected: One retry with `Proxy-Authorization` and the tunnel starts.

## TC-HTTPC-010 Authentication fails

- Clause: FWD-68 (GoldBull design)
- Preconditions: A client set to reach its server through an HTTP proxy double. Credentials are configured.
- Input: 407 twice.
- Expected: The connect fails after one authenticated attempt.

## TC-HTTPC-011 No credentials for a challenge

- Clause: FWD-27 (RFC 9110 sections 11.7.1, 11.7.2 and 15.5.8); GoldBull design
- Preconditions: A client set to reach its server through an HTTP proxy double.
- Input: 407.
- Expected: The connect fails with an authentication-required error and no retry.

## TC-HTTPC-012 407 without a challenge

- Clause: FWD-27 (RFC 9110 sections 11.7.1, 11.7.2 and 15.5.8); GoldBull design
- Preconditions: A client set to reach its server through an HTTP proxy double. Credentials are configured.
- Input: 407 with no `Proxy-Authenticate`.
- Expected: The connect fails and no credential is sent.

## TC-HTTPC-013 Basic credential rules

- Clause: FWD-31 (RFC 7617 section 2)
- Preconditions: A client set to reach its server through an HTTP proxy double.
- Input: A user name with a colon, then a password with a control character.
- Expected: Each is refused before any request is written.

## TC-HTTPC-014 Basic encoding

- Clause: FWD-31 (RFC 7617 section 2); RFC 7617 section 2
- Preconditions: A client set to reach its server through an HTTP proxy double. Credentials are configured.
- Input: The retry.
- Expected: The value is base64 of `user:password`.

## TC-HTTPC-015 Credentials stay with the proxy

- Clause: FWD-68 (GoldBull design)
- Preconditions: Debug logging and a target server that records what it receives.
- Input: An authenticated tunnel.
- Expected: No log and no byte to the target holds the credentials.

## TC-HTTPC-016 Injection in the authority

- Clause: FWD-65 (GoldBull design)
- Preconditions: A client set to reach its server through an HTTP proxy double.
- Input: Target names holding CR LF, a space and a NUL.
- Expected: Each is refused before any request is written.

## TC-HTTPC-017 Target port checked by the client

- Clause: GoldBull design
- Preconditions: A client set to reach its server through an HTTP proxy double.
- Input: A port of 0, then one above 65535.
- Expected: Each is refused before any request is written.

## TC-HTTPC-018 Bare CR in the answer

- Clause: FWD-30 (RFC 9112 section 2.2)
- Preconditions: A client set to reach its server through an HTTP proxy double.
- Input: A status line ending in CR without LF.
- Expected: The connect fails.

## TC-HTTPC-019 No bare CR generated

- Clause: FWD-30 (RFC 9112 section 2.2); FWD-23 (RFC 9110 section 9.3.6, RFC 9112 section 3.2.3)
- Preconditions: A client set to reach its server through an HTTP proxy double.
- Input: Any connect.
- Expected: Every CR in the request is followed by LF.

## TC-HTTPC-020 Reason phrase ignored

- Clause: FWD-83 (RFC 9112 section 4)
- Preconditions: A client set to reach its server through an HTTP proxy double.
- Input: `HTTP/1.1 200` with an empty reason, then with a long one.
- Expected: Both start the tunnel.

## TC-HTTPC-021 Malformed status line

- Clause: FWD-83 (RFC 9112 section 4); GoldBull design
- Preconditions: A client set to reach its server through an HTTP proxy double.
- Input: `HTTP/1.1 OK` and a line of binary data.
- Expected: The connect fails.

## TC-HTTPC-022 Header flood

- Clause: FWD-66 (FWD-G7)
- Preconditions: A client set to reach its server through an HTTP proxy double.
- Input: A header section of 17 KiB with no end.
- Expected: The connect fails once 16 KiB have been read.

## TC-HTTPC-023 Silent proxy

- Clause: FWD-66 (FWD-G7)
- Preconditions: A client set to reach its server through an HTTP proxy double.
- Input: No answer; time advances 30 seconds.
- Expected: The connect fails and the socket closes.

## TC-HTTPC-024 Proxy closes early

- Clause: GoldBull design
- Preconditions: A client set to reach its server through an HTTP proxy double.
- Input: The socket closes inside the header section.
- Expected: The connect fails naming the proxy layer.

## TC-HTTPC-025 Close of either side

- Clause: FWD-28 (RFC 9110 section 9.3.6)
- Preconditions: A tunnel with data in flight.
- Input: The proxy side closes.
- Expected: Received data is delivered, then both directions close.

## TC-HTTPC-026 CONNECT server targets

- Clause: FWD-29 (RFC 9110 section 9.3.6); FWD-10 (GoldBull design); GoldBull design
- Preconditions: An HTTP CONNECT forwarding endpoint of the library with an allowed list.
- Input: A CONNECT to a target outside the list.
- Expected: Status 403 and no channel is opened.

## TC-HTTPC-027 Invalid port at a CONNECT server

- Clause: FWD-24 (RFC 9110 section 9.3.6)
- Preconditions: An HTTP CONNECT server endpoint of the library.
- Input: `CONNECT host:`, then `CONNECT host:70000`.
- Expected: Status 400 for each and no channel is opened.

## TC-HTTPC-028 Wider bind needs authentication

- Clause: FWD-77 (RFC 9110 sections 11.7.1 and 15.5.8, RFC 7617 section 2); FWD-9 (GoldBull design)
- Preconditions: An HTTP CONNECT endpoint on a wildcard address with no authentication configured.
- Input: Start.
- Expected: The start fails and nothing listens.

## TC-HTTPC-029 Request without credentials

- Clause: FWD-77 (RFC 9110 sections 11.7.1 and 15.5.8, RFC 7617 section 2); FWD-27 (RFC 9110 sections 11.7.1, 11.7.2 and 15.5.8)
- Preconditions: An endpoint beyond loopback with the `Basic` scheme configured.
- Input: A `CONNECT` with no `Proxy-Authorization`.
- Expected: Status 407 with `Proxy-Authenticate` naming `Basic`, and no channel is opened.

## TC-HTTPC-030 Wrong credentials

- Clause: FWD-77 (RFC 9110 sections 11.7.1 and 15.5.8, RFC 7617 section 2); FWD-27 (RFC 9110 sections 11.7.1, 11.7.2 and 15.5.8); RFC 7617 section 2
- Preconditions: An endpoint beyond loopback with the `Basic` scheme configured.
- Input: A `CONNECT` whose `Proxy-Authorization` holds a wrong password.
- Expected: Status 407 with `Proxy-Authenticate`, no channel is opened and no log holds the password.

## TC-HTTPC-031 Right credentials

- Clause: FWD-77 (RFC 9110 sections 11.7.1 and 15.5.8, RFC 7617 section 2); RFC 7617 section 2
- Preconditions: An endpoint beyond loopback with the `Basic` scheme configured.
- Input: A `CONNECT` to an allowed target with the right credentials.
- Expected: Status 200 and the tunnel carries data.

## TC-HTTPC-032 Consumer authenticator

- Clause: FWD-77 (RFC 9110 sections 11.7.1 and 15.5.8, RFC 7617 section 2)
- Preconditions: An endpoint beyond loopback with a consumer authenticator that refuses the request.
- Input: A `CONNECT` with credentials in the consumer's scheme.
- Expected: Status 407 with the consumer's challenge and no channel is opened.
