# Test cases: public key subsystem with operating system accounts

The subsystem of RFC 4819 and RFC 7076 on a server with operating system accounts. Which process does what is GoldBull
design: the network process reads the requests, the server's process applies the gates to its own login record, and a
process of the account writes the two key files of [key formats](../key-formats.md). The rest of the subsystem is in
[its own cases](publickey-subsystem-00001.md).

## TC-PKACCOUNTS-001 A new library file is the account's, for its owner only

- Clause: GoldBull design
- Expected: The folder has mode 0700 and the file mode 0600, both owned by the account.

## TC-PKACCOUNTS-002 Linked folder

- Clause: GoldBull design
- Expected: With a folder of a key file a symbolic link, adding and removing are refused and nothing outside the home
  folder changes.

## TC-PKACCOUNTS-003 Linked file

- Clause: GoldBull design
- Expected: A key file or lock file that is a symbolic link is refused and what it names stays as it was.

## TC-PKACCOUNTS-004 Concurrent writers

- Clause: GoldBull design
- Expected: Keys added at once by several processes are all in the library file afterwards.

## TC-PKACCOUNTS-005 Failure part-way

- Clause: GoldBull design
- Expected: A change that cannot be finished leaves the old content of the file and no temporary file, and a removal that
  got to the text file only leaves the library entry.

## TC-PKACCOUNTS-006 Name without an account

- Clause: GoldBull design
- Expected: Adding and removing are refused and nothing is written.

## TC-PKACCOUNTS-007 Removal takes a key out of both files

- Clause: GoldBull design
- Expected: The library entry and every line of the text file that holds the key are gone; other bytes of the text file
  stay.

## TC-PKACCOUNTS-008 A key that a line holds back

- Clause: GoldBull design
- Expected: A key with a rejected or expired line in the text file and no entry in the library file is not added.

## TC-PKACCOUNTS-009 Each key is listed once

- Clause: RFC 4819 section 4.3
- Expected: A key in both files, or twice in the text file, is listed once, with the attributes of the library entry.

## TC-PKACCOUNTS-010 Changes through the subsystem are made as the account

- Clause: GoldBull design
- Expected: Adding through the subsystem writes the library file as the account, removing takes the key from both files,
  and each change is in the audit trail of the server.

## TC-PKACCOUNTS-011 Restricted key

- Clause: GoldBull design
- Expected: A login with a key that carries a restriction is refused the subsystem.

## TC-PKACCOUNTS-012 Request without an allowed subsystem

- Clause: GoldBull design
- Expected: The server's process refuses a subsystem request of a connection whose subsystem it did not allow.

## TC-PKACCOUNTS-013 Time-limited key

- Clause: GoldBull design
- Expected: A login with a key that expires is refused the subsystem, in process and with accounts.

## TC-PKACCOUNTS-014 An entry that is not in force

- Clause: GoldBull design
- Expected: A key whose only library entries have expired or cannot be enforced is not added.

## TC-PKACCOUNTS-015 A file that appears during a removal

- Clause: GoldBull design
- Expected: A removal writes only a file it locked.

## TC-PKACCOUNTS-016 Certificate with an end of validity

- Clause: GoldBull design
- Expected: A login with a certificate that ends is refused the subsystem although the certificate permits everything.
  A certificate with no end is not.

## TC-PKACCOUNTS-017 X.509 certificate with an end of validity

- Clause: GoldBull design; RFC 5280 section 4.1.2.5
- Expected: The login is marked as time-limited unless the certificate ends in the year 9999.

## TC-PKACCOUNTS-018 Changes of the keys of a Windows account

- Clause: RFC 4819 sections 4.1 and 4.2
- Expected: An added key is in a file that the account and the system alone may reach and logs in, and a removed one no longer does.

## TC-PKACCOUNTS-019 Refused replacement on Windows

- Clause: GoldBull design
- Expected: A read-only file and a file the account does not own stay as they are, and no file is left beside them.

## TC-PKACCOUNTS-020 Windows key folder of others

- Clause: GoldBull design
- Expected: A folder the account may not write and a folder that is a link take no file.
