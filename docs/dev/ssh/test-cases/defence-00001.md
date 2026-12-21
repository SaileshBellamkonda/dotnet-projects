# Test cases: rate limits, lockout and address lists

Clause ids are requirements of [the operations requirements](../spec/operations.md) (OPS), [the authentication
requirements](../spec/authentication.md) (AUT) and [the transport requirements](../spec/transport.md) (TRN). Unless
a case says otherwise, the server has its defaults, time is controlled and the test connects from addresses it
chooses through a transport double. The bounds themselves have their cases in the limits case file; the ones here
try to get around them.

## TC-DEFENCE-001 Attempt and time limits before authentication

- Clause: OPS-41 (RFC 4252 section 4); AUT-4 (RFC 4252 section 4); AUT-5 (RFC 4252 section 4); AUT-G16 (RFC 4252
  section 4)
- Preconditions: Default settings.
- Input: One client fails 20 times; another sends nothing for 10 minutes after the key exchange.
- Expected: The first is disconnected with NO_MORE_AUTH_METHODS_AVAILABLE and the second with BY_APPLICATION.

## TC-DEFENCE-002 New connections per second

- Clause: OPS-42 (GoldBull design); OPS-G14 (OPS-44, OPS-43, OPS-42)
- Preconditions: The default of 100 new connections a second, the other caps raised.
- Input: 101 connections within one second.
- Expected: 100 are served and the 101st gets TOO_MANY_CONNECTIONS with no KEXINIT.

## TC-DEFENCE-003 Unauthenticated per source

- Clause: OPS-42 (GoldBull design); OPS-G14 (OPS-44, OPS-43, OPS-42)
- Preconditions: The default of 10 per source address.
- Input: 11 unauthenticated connections from one address and 1 from another.
- Expected: The 11th from the first address gets TOO_MANY_CONNECTIONS; the other address is served.

## TC-DEFENCE-004 IPv6 source prefix

- Clause: OPS-G15 (OPS-42, OPS-43)
- Preconditions: The default of 10 per source.
- Input: 11 connections from 11 addresses in one /64, and 1 from the next /64.
- Expected: The 11th in the first prefix is refused; the other prefix is served.

## TC-DEFENCE-005 Mapped IPv4 address

- Clause: OPS-81 (GoldBull design); OPS-G14 (OPS-44, OPS-43, OPS-42)
- Preconditions: A dual stack listener, `192.0.2.1` on the deny list.
- Input: Connect from `::ffff:192.0.2.1`.
- Expected: The connection is refused with HOST_NOT_ALLOWED_TO_CONNECT.

## TC-DEFENCE-006 Deny list

- Clause: OPS-44 (GoldBull design); OPS-G14 (OPS-44, OPS-43, OPS-42)
- Preconditions: `198.51.100.0/24` denied.
- Input: Connect from `198.51.100.7`.
- Expected: The server sends its identification, then DISCONNECT with HOST_NOT_ALLOWED_TO_CONNECT, and no KEXINIT.

## TC-DEFENCE-007 Allow list

- Clause: OPS-44 (GoldBull design)
- Preconditions: Only `192.0.2.0/24` allowed.
- Input: Connect from `192.0.2.7` and from `203.0.113.7`.
- Expected: The first is served; the second is refused before any key exchange work.

## TC-DEFENCE-008 Deny wins over allow

- Clause: OPS-44 (GoldBull design)
- Preconditions: `192.0.2.0/24` allowed and `192.0.2.7/32` denied.
- Input: Connect from `192.0.2.7`.
- Expected: Refused.

## TC-DEFENCE-009 Range that cannot be read

- Clause: OPS-44 (GoldBull design); GoldBull design: the start-up refusal
- Preconditions: A deny list with the entry `192.0.2.0/33`.
- Input: Start the server.
- Expected: The start fails and names the entry.

## TC-DEFENCE-010 Source behind a trusted relay

- Clause: OPS-45 (PROXY protocol section 2); OPS-G14 (OPS-44, OPS-43, OPS-42)
- Preconditions: A trusted relay address; `203.0.113.9` denied.
- Input: A connection from the relay with a PROXY header naming `203.0.113.9`.
- Expected: Refused as `203.0.113.9` with HOST_NOT_ALLOWED_TO_CONNECT, and audit events name that address.

## TC-DEFENCE-011 Header from an untrusted source

- Clause: OPS-45 (PROXY protocol section 2)
- Preconditions: PROXY support for one trusted relay only.
- Input: A connection from another address that begins with a PROXY header naming an allowed address.
- Expected: The connection is closed; the named address is never used.

## TC-DEFENCE-012 Missing header from the relay

- Clause: OPS-45 (PROXY protocol section 2); GoldBull design
- Preconditions: A listener that requires the header from the trusted relay.
- Input: The relay sends the SSH identification with no header.
- Expected: The connection is closed.

## TC-DEFENCE-013 Lockout of a source

- Clause: OPS-43 (GoldBull design); OPS-G14 (OPS-44, OPS-43, OPS-42)
- Preconditions: Default lockout.
- Input: 10 failed attempts from one address in 10 minutes over several connections, then a new connection with the
  right password.
- Expected: The new connection gets HOST_NOT_ALLOWED_TO_CONNECT, and after 15 minutes the password works.

## TC-DEFENCE-014 Failures outside the window

- Clause: OPS-43 (GoldBull design)
- Preconditions: Default lockout.
- Input: 9 failures, 11 minutes of waiting, then 9 more.
- Expected: The address is never locked.

## TC-DEFENCE-015 A locked source cannot lock the account

- Clause: OPS-82 (GoldBull design)
- Preconditions: An attacker address and the usual address of `alice`.
- Input: Failures for `alice` from the attacker until it is locked, then `alice` logs in from the usual address.
- Expected: The login succeeds; only the attacker address is locked.

## TC-DEFENCE-016 Guessing spread over many addresses

- Clause: OPS-82 (GoldBull design)
- Preconditions: The default account threshold of 100 failures in 10 minutes.
- Input: 101 failures for `alice`, each from another address, then an attempt from a new address.
- Expected: The answer to that attempt is delayed 2 seconds, an event was raised and the account is not blocked.

## TC-DEFENCE-017 State is bounded

- Clause: OPS-43 (GoldBull design); GoldBull design: a live lock is kept in preference to other entries
- Preconditions: A tracking limit of 10000 entries.
- Input: Failures from 100000 addresses and for 100000 made up user names.
- Expected: At most 10000 entries are held, and an address locked a moment earlier stays locked.

## TC-DEFENCE-018 Unknown users count the same

- Clause: OPS-43 (GoldBull design); AUT-G14 (RFC 4252 section 5)
- Preconditions: Default lockout.
- Input: 10 failures for a user that does not exist.
- Expected: The source is locked as for an existing user, with the same replies.

## TC-DEFENCE-019 Attempts on open connections

- Clause: OPS-43 (GoldBull design); GoldBull design
- Preconditions: Two open connections from one address.
- Input: Lock the address through the first, then send a right password on the second.
- Expected: The second is disconnected with HOST_NOT_ALLOWED_TO_CONNECT and no success.


## TC-DEFENCE-020 Query requests and lockout

- Clause: OPS-43 (GoldBull design); AUT-G4 (RFC 4252 section 4)
- Preconditions: Default settings.
- Input: 15 answered public key queries from one address.
- Expected: No failure is counted and the address is not locked.

## TC-DEFENCE-021 Successful login does not clear the source

- Clause: OPS-43 (GoldBull design); GoldBull design
- Preconditions: Default lockout.
- Input: 9 failures for `root`, a success for a test user from the same address, then one more failure.
- Expected: The address is locked.

## TC-DEFENCE-022 Refused connections cost no key exchange

- Clause: OPS-44 (GoldBull design); OPS-42 (GoldBull design)
- Preconditions: A counter on key generation.
- Input: 1000 connections from a denied address.
- Expected: No key pair is generated and no user lookup runs.

## TC-DEFENCE-023 Limit settings out of range

- Clause: OPS-43 (GoldBull design); GoldBull design: the refusal at configuration
- Preconditions: Lockout and rate settings of 0 and -1.
- Input: Start the server.
- Expected: Each start fails and names the setting.

## TC-DEFENCE-024 Channel slot is not freed by half a close

- Clause: OPS-46 (GoldBull design); CON-50 (CON-G5); GoldBull design: a slot frees when both sides have closed
- Preconditions: 100 open channels; the server has sent CHANNEL_CLOSE on one and the client never answers it.
- Input: A further channel open.
- Expected: CHANNEL_OPEN_FAILURE with RESOURCE_SHORTAGE.

## TC-DEFENCE-025 Pending opens spread over channel types

- Clause: OPS-46 (GoldBull design); OPS-G10 (OPS-46)
- Preconditions: Handlers for two channel types that do not answer.
- Input: 16 opens that alternate between the types, then a 17th of the other type.
- Expected: The 17th gets CHANNEL_OPEN_FAILURE with RESOURCE_SHORTAGE.

## TC-DEFENCE-026 Global requests that want no reply

- Clause: OPS-46 (GoldBull design); OPS-G10 (OPS-46)
- Preconditions: A handler that does not finish.
- Input: 65 global requests with `want reply` false.
- Expected: The connection ends with PROTOCOL_ERROR at the 65th.

## TC-DEFENCE-027 Buffered data spread over channels

- Clause: OPS-46 (GoldBull design)
- Preconditions: 100 channels whose consumers do not read; the server has its default of 16 MiB.
- Input: The client fills every window with data and extended data.
- Expected: The unread bytes and the unused window grants of the connection never add up to more than 16 MiB.

## TC-DEFENCE-028 Handshake memory in small messages

- Clause: OPS-46 (GoldBull design); OPS-G10 (OPS-46)
- Preconditions: A plugged-in exchange method with many rounds; the default of 1 MiB.
- Input: 1100 exchange messages of 1 KiB each before authentication.
- Expected: The connection ends with KEY_EXCHANGE_FAILED once the messages together pass 1 MiB.
