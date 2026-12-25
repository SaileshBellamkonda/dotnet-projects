# Test cases: carriers and the PROXY protocol

Clause ids are requirements and gaps of [the forwarding requirements](../spec/forwarding.md) and the other digest pages; "GoldBull design" marks behaviour of our own. Tests use loopback or in-memory carriers and a controlled time provider.

## TC-CARRIER-001 Plain replaceable carrier

- Clause: OPS-61 (RFC 4253 section 4 for a binary-transparent transport, ordered and reliable GoldBull design)
- Preconditions: A consumer carrier over in-memory streams.
- Input: A full session.
- Expected: It works without a socket.

## TC-CARRIER-002 Partial reads and writes

- Clause: FWD-73 (OPS-61)
- Preconditions: A carrier that moves one octet at a time.
- Input: Handshake, data and close.
- Expected: The same result as a whole-buffer carrier.

## TC-CARRIER-003 Carrier ends inside a packet

- Clause: FWD-73 (OPS-61)
- Preconditions: A client and server joined by the carrier under test.
- Input: The stream ends in the middle of a packet.
- Expected: Every pending call ends with a connection-lost error.

## TC-CARRIER-004 No fallback

- Clause: FWD-74 (GoldBull design)
- Preconditions: A client with a proxy configured whose connect fails.
- Input: Connect.
- Expected: The connect fails naming the proxy layer and no direct connection is attempted.

## TC-CARRIER-005 Outbound proxy chain

- Clause: OPS-65 (GoldBull design); OPS-64 (GoldBull design)
- Preconditions: An HTTP CONNECT proxy and TLS inside it.
- Input: Connect.
- Expected: The layers are set up outermost first and the session works.

## TC-CARRIER-006 Failure names the layer

- Clause: FWD-74 (GoldBull design); OPS-65 (GoldBull design)
- Preconditions: Stacked proxy and TLS carriers.
- Input: Fail each layer in turn.
- Expected: Each error names the failed layer.

## TC-CARRIER-007 TLS session

- Clause: OPS-62 (GoldBull design)
- Preconditions: A TLS carrier with a trusted certificate.
- Input: Connect.
- Expected: The SSH identification travels inside TLS and the host key is still verified.

## TC-CARRIER-008 Expired certificate

- Clause: FWD-71 (OPS-62)
- Preconditions: A server certificate that has expired.
- Input: Connect.
- Expected: The connect fails before any SSH byte.

## TC-CARRIER-009 Wrong name in certificate

- Clause: FWD-71 (OPS-62)
- Preconditions: A certificate for another host.
- Input: Connect.
- Expected: The connect fails before any SSH byte.

## TC-CARRIER-010 Untrusted root

- Clause: FWD-71 (OPS-62)
- Preconditions: A self-signed certificate not configured as trusted.
- Input: Connect.
- Expected: The connect fails before any SSH byte.

## TC-CARRIER-011 Good certificate, bad host key

- Clause: OPS-62 (GoldBull design)
- Preconditions: A trusted certificate and an unknown host key.
- Input: Connect.
- Expected: The connect fails on the host key.

## TC-CARRIER-012 WebSocket session

- Clause: OPS-63 (GoldBull design)
- Preconditions: A WebSocket carrier that splits and joins packets across binary messages.
- Input: A full session.
- Expected: Message boundaries have no effect.

## TC-CARRIER-013 Fragmented messages

- Clause: FWD-72 (OPS-63 for binary boundaries, the text and close rules GoldBull design)
- Preconditions: A WebSocket peer that fragments every message.
- Input: A full session.
- Expected: It works.

## TC-CARRIER-014 Text message

- Clause: FWD-72 (OPS-63 for binary boundaries, the text and close rules GoldBull design)
- Preconditions: An open WebSocket carrier.
- Input: The peer sends a text message.
- Expected: The connection closes.

## TC-CARRIER-015 Close frame

- Clause: FWD-72 (OPS-63 for binary boundaries, the text and close rules GoldBull design)
- Preconditions: An open WebSocket carrier.
- Input: The peer sends a close frame.
- Expected: The connection ends as closed by the peer.

## TC-CARRIER-016 Synchronous alert

- Clause: OPS-62 (GoldBull design)
- Preconditions: A TLS stream over a carrier that takes no synchronous write.
- Input: A synchronous write, as Windows makes for an alert.
- Expected: The bytes are held and sent with the next asynchronous send.

## TC-PROXY-001 PROXY version 1

- Clause: FWD-51 (section 2); FWD-37 (section 2.1); OPS-45 (PROXY protocol section 2); OPS-1 (NIST SP 800-92 section 4.2); GoldBull design
- Preconditions: A server expecting the header from a trusted relay.
- Input: `PROXY TCP4` with addresses and ports, CRLF, then the identification.
- Expected: The audit event of the connection holds the header source address, and the per address connection limit counts the connection against that address.

## TC-PROXY-002 PROXY version 2

- Clause: FWD-36 (section 2); FWD-40 (section 2.2)
- Preconditions: A server expecting the header from a trusted relay.
- Input: A version 2 PROXY command with an IPv4 block, then with an IPv6 block.
- Expected: The header addresses are used.

## TC-PROXY-003 Header before anything

- Clause: FWD-32 (section 2)
- Preconditions: A server expecting the header.
- Input: A connection that sends nothing for 1 second.
- Expected: The server writes nothing, its identification included.

## TC-PROXY-004 Header split into pieces

- Clause: FWD-32 (section 2); FWD-73 (OPS-61)
- Preconditions: A server expecting the header from a trusted relay.
- Input: A valid header one octet at a time.
- Expected: It is accepted after the last octet.

## TC-PROXY-005 Header not expected

- Clause: FWD-33 (section 2); GoldBull design
- Preconditions: A server not configured for the header.
- Input: A PROXY line before the identification.
- Expected: The line is not read as a header: the connection closes as a bad identification, and the audit event holds the peer address.

## TC-PROXY-006 Header expected and missing

- Clause: FWD-33 (section 2); FWD-43 (section 2.2)
- Preconditions: A server expecting the header from a trusted relay.
- Input: The SSH identification with no header.
- Expected: The connection closes.

## TC-PROXY-007 Untrusted source

- Clause: FWD-69 (FWD-34); FWD-34 (section 2)
- Preconditions: A server expecting the header only from 10.0.0.1.
- Input: A valid header from 10.0.0.2.
- Expected: The connection closes and the spoofed address is not recorded as the client.

## TC-PROXY-008 Header timeout

- Clause: FWD-70 (FWD-35); FWD-35 (section 2)
- Preconditions: A server expecting the header.
- Input: Nothing arrives; time advances 5 seconds.
- Expected: The connection closes.

## TC-PROXY-009 Timeout floor

- Clause: FWD-70 (FWD-35); FWD-35 (section 2); GoldBull design
- Preconditions: A server builder.
- Input: A header timeout of 2 seconds is configured.
- Expected: The host does not start.

## TC-PROXY-010 Version 1 too long

- Clause: FWD-37 (section 2.1)
- Preconditions: A server expecting the header.
- Input: A line of 108 octets without CRLF.
- Expected: The connection closes.

## TC-PROXY-011 Version 1 bad syntax

- Clause: FWD-37 (section 2.1); FWD-38 (section 2.1)
- Preconditions: A server expecting the header.
- Input: Two spaces, a leading zero in a port, a lone LF.
- Expected: The connection closes for each.

## TC-PROXY-012 Version 1 UNKNOWN

- Clause: FWD-39 (section 2.1)
- Preconditions: A server expecting the header.
- Input: `PROXY UNKNOWN` with trailing text.
- Expected: The text is ignored and the real peer address is used.

## TC-PROXY-013 LOCAL command

- Clause: FWD-41 (section 2.2)
- Preconditions: A server expecting the header.
- Input: A version 2 header with command 0.
- Expected: The real peer address is used.

## TC-PROXY-014 Unknown command

- Clause: FWD-41 (section 2.2)
- Preconditions: A server expecting the header.
- Input: Command 2.
- Expected: The connection closes.

## TC-PROXY-015 Unassigned family

- Clause: FWD-43 (section 2.2)
- Preconditions: A server expecting the header.
- Input: Family value 4, then protocol value 3.
- Expected: The connection closes for each.

## TC-PROXY-016 Partial header

- Clause: FWD-43 (section 2.2)
- Preconditions: A server expecting the header.
- Input: The stream ends after half the signature, then inside the address block.
- Expected: The connection closes for each.

## TC-PROXY-017 Extra bytes skipped

- Clause: FWD-42 (section 2.2)
- Preconditions: A server expecting the header.
- Input: A header with unknown TLVs before the identification.
- Expected: Exactly the stated length is skipped and the identification is read.

## TC-PROXY-018 Checksum mismatch

- Clause: FWD-44 (section 2.2.3)
- Preconditions: A server expecting the header.
- Input: A CRC32C TLV with one bit wrong.
- Expected: The connection closes.

## TC-PROXY-019 Header length limit

- Clause: FWD-G8 (PROXY protocol section 2.2)
- Preconditions: A server with the default limit.
- Input: A length of 4097.
- Expected: The connection closes before that much is read.

## TC-PROXY-020 Wrong version 2 signature

- Clause: FWD-40 (section 2.2); FWD-36 (section 2)
- Preconditions: A server expecting the header from a trusted relay.
- Input: A version 2 header whose 12 octet signature has one wrong octet.
- Expected: The connection closes.
