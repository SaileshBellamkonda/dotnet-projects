# Test cases: SFTP extensions

Clause ids are requirements and gaps of [the SFTP requirements](../spec/sftp.md) and the other digest pages; "GoldBull design" marks behaviour of our own. SFTP is experimental and built from expired drafts. Tests run over in-memory channels with a filesystem double or a temporary directory.

## TC-SFTPEXT-001 Unsupported extension

- Clause: SFT-8 (F02 section 8)
- Preconditions: A server without `copy-data`.
- Input: `copy-data`.
- Expected: Status OP_UNSUPPORTED.

## TC-SFTPEXT-002 Client checks support first

- Clause: SFT-3 (F02 section 4, F13 section 5.2); GoldBull design
- Preconditions: A server that lists no extension.
- Input: The caller asks for a server side copy.
- Expected: The call reports unsupported and sends no request.

## TC-SFTPEXT-003 Malformed extension request

- Clause: SFT-G15 (F02 section 3)
- Preconditions: Version 6 with the extensions enabled and a writable root.
- Input: `check-file-handle` that ends after the handle.
- Expected: Status BAD_MESSAGE.

## TC-SFTPEXT-004 Vendor id

- Clause: SFT-59 (EXT section 2)
- Preconditions: Version 6 with the extensions enabled and a writable root.
- Input: A `vendor-id` request.
- Expected: Status OK.

## TC-SFTPEXT-005 Vendor id in VERSION

- Clause: SFT-78 (EXT section 2)
- Preconditions: Version 6 with the extensions enabled and a writable root.
- Input: INIT.
- Expected: VERSION carries vendor, product, version and build.

## TC-SFTPEXT-006 First supported hash

- Clause: SFT-42 (EXT section 3); SFT-G10 (EXT section 3)
- Preconditions: Version 6 with the extensions enabled and a writable root.
- Input: The list `md5,sha256,sha512`.
- Expected: The reply names `sha256`.

## TC-SFTPEXT-007 No supported hash

- Clause: SFT-42 (EXT section 3); SFT-G10 (EXT section 3); GoldBull design
- Preconditions: Version 6 with the extensions enabled and a writable root.
- Input: The list `md5,sha1,crc32`.
- Expected: Status FAILURE.

## TC-SFTPEXT-008 Block size floor

- Clause: SFT-43 (EXT section 3); GoldBull design
- Preconditions: Version 6 with the extensions enabled and a writable root.
- Input: A block size of 255.
- Expected: Status FAILURE.

## TC-SFTPEXT-009 Block hashes

- Clause: SFT-57 (EXT section 3)
- Preconditions: A file of 600 bytes.
- Input: `check-file-handle` with block size 256.
- Expected: Three hashes, the last over 88 bytes.

## TC-SFTPEXT-010 Whole range hash

- Clause: SFT-57 (EXT section 3)
- Preconditions: A file of 600 bytes.
- Input: Start 100, length 0, block size 0.
- Expected: One hash over the last 500 bytes.

## TC-SFTPEXT-011 Handle from OPENDIR

- Clause: SFT-56 (EXT section 3)
- Preconditions: A directory handle.
- Input: `check-file-handle`.
- Expected: Status INVALID_HANDLE.

## TC-SFTPEXT-012 Handle without read access

- Clause: SFT-56 (EXT section 3)
- Preconditions: A handle opened for writing only.
- Input: `check-file-handle`.
- Expected: Status PERMISSION_DENIED.

## TC-SFTPEXT-013 Check a directory by name

- Clause: SFT-58 (EXT section 3)
- Preconditions: A directory.
- Input: `check-file-name`.
- Expected: Status FILE_IS_A_DIRECTORY.

## TC-SFTPEXT-014 Check by name outside the root

- Clause: SFT-10 (F02 sections 6.2 and 9, F13 section 13); GoldBull design
- Preconditions: Version 6 with the extensions enabled and a writable root.
- Input: `check-file-name` with `../secret`.
- Expected: Status PERMISSION_DENIED.

## TC-SFTPEXT-015 Space available

- Clause: SFT-60 (EXT section 4)
- Preconditions: Version 6 with the extensions enabled and a writable root.
- Input: `space-available` for the root.
- Expected: Four counts and the unit; an unknown value is 0.

## TC-SFTPEXT-016 Home of the current user

- Clause: SFT-61 (EXT section 5)
- Preconditions: Version 6 with the extensions enabled and a writable root.
- Input: `home-directory` with the empty name.
- Expected: A NAME with the user's home.

## TC-SFTPEXT-017 Home of another user

- Clause: SFT-45 (EXT section 9)
- Preconditions: Version 6 with the extensions enabled and a writable root. No policy grants it.
- Input: `home-directory` for another name.
- Expected: Status PERMISSION_DENIED.

## TC-SFTPEXT-018 Home of an unknown user

- Clause: SFT-45 (EXT section 9); GoldBull design
- Preconditions: Version 6 with the extensions enabled and a writable root.
- Input: `home-directory` for a name that does not exist.
- Expected: Status PERMISSION_DENIED, the same as for an existing other user.

## TC-SFTPEXT-019 Copy file

- Clause: SFT-75 (EXT section 6)
- Preconditions: A file `a`.
- Input: `copy-file` to `b`.
- Expected: Status OK and `b` equals `a`.

## TC-SFTPEXT-020 Copy onto existing

- Clause: SFT-75 (EXT section 6); GoldBull design
- Preconditions: Files `a` and `b`.
- Input: `copy-file` without overwrite.
- Expected: Status FILE_ALREADY_EXISTS and `b` is unchanged.

## TC-SFTPEXT-021 Copy outside the root

- Clause: SFT-10 (F02 sections 6.2 and 9, F13 section 13); GoldBull design
- Preconditions: Version 6 with the extensions enabled and a writable root.
- Input: `copy-file` to `../x`.
- Expected: Status PERMISSION_DENIED.

## TC-SFTPEXT-022 Copy data

- Clause: SFT-76 (EXT section 7)
- Preconditions: Two handles.
- Input: `copy-data` of 100 bytes.
- Expected: Status OK and the bytes are at the write offset.

## TC-SFTPEXT-023 Copy data to the end

- Clause: SFT-76 (EXT section 7)
- Preconditions: A file of 600 bytes.
- Input: A length of 0 from offset 100.
- Expected: 500 bytes are copied.

## TC-SFTPEXT-024 Overlapping copy

- Clause: SFT-44 (EXT section 7)
- Preconditions: One handle.
- Input: Overlapping read and write ranges.
- Expected: Status INVALID_PARAMETER and the file is unchanged.

## TC-SFTPEXT-025 Copy data over quota

- Clause: SFT-44 (EXT section 7); SFT-69 (GoldBull design)
- Preconditions: Version 6 and a byte quota 10 bytes away.
- Input: `copy-data` of 100 bytes.
- Expected: Status QUOTA_EXCEEDED and nothing is written.

## TC-SFTPEXT-026 Make temp folder

- Clause: SFT-79 (EXT section 8)
- Preconditions: Version 6 with the extensions enabled and a writable root.
- Input: `make-temp-folder` twice.
- Expected: Two different folders inside the root.

## TC-SFTPEXT-027 Temp folder stays by default

- Clause: SFT-62 (EXT section 8); GoldBull design
- Preconditions: Default settings and a temp folder.
- Input: The connection closes.
- Expected: The folder still exists.

## TC-SFTPEXT-028 Temp folder removed when configured

- Clause: SFT-62 (EXT section 8); GoldBull design
- Preconditions: Removal is enabled.
- Input: The connection closes.
- Expected: The folder and its contents are gone.

## TC-SFTPEXT-029 Consumer extension

- Clause: SFT-8 (F02 section 8); GoldBull design
- Preconditions: A consumer adds `ping@example.com` with its codec.
- Input: The request.
- Expected: Its reply arrives.

## TC-SFTPEXT-030 Name without a domain

- Clause: SFT-82 (F02 section 8, F13 section 4.2); GoldBull design
- Preconditions: A server builder.
- Input: A consumer adds an extension named `ping`.
- Expected: The host does not start.

## TC-SFTPEXT-031 Removed extension

- Clause: SFT-8 (F02 section 8); GoldBull design
- Preconditions: `copy-data` removed with its verb.
- Input: `copy-data`.
- Expected: Status OP_UNSUPPORTED and VERSION does not list it.

## TC-SFTPEXT-032 Home directory extension off

- Clause: SFT-45 (EXT section 9); EXT section 9
- Preconditions: The extension is removed.
- Input: `home-directory`.
- Expected: Status OP_UNSUPPORTED.
