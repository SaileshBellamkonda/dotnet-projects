# Test cases: prompt automation and terminal control sequences

Clause ids are requirements of [the operations requirements](../spec/operations.md) (OPS). Unless a case says
otherwise, the automation package runs over a shell channel of the client, the server is a scripted fake that writes
the bytes the case states, and time is controlled.

## TC-AUTO-001 Expect and answer

- Clause: OPS-74 (Ecma-48 section 5.4)
- Preconditions: A script that waits for `name: ` and sends `alice`.
- Input: The fake writes `name: `.
- Expected: The script sends `alice` once and the step completes.

## TC-AUTO-002 Control sequence inside a prompt

- Clause: OPS-27 (Ecma-48 section 5.4); OPS-74 (Ecma-48 section 5.4)
- Preconditions: A script that waits for `Password:`.
- Input: `Pass`, `ESC [ 1 ; 31 m`, `word:` and a sequence that starts with 0x9B.
- Expected: The step matches the plain text `Password:`.

## TC-AUTO-003 Sequence split across reads

- Clause: OPS-74 (Ecma-48 section 5.4)
- Preconditions: A script that waits for `ok>`.
- Input: The bytes of `ok` plus a colour sequence plus `>`, delivered one byte per read.
- Expected: The step matches once, and no part of the sequence reaches the matched text.

## TC-AUTO-004 Parameter and final bytes

- Clause: OPS-27 (Ecma-48 section 5.4); OPS-28 (Ecma-48 sections 5.4.1 and 5.4.2)
- Preconditions: A parser.
- Input: `CSI ? 25 l`, `CSI ; 5 H` and `CSI 4 SP q`.
- Expected: The first is read as private use, the second with a default first parameter, the third with one
  intermediate byte; none leaves text behind.

## TC-AUTO-005 C1 controls in both forms

- Clause: OPS-29 (Ecma-48 section 5.3)
- Preconditions: An 8 bit stream and a 7 bit stream.
- Input: 0x9B `31 m` in the first and `ESC [ 31 m` in the second, each followed by `x`.
- Expected: Both give the text `x`.

## TC-AUTO-006 Control strings

- Clause: OPS-30 (Ecma-48 section 5.6)
- Preconditions: A parser.
- Input: APC, DCS, OSC, PM and SOS strings, each ended by ST and followed by `x`.
- Expected: Each string is removed whole and `x` remains.

## TC-AUTO-007 BEL ends an operating system command

- Clause: OPS-G6 (Ecma-48 section 5.6)
- Preconditions: A parser.
- Input: `ESC ] 0 ; title BEL prompt> `.
- Expected: The text is `prompt> `.

## TC-AUTO-008 C1 in UTF-8

- Clause: OPS-31 (GoldBull design)
- Preconditions: A UTF-8 stream.
- Input: The character U+009B followed by `2 J`, and the two byte character U+00DB inside a word.
- Expected: The first is read as CSI and removed; the second stays in the text.

## TC-AUTO-009 Byte 0x9B inside a UTF-8 character

- Clause: OPS-31 (GoldBull design)
- Preconditions: A UTF-8 stream.
- Input: A character whose encoding contains the byte 0x9B, such as U+00DB, split across two reads.
- Expected: It is decoded as one character and no control sequence starts.

## TC-AUTO-010 Length bounds

- Clause: OPS-32 (GoldBull design); OPS-G7 (Ecma-48 section 5.4)
- Preconditions: The default bounds.
- Input: A sequence of 4097 parameter bytes with no final byte, and a control string of 65537 bytes with no ST, each
  followed by `ready>`.
- Expected: The parser holds at most 4096 bytes of the sequence and 65536 bytes of the control string, recovers and
  matches `ready>` after each.

## TC-AUTO-011 Malformed input

- Clause: OPS-32 (GoldBull design)
- Preconditions: A parser.
- Input: `ESC` at the end of the stream, `ESC [` followed by 0x01, a lone 0x80 byte in UTF-8 and random bytes.
- Expected: No exception, and text after each is still delivered.

## TC-AUTO-012 Time limit of a wait

- Clause: OPS-75 (GoldBull design)
- Preconditions: Default settings.
- Input: The expected prompt never arrives.
- Expected: The step fails with a timeout at 30 seconds and sends nothing.

## TC-AUTO-013 Buffer limit

- Clause: OPS-75 (GoldBull design)
- Preconditions: Default settings.
- Input: The fake writes output without end that never matches.
- Expected: The step fails with a buffer limit error once 64 KiB of unmatched text is held.

## TC-AUTO-014 Slow pattern

- Clause: OPS-75 (GoldBull design)
- Preconditions: A pattern that backtracks heavily.
- Input: Output that triggers it.
- Expected: The match stops at the match time limit of 1 second and the step fails.

## TC-AUTO-015 Secret answer is not logged

- Clause: OPS-76 (GoldBull design)
- Preconditions: A step with a canary answer marked secret; logs at trace level and a recorder on the client.
- Input: Run it, once succeeding and once failing with a timeout after the send.
- Expected: The canary is in no log, recording, exception or transcript.

## TC-AUTO-016 Repeated prompt

- Clause: OPS-76 (GoldBull design)
- Preconditions: A step that answers `Password:` with a secret.
- Input: The fake writes `Password:` twice.
- Expected: The secret is sent once; the second prompt fails the script.

## TC-AUTO-017 Prompt faked before its step

- Clause: OPS-76 (GoldBull design)
- Preconditions: A script whose secret step follows a `sudo` command.
- Input: The fake prints `Password:` in the banner before the command is sent.
- Expected: Nothing is sent for that text; the secret step waits for a prompt after the command.

## TC-AUTO-018 Prompt hidden by cursor moves

- Clause: OPS-74 (Ecma-48 section 5.4)
- Preconditions: A step that waits for `Password:`.
- Input: `Password:` followed by sequences that move the cursor and overwrite the line on a real terminal.
- Expected: The step matches on the text with the sequences removed; the library does not emulate the screen layout.


## TC-AUTO-019 Control characters in the transcript

- Clause: OPS-33 (RFC 5424 section 8.2)
- Preconditions: A transcript shown on a console and written to a log.
- Input: Output with `ESC ] 0 ; x BEL` and `CSI 2 J`.
- Expected: Both outputs hold the sequences in escaped form only.

## TC-AUTO-020 Channel closes while waiting

- Clause: OPS-75 (GoldBull design); GoldBull design
- Preconditions: A step is waiting.
- Input: The server closes the channel.
- Expected: The step fails at once with an error that says the channel closed, without waiting for the time limit.

## TC-AUTO-021 Cancel a script

- Clause: OPS-75 (GoldBull design); GoldBull design
- Preconditions: A step is waiting.
- Input: Cancel the token.
- Expected: The step ends with cancellation and nothing more is sent.

## TC-AUTO-022 Standard error

- Clause: GoldBull design
- Preconditions: A shell without a terminal.
- Input: The prompt arrives on standard error.
- Expected: It is matched only when the step names standard error.

## TC-AUTO-023 Two scripts on one channel

- Clause: GoldBull design
- Preconditions: One automation object on a channel.
- Input: Start a second script while the first waits.
- Expected: The second is refused with an error and the first is not disturbed.
