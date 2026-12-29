# SSH connection protocol requirements

Requirements of the `ssh-connection` service: global requests, channels, flow control, sessions, terminals, signals
and break. Paraphrased from RFC 4254 (connection protocol), RFC 4335 (break), RFC 8160 (IUTF8) and RFC 8308
(`no-flow-control`, `elevation`). Each requirement has an id, a strength (the source's RFC 2119 keyword) and a source. TCP/IP and X11 forwarding are in the forwarding requirements.

Strength "Design" marks a GoldBull design choice: its source column names the section or gap that supports
or explains it, or says "GoldBull design" when no document does. A rule the source states without a keyword is
listed as MUST, and advice worded without a keyword as SHOULD.

## Messages

| Number | Message | Fields after the number | Source |
|---|---|---|---|
| 80 | GLOBAL_REQUEST | `string name`, `boolean want reply`, data | RFC 4254 section 4 |
| 81 | REQUEST_SUCCESS | response data | RFC 4254 section 4 |
| 82 | REQUEST_FAILURE | none | RFC 4254 section 4 |
| 90 | CHANNEL_OPEN | `string type`, `uint32 sender`, `uint32 window`, `uint32 max packet`, data | RFC 4254 section 5.1 |
| 91 | OPEN_CONFIRMATION | `uint32 recipient`, `uint32 sender`, `uint32 window`, `uint32 max packet`, data | RFC 4254 section 5.1 |
| 92 | OPEN_FAILURE | `uint32 recipient`, `uint32 reason`, `string description`, `string language` | RFC 4254 section 5.1 |
| 93 | WINDOW_ADJUST | `uint32 recipient`, `uint32 bytes to add` | RFC 4254 section 5.2 |
| 94 | CHANNEL_DATA | `uint32 recipient`, `string data` | RFC 4254 section 5.2 |
| 95 | EXTENDED_DATA | `uint32 recipient`, `uint32 data type`, `string data` | RFC 4254 section 5.2 |
| 96 | CHANNEL_EOF | `uint32 recipient` | RFC 4254 section 5.3 |
| 97 | CHANNEL_CLOSE | `uint32 recipient` | RFC 4254 section 5.3 |
| 98 | CHANNEL_REQUEST | `uint32 recipient`, `string type`, `boolean want reply`, data | RFC 4254 section 5.4 |
| 99 | CHANNEL_SUCCESS | `uint32 recipient` | RFC 4254 section 5.4 |
| 100 | CHANNEL_FAILURE | `uint32 recipient` | RFC 4254 section 5.4 |

## Global requests

| Id | Strength | Requirement | Source |
|---|---|---|---|
| CON-1 | MUST | Either side may send a global request at any time; the receiver responds appropriately. | RFC 4254 section 4 |
| CON-2 | MUST | An unknown or unsupported request gets REQUEST_FAILURE when a reply is wanted. | RFC 4254 section 4 |
| CON-3 | REQUIRED | Replies to global requests are sent in the order of the requests. | RFC 4254 section 4 |

Request names follow the naming rules of TRN-9 to TRN-12. A private request or channel type uses `name@domain`.

## Channels

| Id | Strength | Requirement | Source |
|---|---|---|---|
| CON-4 | MUST | Either side opens channels; each side numbers its own, and messages carry the recipient's number. | RFC 4254 section 5 |
| CON-5 | MUST NOT | No data is sent before the peer granted window space. | RFC 4254 section 5 |
| CON-6 | MUST | An unsupported channel type gets OPEN_FAILURE. | RFC 4254 section 5.1 |
| CON-7 | Design | An unsupported channel type, private ones included, is refused with reason 3 (SSH_OPEN_UNKNOWN_CHANNEL_TYPE). | RFC 4254 section 5.1 |
| CON-8 | MUST | Window sizes up to 2^32 - 1 are handled, and a window never grows beyond that. | RFC 4254 section 5.2 |
| CON-9 | MUST | Data is at most the smaller of the peer's maximum packet size and the remaining window. | RFC 4254 section 5.2 |
| CON-10 | MUST | Data and extended data both use up the window. | RFC 4254 section 5.2 |
| CON-11 | MUST | Data beyond the window ends the connection with PROTOCOL_ERROR. | RFC 4254 section 5.2, CON-G1 |
| CON-12 | MUST NOT | Do not advertise a maximum packet size whose transport packet one would refuse to receive. | RFC 4254 section 5.2 |
| CON-13 | MUST NOT | Do not send data packets larger than one's own transport is willing to send. | RFC 4254 section 5.2 |
| CON-49 | Design | A zero window is accepted and waited on; a maximum packet size of 0 refuses the channel. | CON-G4 |
| CON-50 | Design | At most 100 channels per connection by default, configurable; further opens get RESOURCE_SHORTAGE. | CON-G5 |
| CON-14 | SHOULD | Send EOF when no more data will be sent. The channel stays open for the other direction. | RFC 4254 section 5.3 |
| CON-15 | MUST | Answer CLOSE with CLOSE unless already sent. | RFC 4254 section 5.3 |
| CON-16 | MUST | A channel is closed, and its number reusable, once CLOSE was both sent and received. | RFC 4254 section 5.3 |
| CON-17 | MAY | CLOSE may be sent without EOF. EOF, CLOSE and requests need no window. | RFC 4254 sections 5.3 and 5.4 |
| CON-18 | RECOMMENDED | Deliver data received before CLOSE to its destination. | RFC 4254 section 5.3 |
| CON-19 | MUST | A channel request without reply wanted gets none; otherwise SUCCESS, FAILURE or a type-specific message. | RFC 4254 section 5.4 |
| CON-20 | MUST | An unknown or unsupported channel request returns CHANNEL_FAILURE. | RFC 4254 section 5.4 |
| CON-21 | MUST | Replies for one channel keep request order; replies of different channels may interleave. | RFC 4254 section 4 |
| CON-22 | MAY | A client sends more messages without waiting for a reply. | RFC 4254 section 5.4 |

Open failure reasons (RFC 4254 section 5.1):

| Code | Reason |
|---|---|
| 1 | SSH_OPEN_ADMINISTRATIVELY_PROHIBITED |
| 2 | SSH_OPEN_CONNECT_FAILED |
| 3 | SSH_OPEN_UNKNOWN_CHANNEL_TYPE |
| 4 | SSH_OPEN_RESOURCE_SHORTAGE |
| 0xFE000000 to 0xFEFFFFFF | local reasons for local channel types |
| 0xFF000000 and above | experimental |

Extended data type 1 is standard error. Types from 0xFE000000 are private (RFC 4254 section 5.2).

## Sessions

A session is a shell, a command or a subsystem, opened as channel type `session`.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| CON-23 | SHOULD | A client rejects `session` opens from the server. | RFC 4254 section 6.1 |
| CON-24 | SHOULD | A client ignores `pty-req`, `shell`, `exec` and `subsystem` requests from the server. | RFC 4254 sections 6.2 and 6.5 |
| CON-25 | MUST | Only one of `shell`, `exec` or `subsystem` succeeds per channel. | RFC 4254 section 6.5 |
| CON-26 | MUST | A command is checked by the access policy (OPS-34) before it runs and is refused when the policy denies it. | RFC 4254 section 6.5 |
| CON-27 | RECOMMENDED | Request and check replies to the three start requests. | RFC 4254 section 6.5 |
| CON-28 | SHOULD NOT | Starting a program does not stall the protocol; input and output go to the channel. | RFC 4254 section 6.5 |
| CON-29 | SHOULD | A server sets only the environment variables that policy allows by name, none by default. | RFC 4254 section 6.4 |

| Request | Data after `want reply` | Source |
|---|---|---|
| `pty-req` | `string TERM`, `uint32` columns, rows, width px, height px, `string modes` | RFC 4254 section 6.2 |
| `env` | `string name`, `string value` | RFC 4254 section 6.4 |
| `shell` | none | RFC 4254 section 6.5 |
| `exec` | `string command` | RFC 4254 section 6.5 |
| `subsystem` | `string name` | RFC 4254 section 6.5 |
| `window-change` | `uint32` columns, rows, width px, height px; reply flag false | RFC 4254 section 6.7 |
| `xon-xoff` | `boolean client can do`; server to client, reply flag false | RFC 4254 section 6.8 |
| `signal` | `string name` without `SIG`; reply flag false | RFC 4254 section 6.9 |
| `exit-status` | `uint32 status`; reply flag false | RFC 4254 section 6.10 |
| `exit-signal` | `string name`, `boolean core dumped`, `string message`, `string language`; reply flag false | RFC 4254 section 6.10 |
| `break` | `uint32 length in ms` | RFC 4335 section 3 |

| Id | Strength | Requirement | Source |
|---|---|---|---|
| CON-30 | MUST | Zero terminal dimensions are ignored; non-zero character sizes override pixel sizes. | RFC 4254 section 6.2 |
| CON-31 | SHOULD | `window-change` gets no response. | RFC 4254 section 6.7 |
| CON-32 | MAY | A client may ignore `xon-xoff`. Flow control starts at the server. | RFC 4254 section 6.8 |
| CON-33 | SHOULD | A system without signals ignores `signal`. | RFC 4254 section 6.9 |
| CON-34 | RECOMMENDED | Return `exit-status`; no reply follows, and the channel is then closed. | RFC 4254 section 6.10 |
| CON-51 | Design | A `signal` request delivers the named signal to the program of its channel. | RFC 4254 section 6.9 |

Signal names are ABRT, ALRM, FPE, HUP, ILL, INT, KILL, PIPE, QUIT, SEGV, TERM, USR1, USR2, or a private
`name@xyz` form (RFC 4254 section 6.10).

## Terminal modes

The `modes` string is a sequence of opcode and `uint32` argument pairs ending with opcode 0.

| Id | Strength | Requirement | Source |
|---|---|---|---|
| CON-35 | MUST | Opcodes 1 to 159 take one `uint32`. An opcode of 160 or above stops the parsing. | RFC 4254 section 8 |
| CON-36 | SHOULD | The client sends every mode it knows; the server may ignore unknown ones. | RFC 4254 section 8 |
| CON-37 | SHOULD | Flag arguments are 0 or 1. | RFC 4254 section 8 |

| Opcodes | Modes (in order) | Source |
|---|---|---|
| 1 to 18 | VINTR, VQUIT, VERASE, VKILL, VEOF, VEOL, VEOL2, VSTART, VSTOP, VSUSP, VDSUSP, VREPRINT, VWERASE, VLNEXT, VFLUSH, VSWTCH, VSTATUS, VDISCARD | RFC 4254 section 8 |
| 30 to 41 | IGNPAR, PARMRK, INPCK, ISTRIP, INLCR, IGNCR, ICRNL, IUCLC, IXON, IXANY, IXOFF, IMAXBEL | RFC 4254 section 8 |
| 42 | IUTF8 | RFC 8160 section 3 |
| 50 to 62 | ISIG, ICANON, XCASE, ECHO, ECHOE, ECHOK, ECHONL, NOFLSH, TOSTOP, IEXTEN, ECHOCTL, ECHOKE, PENDIN | RFC 4254 section 8 |
| 70 to 75 | OPOST, OLCUC, ONLCR, OCRNL, ONOCR, ONLRET | RFC 4254 section 8 |
| 90 to 93 | CS7, CS8, PARENB, PARODD | RFC 4254 section 8 |
| 128, 129 | TTY_OP_ISPEED, TTY_OP_OSPEED (baud) | RFC 4254 section 8 |

A control character of 255 means none (RFC 4254 section 8).

## Break

| Id | Strength | Requirement | Source |
|---|---|---|---|
| CON-38 | SHOULD | A general-purpose client can send `break`. | RFC 4335 section 3 |
| CON-39 | MUST | With `want reply`, answer SUCCESS if a break of any kind was done, else FAILURE. | RFC 4335 section 3 |
| CON-40 | SHOULD | Read a length above 3000 ms as 3000 and below 500 ms as 500; 0 means the device default. | RFC 4335 section 3 |
| CON-41 | SHOULD | Without a serial port, treat break as an attention signal and pass it on along chained sessions. | RFC 4335 section 3 |
| CON-42 | SHOULD | Limit break to users with the privilege for it, per port or server. | RFC 4335 section 4 |

## Elevation and no flow control

| Id | Strength | Requirement | Source |
|---|---|---|---|
| CON-43 | SHOULD | When the client sent the `elevation` extension, a supporting server sends global request `elevation`, `want reply` false, after authentication. | RFC 8308 section 3.4 |
| CON-44 | SHOULD | Without the client's `elevation` extension the server behaves as for the value `d`, which asks for its default behaviour. | RFC 8308 section 3.4 |
| CON-45 | MUST | With `no-flow-control` in effect, ignore window sizes and WINDOW_ADJUST. | RFC 8308 section 3.3 |
| CON-46 | MUST | With `no-flow-control` in effect, refuse a second simultaneous channel. | RFC 8308 section 3.3 |
| CON-47 | SHOULD | A server still allows one channel after another. | RFC 8308 section 3.3 |
| CON-48 | MUST | `no-flow-control` needs both sides to send it and one to send `p`. | RFC 8308 section 3.3 |
| CON-52 | Design | Without flow control a side stops reading while the unread data of a connection is above `MaximumBufferedBytes`. While it waits for a reply of the peer or a key exchange runs, it reads on and ends the connection with PROTOCOL_ERROR when the unread data is above twice that figure. | CON-45, GoldBull design |

The `elevation` global request is `string "elevation"`, `boolean false` (want reply), `boolean` performed.

## Spec gaps

| Id | Source | Readings | Choice and reason |
|---|---|---|---|
| CON-G1 | RFC 4254 section 5.2 | What happens on data past the window, an oversized packet or a window overflow. | Data past the window or over the packet limit, or a window above 2^32 - 1, ends the connection with PROTOCOL_ERROR; ignoring it would corrupt streams silently. |
| CON-G2 | RFC 4254 sections 5 and 5.3 | Messages for an unknown, not yet open or already closed channel. | Protocol error and disconnect. |
| CON-G3 | RFC 4254 section 5.3 | Data after EOF or CLOSE. | Protocol error. |
| CON-G4 | RFC 4254 section 5.1 | A maximum packet size of 0, or a window of 0. | Accept a zero window and wait; refuse a maximum packet of 0 (CON-49). |
| CON-G5 | RFC 4254 section 5.1 | No limit on the number of channels. | Configurable cap; refuse with RESOURCE_SHORTAGE. |
| CON-G6 | RFC 4254 section 4 | A reply with no outstanding request. | Protocol error. |
| CON-G7 | RFC 4254 sections 4 and 5.4 | No time limit for replies. | A caller-set timeout; a late reply is still matched in order. |
| CON-G8 | RFC 4254 section 6.5 | A second start request on a channel. | Answer CHANNEL_FAILURE. |
| CON-G9 | RFC 4254 section 6.10 | `exit-status` and `exit-signal` both sent, or sent after EOF. | Keep the first of the two; accept them until CLOSE. |
| CON-G10 | RFC 4254 section 6.4 | `env` after the program started. | Answer CHANNEL_FAILURE. |
| CON-G11 | RFC 4254 section 8 | A truncated or unterminated mode string. | Use the pairs read so far; a truncated argument ends the parsing. |
| CON-G12 | RFC 4254 section 8 | What an unknown opcode below 160 means. | It has one `uint32`; skip it. |
| CON-G13 | RFC 4335 section 3 | `break` before any program or terminal. | Answer CHANNEL_FAILURE. |
| CON-G14 | RFC 8308 section 3.3 | Whether a WINDOW_ADJUST received is an error. | Ignore it, as the section says. |
| CON-G15 | RFC 4254 sections 5.3 and 5.4 | A request that wants a reply arrives after we sent CLOSE and before the peer's CLOSE: it asks for a response, and the peer may already have freed the channel. | Send nothing on a channel after CLOSE; a requester ends its pending requests when CLOSE arrives. |
| CON-G16 | RFC 4254 sections 6.9 and 6.10 | A signal name that is neither listed nor `name@domain` has no stated handling. | Ignore it; answer CHANNEL_FAILURE if a reply was wanted. |

## What an extension contract must express

A plugged-in channel type needs: its name; open data in both directions; a failure reason; channel requests of its
own with replies; extended data types; and the window and packet limits of CON-9. A plugged-in global request needs
its name, data, optional reply data and ordered replies. A subsystem is a name plus a byte stream over the channel.
