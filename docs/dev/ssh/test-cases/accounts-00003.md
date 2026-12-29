# Test cases: operating system accounts on Windows, continued

SFTP, forwarding, session resume and the web front end of Windows logins, which is GoldBull design. The cases need the
system account and run through the script for the SYSTEM tests, on a disposable CI machine. The other cases are in
[the second accounts file](accounts-00002.md).

## TC-ACCOUNTS-192 SFTP serves the Windows profile folder

- Clause: GoldBull design
- Expected: The profile folder is "/" and the start folder, what is made there is owned by the account, and nothing above it has a name.

## TC-ACCOUNTS-193 SFTP with the rights of the Windows account

- Clause: GoldBull design
- Expected: A file the account may not read is neither read nor changed, and a folder it may not write takes no file.

## TC-ACCOUNTS-194 SFTP path rules on Windows

- Clause: GoldBull design
- Expected: A denied path is denied however its letters are written, and the refusal is recorded.

## TC-ACCOUNTS-195 Sockets of a Windows login

- Clause: RFC 4254 sections 7.1 and 7.2
- Expected: The socket to a target and a listener belong to a process of the account and carry the bytes.

## TC-ACCOUNTS-196 Agent pipe of a Windows login

- Clause: RFC 9987 section 7
- Expected: A program of the login reaches the client's agent, and another account cannot open the pipe.

## TC-ACCOUNTS-197 Held shell of a Windows login

- Clause: GoldBull design
- Expected: The same command processor is attached again with its variables, and no line is lost or repeated.

## TC-ACCOUNTS-198 Windows login through a web front end

- Clause: GoldBull design
- Expected: An account logs in through a front end that runs as another account, and its command runs as the account.

## TC-ACCOUNTS-199 Authority file entry

- Clause: libXau file format
- Expected: The entry is the wildcard family, an empty address, the display number, the protocol and the cookie, each behind its length; what cannot be written gives none.

## TC-ACCOUNTS-200 Authority file entry read by xauth

- Clause: libXau file format
- Expected: `xauth` lists the entry and finds it for the loopback address.

## TC-ACCOUNTS-201 Windows authority file protection

- Clause: GoldBull design
- Expected: The folder and the file admit the account and the system only, inherit nothing, and are removed.

## TC-ACCOUNTS-202 Windows peer of a loopback connection

- Clause: GoldBull design
- Expected: The owner of a connection of this process is its account; a connection that is not there has none.

## TC-ACCOUNTS-203 Display port after its session

- Clause: GoldBull design
- Expected: The port stays bound and closes what connects, and is free once the login ends.

## TC-ACCOUNTS-204 Other listener after it is cancelled

- Clause: GoldBull design
- Expected: Its port is free at once.

## TC-ACCOUNTS-205 Displays of a login

- Clause: GoldBull design
- Expected: The 17th display of a login is refused.

## TC-ACCOUNTS-206 Windows X11 forwarding

- Clause: RFC 4254 section 6.3
- Expected: A program of the login reaches the client's display through its authority file; another account and the system are refused even with the cookie; the port stays the account's until the login ends.

## TC-ACCOUNTS-207 Display port while programs are ended

- Clause: GoldBull design
- Expected: Stopping the forwarding keeps the display port bound and closed; releasing it frees the port.

## TC-ACCOUNTS-208 Held display port after a failed accept

- Clause: GoldBull design
- Expected: The port stays bound and keeps closing what connects.

## TC-ACCOUNTS-209 Peer check that fails

- Clause: GoldBull design
- Expected: The connection is closed and not carried; the next one is taken.
