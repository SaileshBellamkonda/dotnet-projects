# SSH transport requirements

Requirements of the SSH transport layer, paraphrased from the documents below. Implementers and test-case writers work
from this page. Each requirement has an id, a strength and a source. The strength is the RFC 2119 keyword of the
source.

Sources:

- RFC 4251, protocol architecture
- RFC 4253, transport layer protocol
- RFC 4344, transport layer encryption modes and rekeying
- RFC 4419, group exchange, and RFC 5647, AES-GCM
- RFC 8308, extension negotiation
- draft-ietf-sshm-strict-kex-03 (17 November 2026, expires 21 May 2027), strict key exchange

The draft is work in progress. Strict key exchange is marked experimental and is on by default. The only other draft
features on by default are the two `@openssh.com` GCM names of [the algorithm requirements](algorithms.md), which carry
no mark. Algorithm names, their status and their use of keys belong to the algorithm requirements, not to this page.

Strength "Design" marks a GoldBull design choice: its source column names the section or gap that supports
or explains it, or says "GoldBull design" when no document does. A rule the source states without a keyword is
listed as MUST, and advice worded without a keyword as SHOULD.

## Data types and names

| Id | Strength | Requirement | Source |
|---|---|---|---|
| TRN-1 | MUST | A boolean is one byte. Read any non-zero value as true; write only 0 or 1. | RFC 4251 section 5 |
| TRN-2 | MUST | uint32 and uint64 are 4 and 8 bytes, most significant byte first. | RFC 4251 section 5 |
| TRN-3 | MUST | A string is a uint32 byte count followed by that many arbitrary bytes, with no terminator. | RFC 4251 section 5 |
| TRN-4 | MUST | Internal names are US-ASCII; text meant for people is UTF-8. | RFC 4251 sections 4.5 and 5 |
| TRN-5 | MUST | An mpint is a two's complement, big-endian integer carried as a string. | RFC 4251 section 5 |
| TRN-6 | MUST | A positive mpint with the top bit set gets one leading zero byte. | RFC 4251 section 5 |
| TRN-7 | MUST NOT | An mpint has no unneeded leading 0x00 or 0xFF bytes; zero is the empty string. | RFC 4251 section 5 |
| TRN-8 | MUST | A name-list is a string of comma-separated, non-empty US-ASCII names. The list may be empty. | RFC 4251 section 5 |
| TRN-9 | MUST | An algorithm or method name is printable US-ASCII, 1 to 64 characters, case-sensitive. | RFC 4251 section 6 |
| TRN-10 | MUST NOT | A name has no comma, space, control character or DEL. | RFC 4251 section 6 |
| TRN-11 | MUST | A name without `@` is one registered with IANA. | RFC 4251 sections 6 and 8 |
| TRN-12 | MUST | A private name is `name@domain` with exactly one `@` and a domain its author controls. | RFC 4251 section 6 |

A plugged-in algorithm or method is held to TRN-9, TRN-10 and TRN-12: a name that is not registered uses the private
form. Negotiation treats it like any other name (TRN-41 to TRN-44).

mpint examples, worked out from TRN-5 to TRN-7:

| Value | Encoding (hex) |
|---|---|
| 1 | `00 00 00 01 01` |
| 255 | `00 00 00 02 00 ff` |
| 0x1234abcd | `00 00 00 04 12 34 ab cd` |
| -1 | `00 00 00 01 ff` |
| -129 | `00 00 00 02 ff 7f` |
| -256 | `00 00 00 02 ff 00` |

## Message numbers

| Range | Use | Source |
|---|---|---|
| 1 to 19 | transport, generic | RFC 4251 section 7 |
| 20 to 29 | algorithm negotiation | RFC 4251 section 7 |
| 30 to 49 | key exchange method, reused between methods | RFC 4251 section 7 |
| 50 to 79 | user authentication | RFC 4251 section 7 |
| 80 to 127 | connection protocol | RFC 4251 section 7 |
| 128 to 191 | reserved for client protocols | RFC 4251 section 7 |
| 192 to 255 | local extensions, private use | RFC 4251 sections 7 and 8 |

| Number | Message | Source |
|---|---|---|
| 1 | SSH_MSG_DISCONNECT | RFC 4253 section 12 |
| 2 | SSH_MSG_IGNORE | RFC 4253 section 12 |
| 3 | SSH_MSG_UNIMPLEMENTED | RFC 4253 section 12 |
| 4 | SSH_MSG_DEBUG | RFC 4253 section 12 |
| 5 | SSH_MSG_SERVICE_REQUEST | RFC 4253 section 12 |
| 6 | SSH_MSG_SERVICE_ACCEPT | RFC 4253 section 12 |
| 7 | SSH_MSG_EXT_INFO | RFC 8308 sections 2.3 and 4.1 |
| 8 | SSH_MSG_NEWCOMPRESS | RFC 8308 sections 3.2 and 4.1 |
| 20 | SSH_MSG_KEXINIT | RFC 4253 section 12 |
| 21 | SSH_MSG_NEWKEYS | RFC 4253 section 12 |

| Id | Strength | Requirement | Source |
|---|---|---|---|
| TRN-123 | MUST | Messages use the numbers and ranges of the two tables above. | RFC 4251 section 7, RFC 4253 section 12 |

## Connection setup and identification

| Id | Strength | Requirement | Source |
|---|---|---|---|
| TRN-13 | MUST | The client opens the connection. The transport runs over a stream that passes every byte value unchanged. | RFC 4253 section 4 |
| TRN-14 | MUST | Both sides send `SSH-protoversion-softwareversion[ SP comments]` followed by CR LF. | RFC 4253 section 4.2 |
| TRN-15 | MUST | `protoversion` is `2.0`; a client also takes a server's `1.99` as `2.0` (TRN-G3). | RFC 4253 sections 4.2 and 5.1 |
| TRN-16 | MUST | The line is at most 255 bytes, CR LF included. | RFC 4253 section 4.2 |
| TRN-17 | MUST NOT | The line contains no null byte. | RFC 4253 section 4.2 |
| TRN-18 | MUST | `protoversion` and `softwareversion` are printable US-ASCII without whitespace or `-`. | RFC 4253 section 4.2 |
| TRN-19 | MAY | A server sends other lines before its identification; none starts with `SSH-`. | RFC 4253 section 4.2 |
| TRN-20 | MUST | A client processes such lines. It may ignore or display them. | RFC 4253 section 4.2 |
| TRN-21 | SHOULD | Peer text that is displayed or logged has its control characters escaped, as defined below. | RFC 4253 section 4.2, RFC 4251 section 9.2 |
| TRN-22 | SHALL | Everything after the identification line uses the binary packet protocol. | RFC 4253 section 4.2 |

Control characters are U+0000 to U+001F, U+007F and U+0080 to U+009F. Wherever a requirement says to escape peer
text, each of them is written as a visible escape. Tab and LF pass unchanged to a terminal and CR LF reaches it as
LF; a CR on its own is escaped, since it lets what follows overwrite the line. In a log record or a syslog message
tab, CR and LF are escaped too.

## Binary packet protocol

A packet is `uint32 packet_length`, `byte padding_length`, `payload`, `random padding`, `mac`. `packet_length` counts
neither itself nor the MAC. The payload is `packet_length - padding_length - 1` bytes.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| TRN-23 | MUST | Before the first key exchange, cipher, MAC and compression are `none`. | RFC 4253 sections 6, 6.4 |
| TRN-24 | MUST | The packet without MAC is a multiple of the larger of 8 and the cipher block size, stream ciphers included. AES-GCM leaves the length field out of this count (ALG-41). | RFC 4253 section 6, RFC 5647 section 7.2 |
| TRN-25 | MUST | Padding is 4 to 255 bytes. Its content should be random. | RFC 4253 section 6 |
| TRN-26 | MUST | The smallest packet is the larger of 16 bytes and the cipher block size, plus the MAC. A receiver takes less in the one case of TRN-G46. | RFC 4253 section 6 |
| TRN-27 | SHOULD | Decrypt the length after the first block (at least 8 bytes) has arrived. | RFC 4253 section 6 |
| TRN-28 | MUST | Accept an uncompressed payload up to 32768 bytes and a total packet up to 35000 bytes. | RFC 4253 section 6.1 |
| TRN-29 | SHOULD | Check that a received length is reasonable before acting on it. | RFC 4253 section 6.1 |
| TRN-30 | MUST | Compression applies to the payload only, before encryption; length and MAC are of the compressed form. | RFC 4253 section 6.2 |
| TRN-31 | MUST | Cipher, MAC and compression are independent per direction and selectable per direction. | RFC 4253 sections 6.2 to 6.4 |
| TRN-32 | MUST | Once encryption is on, length, padding length, payload and padding are all encrypted. | RFC 4253 section 6.3 |
| TRN-33 | SHOULD | The packets of one direction are one encrypted stream; the IV carries over between packets. | RFC 4253 section 6.3 |
| TRN-34 | MUST | `mac = MAC(key, sequence_number \|\| unencrypted_packet)`, sequence number as uint32. | RFC 4253 section 6.4 |
| TRN-35 | MUST | The MAC is sent unencrypted at the end of the packet. | RFC 4253 section 6.4 |
| TRN-36 | MUST | The sequence number starts at 0, counts every packet, is not sent, and wraps after 2^32. Strict key exchange resets it (TRN-120). | RFC 4253 section 6.4 |
| TRN-37 | MUST NOT | Without strict key exchange, a re-exchange does not reset the sequence number. | RFC 4253 section 6.4 |

## Algorithm negotiation

SSH_MSG_KEXINIT fields, in order: message byte 20, 16 random bytes `cookie`, then the name-lists `kex_algorithms`,
`server_host_key_algorithms`, encryption client to server and server to client, MAC in both directions, compression in
both directions, languages in both directions, then `boolean first_kex_packet_follows` and a reserved `uint32` of 0.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| TRN-38 | MUST | Each side starts a key exchange by sending SSH_MSG_KEXINIT with a random cookie. | RFC 4253 section 7.1 |
| TRN-39 | MUST | Lists are in preference order, the first entry being the preferred and guessed one. | RFC 4253 section 7.1 |
| TRN-40 | MUST | Each algorithm list names at least one algorithm. The language lists may be empty. | RFC 4253 section 7.1 |
| TRN-41 | MUST | If both sides prefer the same key exchange method, use it. | RFC 4253 section 7.1 |
| TRN-42 | MUST | Otherwise take the first client method the server also lists and whose host key needs can be met. | RFC 4253 section 7.1 |
| TRN-43 | MUST | The host key algorithm is the first client entry the server lists that meets the method's needs. | RFC 4253 section 7.1 |
| TRN-44 | MUST | Cipher, MAC and compression are the first client entry that the server also lists. | RFC 4253 section 7.1 |
| TRN-45 | MUST | If any choice fails, both sides disconnect. | RFC 4253 section 7.1 |
| TRN-46 | MUST | `none` is chosen only if both sides list it. | RFC 4253 section 7.1 |
| TRN-47 | MUST | Whether a host key algorithm can sign, encrypt or both is fixed by its definition, and the algorithm declares it. | RFC 4253 section 7.1 |
| TRN-48 | MAY | Ignore the language lists. | RFC 4253 section 7.1 |
| TRN-49 | MUST | `first_kex_packet_follows` is true exactly when a guessed packet is sent. | RFC 4253 section 7.1 |
| TRN-50 | MUST | A guess is wrong if the preferred method or host key algorithm differ, or another category fails. | RFC 4253 section 7 |
| TRN-51 | MUST | A right guessed packet is the first key exchange packet. | RFC 4253 section 7 |
| TRN-52 | MUST | A wrong guessed packet is discarded silently and the correct one is sent. | RFC 4253 sections 7 and 7.1 |
| TRN-53 | SHOULD | Default key exchange lists put a method of higher security strength before a weaker one. | RFC 4251 section 9.3.8 |

A key exchange method, built in or plugged in, must declare what TRN-42 needs: whether it requires a signature-capable
or an encryption-capable host key. A host key algorithm must declare which of the two it provides.

## Key exchange output and new keys

| Id | Strength | Requirement | Source |
|---|---|---|---|
| TRN-54 | MUST | A method yields a shared secret K and an exchange hash H, and fixes the hash function HASH. | RFC 4253 section 7.2 |
| TRN-55 | MUST | The first H is the session identifier for the life of the connection. | RFC 4253 sections 7.2 and 9 |
| TRN-56 | MUST | Derive `HASH(K \|\| H \|\| X \|\| session_id)` with X = `A` to `F`, K encoded as mpint. | RFC 4253 section 7.2 |
| TRN-57 | MUST | Take key bytes from the start of the output; extend with `HASH(K \|\| H \|\| output so far)`. | RFC 4253 section 7.2 |
| TRN-58 | MUST | Send SSH_MSG_NEWKEYS under the old keys; everything sent after it uses the new ones. | RFC 4253 section 7.3 |
| TRN-59 | MUST | After receiving SSH_MSG_NEWKEYS, receive with the new keys and algorithms. | RFC 4253 section 7.3 |
| TRN-60 | MUST | With implicit server authentication, the client waits for the service reply before sending more. | RFC 4253 sections 7 and 10 |

X values: `A` IV client to server, `B` IV server to client, `C` encryption key client to server, `D` encryption key
server to client, `E` MAC key client to server, `F` MAC key server to client. A method may define another encoding of
K; the algorithm requirements record those.

## Messages during a key exchange

| Id | Strength | Requirement | Source |
|---|---|---|---|
| TRN-61 | MUST NOT | From its own KEXINIT to its own NEWKEYS a side sends no message numbered 50 or above. | RFC 4253 section 7.1 |
| TRN-62 | MUST NOT | In that window it sends no SERVICE_REQUEST, SERVICE_ACCEPT or second KEXINIT. | RFC 4253 section 7.1 |
| TRN-63 | MUST | During a re-exchange, process messages still in flight before the peer's KEXINIT arrives. The first exchange under strict key exchange allows none (TRN-116). | RFC 4253 section 7.1 |

## Rekeying

| Id | Strength | Requirement | Source |
|---|---|---|---|
| TRN-64 | MUST | A KEXINIT received outside an exchange is answered with one's own KEXINIT. | RFC 4253 section 9 |
| TRN-65 | MAY | Either side starts a re-exchange; client and server roles do not change. | RFC 4253 section 9 |
| TRN-66 | MUST | A re-exchange runs under the current algorithms; new ones apply after NEWKEYS. | RFC 4253 section 9 |
| TRN-67 | MUST | It recomputes all keys and IVs and resets compression and cipher contexts. | RFC 4253 section 9 |
| TRN-68 | MAY | Algorithms and host keys may change; the session identifier does not. | RFC 4253 section 9 |
| TRN-69 | RECOMMENDED | Rekey after each gigabyte of data (2^30 bytes) or each hour, whichever comes first. | RFC 4253 section 9 |
| TRN-70 | SHOULD NOT | Do not send more than 2^32 packets between key exchanges. | RFC 4344 section 3.1 |
| TRN-71 | SHOULD | Rekey before receiving more than 2^32 packets; preferably once past 2^31. | RFC 4344 section 3.1 |
| TRN-72 | SHOULD NOT | For a block size L of 128 bits or more, do not process more than 2^(L/4) blocks per key, either way. | RFC 4344 section 3.2 |
| TRN-73 | SHOULD | For smaller block sizes, rekey at least once per gigabyte; the source calls this advisable. | RFC 4344 section 3.2 |
| TRN-74 | MUST | Rekey before the sequence number wraps. | RFC 4251 section 9.3.3 |

For AES, L is 128 and TRN-72 gives 2^32 blocks, which is 64 GiB, so TRN-69 is reached first. A plugged-in cipher must
declare its block size so that TRN-72 and TRN-73 can be applied.

## Services

| Id | Strength | Requirement | Source |
|---|---|---|---|
| TRN-75 | MUST | After key exchange the client sends SERVICE_REQUEST with `string service name`. | RFC 4253 section 10 |
| TRN-76 | MUST | A server that provides and permits the service answers SERVICE_ACCEPT with the same name. | RFC 4253 section 10 |
| TRN-77 | MUST | A server that rejects the request disconnects, and should say why. | RFC 4253 section 10 |

Reserved service names are `ssh-userauth` and `ssh-connection`; a private service uses `name@domain` (RFC 4253
section 10).

## Disconnect, ignore, debug, unimplemented

| Message | Fields after the number | Source |
|---|---|---|
| DISCONNECT | `uint32 reason`, `string description` (UTF-8), `string language tag` | RFC 4253 section 11.1 |
| IGNORE | `string data` | RFC 4253 section 11.2 |
| DEBUG | `boolean always_display`, `string message` (UTF-8), `string language tag` | RFC 4253 section 11.3 |
| UNIMPLEMENTED | `uint32 sequence number of the rejected packet` | RFC 4253 section 11.4 |

| Id | Strength | Requirement | Source |
|---|---|---|---|
| TRN-78 | MUST | Process DISCONNECT at any time; after sending or receiving it, no more data is sent or accepted. | RFC 4253 section 11.1 |
| TRN-79 | MUST | Understand and ignore IGNORE at any time after the identification exchange, except in the first exchange under strict key exchange (TRN-116). | RFC 4253 section 11.2 |
| TRN-80 | MUST | Understand DEBUG; ignoring it is allowed, except in the first exchange under strict key exchange (TRN-116). Show it if `always_display`, otherwise only on request. | RFC 4253 section 11.3 |
| TRN-81 | MUST | Answer each unrecognized message with UNIMPLEMENTED, in receive order, and otherwise ignore it. | RFC 4253 section 11.4 |
| TRN-82 | SHOULD | Escape control characters (TRN-21) before showing a description or debug text. | RFC 4253 sections 11.1 and 11.3 |

Disconnect reason codes (RFC 4253 section 11.1), each named `SSH_DISCONNECT_` plus the text below:

| Code | Name | Code | Name |
|---|---|---|---|
| 1 | HOST_NOT_ALLOWED_TO_CONNECT | 9 | HOST_KEY_NOT_VERIFIABLE |
| 2 | PROTOCOL_ERROR | 10 | CONNECTION_LOST |
| 3 | KEY_EXCHANGE_FAILED | 11 | BY_APPLICATION |
| 4 | RESERVED | 12 | TOO_MANY_CONNECTIONS |
| 5 | MAC_ERROR | 13 | AUTH_CANCELLED_BY_USER |
| 6 | COMPRESSION_ERROR | 14 | NO_MORE_AUTH_METHODS_AVAILABLE |
| 7 | SERVICE_NOT_AVAILABLE | 15 | ILLEGAL_USER_NAME |
| 8 | PROTOCOL_VERSION_NOT_SUPPORTED | 0xFE000000 up | private use |

| Id | Strength | Requirement | Source |
|---|---|---|---|
| TRN-124 | MUST | A DISCONNECT uses the reason codes of the table above; 4 is reserved and never sent. | RFC 4253 section 11.1 |

## Host keys, policy and security

| Id | Strength | Requirement | Source |
|---|---|---|---|
| TRN-83 | SHOULD NOT | A client does not accept an unverified host key by default. | RFC 4251 section 4.1 |
| TRN-84 | SHOULD | A client can be set to refuse any host key it cannot verify. | RFC 4251 section 4.1 |
| TRN-85 | SHOULD | A changed host key produces a warning with enough detail to decide; our client reports it as a distinct failure (KEY-63). | RFC 4251 section 9.3.4 |
| TRN-86 | SHOULD | Encryption, MAC and compression are configurable per direction, with a stated preference. | RFC 4251 section 4.3 |
| TRN-87 | SHOULD NOT | The `none` cipher and `none` MAC are for debugging only; warn when a MAC of `none` is on. | RFC 4251 sections 9.3.1 and 9.3.2 |
| TRN-88 | SHOULD | With a CBC cipher, send an IGNORE packet before data when the next IV may already be visible. | RFC 4251 section 9.3.1 |
| TRN-89 | SHOULD | Use IGNORE and variable padding against traffic analysis. | RFC 4251 section 9.3.9 |
| TRN-90 | SHOULD | Offer configurable limits on unauthenticated connections (OPS-42). | RFC 4251 section 9.3.5 |

## Extension negotiation

| Id | Strength | Requirement | Source |
|---|---|---|---|
| TRN-91 | MUST | To receive extensions, add `ext-info-c` (client) or `ext-info-s` (server) to `kex_algorithms` in the first KEXINIT. | RFC 8308 section 2.1 |
| TRN-92 | MUST NOT | Do not send the indicator of the other role; the peer may disconnect if one does. | RFC 8308 section 2.2 |
| TRN-93 | MUST | If an indicator name is negotiated as the key exchange method, disconnect. | RFC 8308 section 2.2 |
| TRN-94 | MUST | A side that sent an indicator accepts EXT_INFO from the peer. Sending it is optional. | RFC 8308 section 2.2 |
| TRN-95 | MUST | EXT_INFO is `uint32 nr-extensions` followed by that many `string name`, `string value` pairs. | RFC 8308 section 2.3 |
| TRN-96 | MUST | A client's EXT_INFO is the packet right after its first NEWKEYS. | RFC 8308 section 2.4 |
| TRN-97 | MAY | A server sends it right after its first NEWKEYS, right before USERAUTH_SUCCESS, both or neither. | RFC 8308 section 2.4 |
| TRN-98 | MUST | A client that sent `ext-info-c` accepts both server positions and requires neither. | RFC 8308 section 2.4 |
| TRN-99 | MUST | A second server EXT_INFO replaces the first; both sides re-evaluate. | RFC 8308 section 2.4 |
| TRN-100 | MUST | Ignore unknown extension names and their values, whatever bytes they hold. Order has no meaning. | RFC 8308 section 2.5 |
| TRN-101 | MUST | Accept a well-formed EXT_INFO up to the maximum packet length. | RFC 8308 section 2.5 |
| TRN-102 | SHOULD | A server with public key authentication sends `server-sig-algs`, a name-list of all it may accept. | RFC 8308 section 3.1 |
| TRN-103 | MUST NOT | Without `server-sig-algs`, a client assumes nothing about supported public key algorithms. The legacy fallback of ALG-32 is the one exception. | RFC 8308 section 3.1 |
| TRN-104 | MAY | A client may try an algorithm that `server-sig-algs` does not list. | RFC 8308 section 3.1 |

A server may ignore a `server-sig-algs` from a client and may disconnect (RFC 8308 section 3.1).

`delay-compression` (RFC 8308 section 3.2) carries a string that holds two name-lists, client to server then server to
client.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| TRN-105 | MUST | It takes effect only if both sides send it. No common entry in a direction means disconnect. | RFC 8308 section 3.2 |
| TRN-106 | MUST NOT | Its lists name no method that has its own delayed start. | RFC 8308 section 3.2 |
| TRN-107 | MUST | The new compression applies from the server's first packet after USERAUTH_SUCCESS and the client's first packet after NEWCOMPRESS, so NEWCOMPRESS uses the old compression. | RFC 8308 section 3.2 |
| TRN-108 | MUST | The client sends NEWCOMPRESS within a reasonable number of messages after it receives USERAUTH_SUCCESS, not necessarily as the first. | RFC 8308 section 3.2, TRN-G26 |
| TRN-109 | MUST | An unchanged algorithm that was already compressing has its state reset. | RFC 8308 section 3.2 |
| TRN-110 | MUST NOT | A side that signals it starts no re-exchange before its trigger message, or before success if not agreed. | RFC 8308 section 3.2.1 |

`delay-compression` and `zlib@openssh.com` are separate mechanisms. This page owns the first; the
[algorithm requirements](algorithms.md) own the second (ALG-55 to ALG-57), and TRN-106 keeps them apart.

`no-flow-control` (value `p` or `s`, section 3.3) and `elevation` (value `y`, `n` or `d`, section 3.4) change the
connection protocol and are listed with it.

## Strict key exchange

Experimental, from draft-ietf-sshm-strict-kex-03. Revision 03 was the newest on 22 December 2026.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| TRN-111 | MUST | Signal support in the first KEXINIT: client `kex-strict-c`, server `kex-strict-s`. | draft-ietf-sshm-strict-kex-03 section 3.1 |
| TRN-112 | SHOULD | Also offer `kex-strict-c-v00@openssh.com` and `kex-strict-s-v00@openssh.com`. | draft-ietf-sshm-strict-kex-03 section 3.1 |
| TRN-113 | MUST | Enable it when both offer the standard pair, or both offer the pre-standard pair. | draft-ietf-sshm-strict-kex-03 section 3.1 |
| TRN-114 | MUST NOT | Do not enable it when one side offers only the standard name and the other only the other. | draft-ietf-sshm-strict-kex-03 section 3.1 |
| TRN-115 | MUST | Ignore these names in every later KEXINIT. The setting lasts for the whole connection. | draft-ietf-sshm-strict-kex-03 section 3.1 |
| TRN-116 | MUST | During the first exchange, end the connection on any message that is not part of it. | draft-ietf-sshm-strict-kex-03 section 3.2 |
| TRN-117 | MUST | Check that the peer's KEXINIT was its first packet. | draft-ietf-sshm-strict-kex-03 section 3.2 |
| TRN-118 | MUST | End the connection if a sequence number would wrap before the first exchange completes. | draft-ietf-sshm-strict-kex-03 section 3.2 |
| TRN-119 | MUST | Accept each key exchange message only as many times as the method sends it. | draft-ietf-sshm-strict-kex-03 section 3.2 |
| TRN-120 | MUST | Reset the send sequence number to 0 after each NEWKEYS sent, the first and every later one. | draft-ietf-sshm-strict-kex-03 section 3.3 |
| TRN-121 | MUST | Reset the expected receive number after each NEWKEYS received. | draft-ietf-sshm-strict-kex-03 section 3.3 |
| TRN-122 | SHOULD | UNIMPLEMENTED carries the reset numbering: the first packet after NEWKEYS is 0. | draft-ietf-sshm-strict-kex-03 section 3.3 |

Permitted messages (section 3.2) are KEXINIT, NEWKEYS and the method's own: KEXDH_INIT and REPLY for
`diffie-hellman-*`, the five group exchange messages of RFC 4419, KEX_ECDH_INIT and REPLY for ECDH and sntrup761
with X25519, KEX_HYBRID_INIT and REPLY for the ML-KEM hybrids. A plugged-in method must declare its message numbers,
their direction and how often each may occur, or TRN-116 and TRN-119 cannot be enforced.

## Spec gaps

Each gap is a silent or ambiguous clause. The chosen reading is ours and binds the implementation.

| Id | Source | Readings | Choice and reason |
|---|---|---|---|
| TRN-G1 | RFC 4253 section 4.2 | No limit on lines before the identification, or their length. | Cap both, 1024 lines and 8192 bytes per line, configurable. Bounds memory before authentication. |
| TRN-G2 | RFC 4253 sections 4.2 and 5.1 | A bare LF is rejected, or tolerated for old peers. | Require CR LF. One exception: a client takes a bare LF after a server's `1.99` identification, because section 5.1 tells such a server to send no CR. |
| TRN-G3 | RFC 4253 sections 5 and 5.1 | `1.99` must be read as 2.0, or section 5 applies only to implementations with 1.x support. | A client reads a server's `1.99` as 2.0, as section 5.1 requires of every 2.0 client, and hashes the line as received. A server refuses a client's `1.99` (reason 8): section 5.1 describes it for servers only. SSH-1 itself stays out of scope. |
| TRN-G4 | RFC 4253 section 4.2 | What a receiver does with `-` in `softwareversion` or other rule breaks. | Accept printable US-ASCII, reject null and control bytes and overlong lines. The character rule binds the sender. |
| TRN-G5 | RFC 4253 section 6.1 | "Reasonable" length is not defined. | Default maximum 256 KiB, configurable, never below 35000; check before allocating. |
| TRN-G6 | RFC 4253 section 6 | No behaviour for bad padding, bad alignment or a length below the minimum. | Before keys are on, and for a length that can be checked without decrypting, PROTOCOL_ERROR. Every failure found after decrypting (tag, MAC, padding, the packet's inner lengths, an encrypted packet length) ends the connection with one indistinct MAC_ERROR. Not revealing which check failed is GoldBull design; the source does not ask for it. |
| TRN-G7 | RFC 4253 section 6 | An empty payload is not forbidden. | Protocol error: a packet without a message number has no meaning. |
| TRN-G8 | RFC 4253 section 6.2 | No limit on the decompressed size. | Apply the TRN-G5 limit to decompressed output and stop inflating at it (COMPRESSION_ERROR). |
| TRN-G9 | RFC 4253 section 6.4, RFC 4251 section 9.3.3 | A bad MAC discards the packet, or ends the connection. | Disconnect with MAC_ERROR; the stream cannot be resynchronised. |
| TRN-G10 | RFC 4344 section 3, RFC 4251 section 9.3.3 | SHOULD limit of 2^32 packets against MUST rekey before wrap. | Rekey at 2^31 packets; disconnect if a key reaches 2^32. |
| TRN-G11 | RFC 4251 section 9.3.2 | Says rekeying should happen after 2^28 packets at most, derived from 1 GB of 16-byte packets; that derivation gives 2^26. | No separate packet limit at 2^28: the byte limit of TRN-69 is reached first, after 2^26 packets of 16 bytes. |
| TRN-G12 | RFC 4253 section 9 | Whether the gigabyte and block counts are per direction or in total, and the size of a gigabyte. | Count each direction, in units of 2^30 bytes; either count can start a rekey. |
| TRN-G13 | RFC 4253 sections 7.1 and 9 | No limit on waiting for a peer that does not finish a re-exchange. | Time out, and bound the data queued meanwhile. The first exchange is TRN-G37. |
| TRN-G14 | RFC 4253 section 7.1 | "At least one name" covers all lists, or only algorithm lists. | Language lists may be empty, as the same section later says. |
| TRN-G15 | RFC 4251 section 5, RFC 4253 section 7.1 | Handling of empty names, bad characters, long or repeated names in a list. | Malformed list is a protocol error; unknown names, long ones included, are skipped; repeats are ignored. |
| TRN-G16 | RFC 4253 section 7.1 | A non-zero reserved field or trailing bytes in KEXINIT. | Ignore the reserved value; reject trailing bytes. The payload is hashed as received. |
| TRN-G17 | RFC 4253 section 11.4 | A known message in the wrong state is not "unrecognized". | Disconnect with PROTOCOL_ERROR. UNIMPLEMENTED is for unknown numbers. |
| TRN-G18 | RFC 4253 section 10 | Reason code and a SERVICE_ACCEPT with another name are not stated. | SERVICE_NOT_AVAILABLE for an unknown service; a wrong name is a protocol error. |
| TRN-G19 | RFC 4253 sections 11.2 and 11.3 | No limit on IGNORE or DEBUG traffic. | Count them for rekeying, and limit their number before authentication. |
| TRN-G20 | RFC 8308 section 2.1 | An indicator in a later KEXINIT. | Ignore it; extension support is fixed by the first exchange. |
| TRN-G21 | RFC 8308 sections 2.3 and 2.5 | Repeated extension names, or a count larger than the packet. | Keep the first of a repeat; check the count against the bytes left before allocating. |
| TRN-G22 | draft-ietf-sshm-strict-kex-03 section 3.2 | Whether DISCONNECT is allowed during the first strict exchange. | Honour it: the connection ends either way. UNIMPLEMENTED, IGNORE and DEBUG end it with PROTOCOL_ERROR. |
| TRN-G23 | draft-ietf-sshm-strict-kex-03 section 3.2, RFC 4253 section 7.1 | Whether a discarded wrong guess counts against TRN-119. | It does not; discard it first, then accept the correct message once. |
| TRN-G24 | draft-ietf-sshm-strict-kex-03 section 3.2 | No reason code for a strict violation. | PROTOCOL_ERROR. |
| TRN-G25 | draft-ietf-sshm-strict-kex-03 section 3.2 | Methods the draft does not list. | Permit exactly the messages the method declares. |
| TRN-G26 | RFC 8308 section 3.2 | "A reasonable number" of messages has no bound, and the message need not come first. | Our client sends it as its next packet, which is stricter than the source; our server accepts it later. |
| TRN-G27 | RFC 4251 section 5 | TRN-7 forbids unneeded mpint bytes and says nothing to a reader that meets them. | Reject them, except redundant leading 0x00 bytes on `r` and `s` of an ECDSA signature being verified, which are skipped: peers send them with a correct signature. |
| TRN-G28 | RFC 4253 section 4.2 | Whether the line cap of TRN-G1 counts CR LF. | It does. |
| TRN-G29 | RFC 4253 section 6.1 | What the maximum of TRN-G5 counts, and the reason code over it. | The whole packet with its MAC or tag; PROTOCOL_ERROR, or MAC_ERROR when the length is known only after decrypting (TRN-G6). |
| TRN-G30 | RFC 4253 sections 7.1 and 11.1 | No reason code is named for no common algorithm, an indicator name chosen as the method, or mismatched AEAD_AES choices. | KEY_EXCHANGE_FAILED. |
| TRN-G31 | RFC 5656 section 4, RFC 4253 section 11.1 | No reason code is named for an invalid ECDH point or a bad host signature. | KEY_EXCHANGE_FAILED. |
| TRN-G32 | RFC 4253 section 9 | No reason code for the re-exchange timeout of TRN-G13. | KEY_EXCHANGE_FAILED. |
| TRN-G33 | RFC 4253 sections 11.2 and 11.3 | The number and reason code of the limit in TRN-G19. | 16 messages before authentication; PROTOCOL_ERROR. |
| TRN-G34 | RFC 4251 section 9.3.5 | No reason code for the unauthenticated connection cap of TRN-90. | TOO_MANY_CONNECTIONS. |
| TRN-G35 | RFC 8308 section 3.2 | No reason code is named for no common `delay-compression` entry, or for a delayed-start name in its lists. | COMPRESSION_ERROR. |
| TRN-G36 | RFC 4251 section 9.3.8, RFC 10042 | TRN-53 puts stronger methods first; ALG-G13 puts hybrids before plain ECDH. | Hybrids first, and strength order within each group. |
| TRN-G37 | RFC 4253 section 7 | No limit on waiting for a peer that does not finish the first handshake. | A configurable handshake timeout, 30 seconds by default. When it passes, disconnect with KEY_EXCHANGE_FAILED; before the identification exchange is complete, only close. |
| TRN-G38 | RFC 4253 sections 8 and 11.1 | No reason code is named for a host key blob of the wrong type, or a malformed one. | KEY_EXCHANGE_FAILED. |
| TRN-G39 | RFC 4432 section 4, RFC 4253 section 11.1 | No reason code is named for an unusable RSA transient key. | KEY_EXCHANGE_FAILED. |
| TRN-G40 | RFC 4253 sections 7 and 11.1 | The specification names no code for a plugged-in key exchange method that aborts or throws. | The method's code when it gives one, otherwise KEY_EXCHANGE_FAILED. |
| TRN-G41 | RFC 4253 sections 5 and 11.1 | No reason code is named for a peer that offers a version other than 2.0, such as 1.5 or 3.0; TRN-G3 covers 1.99. | PROTOCOL_VERSION_NOT_SUPPORTED. |
| TRN-G42 | RFC 4253 section 9 | No specification limits how many completed re-exchanges a peer may start back to back. | A configurable rate limit (GoldBull design), because each exchange costs CPU: at most 10 peer-started back-to-back re-exchanges (less than 1 MiB of data since the previous one) in any 60 seconds by default; the next one disconnects with KEY_EXCHANGE_FAILED. The data condition spares a fast peer that rekeys by volume. |
| TRN-G43 | RFC 4251 section 5, RFC 4253 section 11.1 | No reason code is named for a message whose fields cannot be decoded. | PROTOCOL_ERROR. TRN-G6 covers the packet framing, not the message fields. |
| TRN-G44 | RFC 8308 section 3.1 | A server may ignore a `server-sig-algs` from a client, or disconnect. | Ignore it. |
| TRN-G45 | RFC 8308 section 3.2.1 | TRN-110 does not name the trigger message of each side. | The server's is USERAUTH_SUCCESS and the client's is NEWCOMPRESS, each when it has sent it (TRN-107). |
| TRN-G46 | RFC 4253 section 6; draft-ietf-sshm-chacha20-poly1305-04 sections 6 and 7 | The draft encrypts the length apart and states no minimum of its own. Aligned without the length field, a `packet_length` of 8 makes a packet of 12 bytes before the tag, under the 16 of TRN-26; a receiver refuses it or takes it. | A deliberate GoldBull tolerance: take it, for a cipher whose length is encrypted apart and left out of the alignment only, and keep sending 16 bytes or more. The packet is aligned, padded and authenticated, so refusing it would end a connection for nothing. |

RFC 4253 marks `ssh-dss`, SHA-1 key exchange, `3des-cbc` and `hmac-sha1` as required or recommended. That conflict
with current practice is settled in the algorithm requirements.
