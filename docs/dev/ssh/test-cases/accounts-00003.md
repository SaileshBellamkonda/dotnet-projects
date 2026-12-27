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
