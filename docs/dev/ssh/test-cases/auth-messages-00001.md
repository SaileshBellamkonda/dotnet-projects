# Test cases: authentication messages

Clause ids are requirements of [the authentication requirements](../spec/authentication.md) (AUT). These cases cover
how the messages and method fields are written and read, without a connection: what a side does with them is in the
method cases. Unless a case says otherwise, the expected bytes are written by the test from the field layouts, "read
back" means the values come out as they went in, and "refused" means a protocol error.

## TC-AUTHMSG-001 Authentication request

- Clause: RFC 4252 section 5
- Preconditions: None.
- Input: A request with a user, a service, a method and method fields of a method the library does not know.
- Expected: Number 50, `string user name`, `string service name`, `string method name`, then the fields unchanged.
  It reads back.

## TC-AUTHMSG-002 Failure

- Clause: RFC 4252 section 5.1; AUT-13 (RFC 4252 section 5.1)
- Preconditions: None.
- Input: A list of two methods with partial success, and an empty list without it.
- Expected: Number 51, `name-list`, `boolean partial success`. Both read back.

## TC-AUTHMSG-003 Success

- Clause: RFC 4252 section 5.1
- Preconditions: None.
- Input: A success.
- Expected: Number 52 without fields. It is accepted when read.

## TC-AUTHMSG-004 Banner

- Clause: RFC 4252 section 5.4
- Preconditions: None.
- Input: A UTF-8 text of two lines with a language tag.
- Expected: Number 53, `string message`, `string language tag`. It reads back.

## TC-AUTHMSG-005 Public key fields

- Clause: AUT-26 (RFC 4252 section 7); AUT-28 (RFC 4252 section 7)
- Preconditions: None.
- Input: A query and a signed request.
- Expected: `boolean FALSE`, algorithm and blob for the query; `boolean TRUE`, algorithm, blob and signature for the
  signed one. Both read back, the query without a signature.

## TC-AUTHMSG-006 Public key accepted

- Clause: AUT-27 (RFC 4252 section 7)
- Preconditions: None.
- Input: The answer to a query.
- Expected: Number 60, `string algorithm name`, `string public key blob`. It reads back.

## TC-AUTHMSG-007 Public key signed data

- Clause: AUT-83 (RFC 4252 sections 7 and 9)
- Preconditions: A session identifier, a user, a service, an algorithm and a key blob.
- Input: The data to sign.
- Expected: `string session identifier`, `byte 50`, `string user`, `string service`, `string "publickey"`,
  `boolean TRUE`, `string algorithm name`, `string public key`.

## TC-AUTHMSG-008 Password fields

- Clause: AUT-30 (RFC 4252 section 8); AUT-31 (RFC 4252 section 8); AUT-36 (RFC 4252 section 8)
- Preconditions: Passwords with characters outside US-ASCII.
- Input: A password request and a change request.
- Expected: `boolean FALSE` and the password; `boolean TRUE`, the old and the new one; all in UTF-8. Both read back.

## TC-AUTHMSG-009 Password change request

- Clause: AUT-34 (RFC 4252 section 8)
- Preconditions: None.
- Input: A prompt with a language tag.
- Expected: Number 60, `string prompt`, `string language tag`. It reads back.

## TC-AUTHMSG-010 Host-based fields

- Clause: AUT-38 (RFC 4252 section 9)
- Preconditions: None.
- Input: A host-based request.
- Expected: `string algorithm`, `string host key`, `string client host name`, `string client user name`,
  `string signature`. It reads back.

## TC-AUTHMSG-011 Host-based signed data

- Clause: AUT-83 (RFC 4252 sections 7 and 9)
- Preconditions: A session identifier, a user, a service and the fields of a request.
- Input: The data to sign.
- Expected: `string session identifier`, `byte 50`, `string user`, `string service`, `string "hostbased"`,
  `string algorithm`, `string host key`, `string client host name`, `string client user name`. No signature.

## TC-AUTHMSG-012 Keyboard-interactive fields

- Clause: AUT-42 (RFC 4256 section 3.1); AUT-43 (RFC 4256 section 3.1)
- Preconditions: None.
- Input: The fields with nothing configured, and with submethods.
- Expected: `string language tag`, `string submethods`; both empty when nothing is configured. Both read back.

## TC-AUTHMSG-013 Information request

- Clause: AUT-47 (RFC 4256 section 3.2); AUT-48 (RFC 4256 sections 3.2 and 3.4)
- Preconditions: None.
- Input: A round of two prompts, and one with no prompts and an empty name and instruction.
- Expected: Number 60, name, instruction, language tag, `uint32` count, then each prompt and its echo flag. Both
  read back.

## TC-AUTHMSG-014 Information response

- Clause: AUT-48 (RFC 4256 sections 3.2 and 3.4); AUT-50 (RFC 4256 section 3.3)
- Preconditions: None.
- Input: Two answers of which one is empty, and no answers.
- Expected: Number 61, `uint32` count, then each answer in UTF-8, in order. Both read back.

## TC-AUTHMSG-015 Truncated and overlong fields

- Clause: AUT-G6 (RFC 4252 sections 5.4 and 8)
- Preconditions: None.
- Input: Each message and each set of method fields cut short at every length, and with a first length that goes
  beyond the data.
- Expected: Refused, without an allocation of the declared size.

## TC-AUTHMSG-016 Counts beyond the data

- Clause: AUT-G7 (RFC 4256 sections 3.2 and 3.4)
- Preconditions: None.
- Input: An information request and a response that declare 2^32 - 1 items in a short message.
- Expected: Refused before anything is allocated for the items.

## TC-AUTHMSG-017 Empty prompt

- Clause: AUT-47 (RFC 4256 section 3.2); AUT-G8 (RFC 4256 section 3.2)
- Preconditions: None.
- Input: An information request with an empty prompt, read and built.
- Expected: Reading it is refused. Building it is an argument error.

## TC-AUTHMSG-018 Text that is not UTF-8

- Clause: RFC 4252 section 5; AUT-31 (RFC 4252 section 8)
- Preconditions: None.
- Input: A request whose user name is not UTF-8, and password fields that are not.
- Expected: The request is read without a user name. The password fields give no password. Neither is refused.

## TC-AUTHMSG-019 Another message number

- Clause: GoldBull design: a message is read only as what its number says
- Preconditions: None.
- Input: Each reader with the message of another number.
- Expected: Refused.

## TC-AUTHMSG-020 Bytes left over

- Clause: GoldBull design: nothing may follow the last field
- Preconditions: None.
- Input: Each message and each set of method fields with one byte added.
- Expected: Refused.

## TC-AUTHMSG-021 Service request and accept

- Clause: TRN-75 (RFC 4253 section 10); TRN-76 (RFC 4253 section 10)
- Preconditions: None.
- Input: A request and an accept for `ssh-userauth`.
- Expected: Number 5 and number 6, each with `string service name`. Both read back.
