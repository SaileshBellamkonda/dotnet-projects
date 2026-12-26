# Test cases: monitor protocol

The protocol between the monitor and the network process of a connection is GoldBull design. The network process is treated as hostile. Tests use a controlled time provider and in-memory channels.

## TC-MONITOR-001 Every message is read back

- Clause: GoldBull design
- Preconditions: A message of each type.
- Input: Written and read.
- Expected: The same type and fields; the same bytes when written again.

## TC-MONITOR-002 Every file operation is read back

- Clause: GoldBull design
- Preconditions: Each file operation.
- Input: Written and read.
- Expected: The same bytes when written again.

## TC-MONITOR-003 A field at its maximum

- Clause: GoldBull design
- Preconditions: Each bounded field and list.
- Input: The field at its maximum, then one more.
- Expected: The first passes both ways; the second is not written.

## TC-MONITOR-004 Secrets are erased

- Clause: GoldBull design
- Preconditions: A message with a password.
- Input: Erased.
- Expected: The bytes are zero.

## TC-MONITOR-005 No user name after login

- Clause: GoldBull design
- Preconditions: The requests of a logged in connection.
- Input: Their fields.
- Expected: None names a user.

## TC-MONITOR-006 Unknown type

- Clause: GoldBull design
- Preconditions: A header.
- Input: A type without a meaning or of the other side.
- Expected: Refused.

## TC-MONITOR-007 Length beyond the maximum

- Clause: GoldBull design
- Preconditions: A header only.
- Input: A body length beyond the type's maximum.
- Expected: Refused without a buffer for the body.

## TC-MONITOR-008 Message cut off

- Clause: GoldBull design
- Preconditions: A channel.
- Input: A header or body that stops early.
- Expected: Refused.

## TC-MONITOR-009 End of the channel

- Clause: GoldBull design
- Preconditions: An empty channel.
- Input: A read.
- Expected: No message and no error.

## TC-MONITOR-010 Bytes left over

- Clause: GoldBull design
- Preconditions: A message of each type.
- Input: One byte more.
- Expected: Refused.

## TC-MONITOR-011 Bytes missing

- Clause: GoldBull design
- Preconditions: A message of each type.
- Input: Its body cut at every place.
- Expected: Refused.

## TC-MONITOR-012 Inner length beyond the message

- Clause: GoldBull design
- Preconditions: A message.
- Input: A length or count larger than what is left.
- Expected: Refused without allocating for it.

## TC-MONITOR-013 Count beyond what is left

- Clause: GoldBull design
- Preconditions: A message with a list.
- Input: A count within the maximum with no items.
- Expected: Refused.

## TC-MONITOR-014 Values without a meaning

- Clause: GoldBull design
- Preconditions: A message.
- Input: A boolean of 2, an unknown choice, bad text, a negative offset, empty data.
- Expected: Refused.

## TC-MONITOR-015 Repeated field

- Clause: GoldBull design
- Preconditions: A report.
- Input: The same field name twice.
- Expected: Refused.

## TC-MONITOR-016 Unpaired surrogate

- Clause: GoldBull design
- Preconditions: A message to write.
- Input: A text with an unpaired surrogate.
- Expected: Not written.

## TC-MONITOR-017 Requests by state

- Clause: GoldBull design
- Preconditions: Each state of a connection.
- Input: Each message type.
- Expected: Taken only where the table lists it; else the connection closes.

## TC-MONITOR-018 Table is complete

- Clause: GoldBull design
- Preconditions: The catalog.
- Input: Every request of the network process.
- Expected: Each has a row.

## TC-MONITOR-019 Login out of order

- Clause: GoldBull design
- Preconditions: A connection not ready for login.
- Input: The monitor records a login.
- Expected: Refused without an exception.

## TC-MONITOR-020 Rate limit

- Clause: GoldBull design
- Preconditions: A controlled clock.
- Input: More than the burst of a kind.
- Expected: A violation; taken again after time passes.

## TC-MONITOR-021 Violation is handled

- Clause: GoldBull design
- Preconditions: A gate with audit and attempt guard.
- Input: A request out of state.
- Expected: Audited as denied, counted against the address, process ended once.

## TC-MONITOR-022 Malformed request

- Clause: GoldBull design
- Preconditions: A gate.
- Input: A message with bytes left.
- Expected: A violation.

## TC-MONITOR-023 Request in order

- Clause: GoldBull design
- Preconditions: A gate.
- Input: A valid request, then the end.
- Expected: Handed on; no violation.

## TC-MONITOR-024 Request pipelined behind a login

- Clause: GoldBull design
- Preconditions: A password being checked.
- Input: A key exchange start or a disconnect, then the login.
- Expected: Logged in during the key exchange; refused after the disconnect; no exception.

## TC-MONITOR-025 Login bound to the verified name

- Clause: GoldBull design
- Preconditions: A request being verified.
- Input: A login for another name, then a new user name.
- Expected: Both refused.

## TC-MONITOR-026 Continuation of a conversation

- Clause: GoldBull design
- Preconditions: No conversation, another method's, then its own.
- Input: A GSS token.
- Expected: Taken only once, when its own conversation waits.

## TC-MONITOR-027 Nothing after the end

- Clause: GoldBull design
- Preconditions: A violation, or a disconnect before the hello.
- Input: Every request.
- Expected: None is taken.

## TC-MONITOR-028 Channel failure

- Clause: GoldBull design
- Preconditions: A channel that throws.
- Input: A read.
- Expected: Audited, counted and the process ended.

## TC-MONITOR-029 Process that cannot be ended

- Clause: GoldBull design
- Preconditions: An ending that throws.
- Input: A violation.
- Expected: Still audited and counted; nothing more handed on.

## TC-MONITOR-030 Secrets of a refused body

- Clause: GoldBull design
- Preconditions: A password with a byte left over.
- Input: Read.
- Expected: The password bytes are zero.
