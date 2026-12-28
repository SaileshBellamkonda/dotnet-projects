# Test cases: operating system accounts, continued

The life of the processes of a login and what the audit trail says of it, and from 159 on the logins of Windows accounts
and the name under which login keys are asked for, which is GoldBull design. The Windows cases that need the system
account run through the script for the SYSTEM tests, on a disposable CI machine. The other cases are in
[the first accounts file](accounts-00001.md).

## TC-ACCOUNTS-103 Killed process of an account

- Clause: GoldBull design
- Expected: Its programs are ended and reaped.

## TC-ACCOUNTS-104 Closed connection

- Clause: GoldBull design
- Expected: No process of the connection is left and the PAM session is closed.

## TC-ACCOUNTS-105 Killed PAM helper

- Clause: GoldBull design
- Expected: The connection ends and its processes with it.

## TC-ACCOUNTS-106 Killed network process

- Clause: GoldBull design
- Expected: The connection ends, its processes with it and the PAM session is closed.

## TC-ACCOUNTS-107 Connections of one account

- Clause: GoldBull design
- Expected: A login beyond the limit of the account is refused with its own reason, and the place is given back at the end.

## TC-ACCOUNTS-108 Program of another real user

- Clause: GoldBull design
- Expected: After a killed process of an account, the programs of the account are ended and one that another real user
  runs is left.

## TC-ACCOUNTS-109 Login that is still ending

- Clause: GoldBull design
- Expected: A login counts against the limit of its account until its session is closed.

## TC-ACCOUNTS-110 Time to end of the PAM helper

- Clause: GoldBull design
- Expected: The time the helper is given to end holds the longest ending of the process of the account and the closing of
  the session.

## TC-ACCOUNTS-111 Reason of a refused password

- Clause: GoldBull design
- Expected: The audit event of each refused password says why, and no event holds the password.

## TC-ACCOUNTS-112 Audit of a login

- Clause: GoldBull design
- Expected: The event of a login carries the user id and whether PAM took a password or only checked the account.

## TC-ACCOUNTS-113 Login of a server compiled ahead of time

- Clause: GoldBull design
- Expected: A server compiled ahead of time logs an account in through all its processes and runs `id` as the account.

## TC-ACCOUNTS-114 Long chain of processes

- Clause: GoldBull design
- Expected: After a killed process of an account, a chain of hundreds of processes started by one another is ended.

## TC-ACCOUNTS-115 Owner of what SFTP makes

- Clause: GoldBull design
- Expected: Files and folders made over SFTP belong to the account, and what the account may not read or write is refused.

## TC-ACCOUNTS-116 SFTP path operations

- Clause: GoldBull design
- Expected: Each operation on a path is carried out through the monitor and the process of the account.

## TC-ACCOUNTS-117 SFTP handle operations

- Clause: GoldBull design
- Expected: An open file is read and written in pieces larger than one message, described, resized and locked.

## TC-ACCOUNTS-118 File system provider with accounts

- Clause: GoldBull design
- Expected: A server with accounts and a file system provider for SFTP does not start.

## TC-ACCOUNTS-119 Denied path over SFTP

- Clause: GoldBull design
- Expected: A denied path is denied by every way to it, by the monitor alone, which records the refusal and the operations.

## TC-ACCOUNTS-120 Held path over SFTP

- Clause: GoldBull design
- Expected: The approver of the server is asked once for a held use and a refusal denies it.

## TC-ACCOUNTS-121 Quota of an account

- Clause: GoldBull design
- Expected: The quota is counted and refused in the monitor.

## TC-ACCOUNTS-122 Quota without a ledger

- Clause: GoldBull design
- Expected: A quota the built-in ledger would count stops the start of a server with accounts.

## TC-ACCOUNTS-123 Lock across connections

- Clause: GoldBull design
- Expected: A byte range lock of one connection refuses another and ends with its handle.

## TC-ACCOUNTS-124 SFTP start folder

- Clause: GoldBull design
- Expected: A relative path starts in the home folder and the whole tree is above it.

## TC-ACCOUNTS-125 Missing home over SFTP

- Clause: GoldBull design
- Expected: The start folder is the root.

## TC-ACCOUNTS-126 SFTP switched off

- Clause: GoldBull design
- Expected: An operation of a network process is refused where the server does not serve SFTP.

## TC-ACCOUNTS-127 Folders of an unresolved path

- Clause: GoldBull design
- Expected: A path that cannot be resolved is judged with the folders it backed out of; more than a reply holds is a denial.

## TC-ACCOUNTS-128 Lock of a moving file

- Clause: GoldBull design
- Expected: An account process that names another place for each lock leaves no lock behind.

## TC-ACCOUNTS-129 No following where forwarded

- Clause: GoldBull design
- Expected: An operation that must not follow a last link is carried out by what follows none.

## TC-ACCOUNTS-130 Home folder over SFTP

- Clause: GoldBull design
- Expected: The home directory request is judged and recorded by the monitor.

## TC-ACCOUNTS-131 Forwarded connect

- Clause: RFC 4254 section 7.2
- Expected: The socket to the target belongs to the account and carries both directions.

## TC-ACCOUNTS-132 Forwarded listener

- Clause: RFC 4254 section 7.1
- Expected: The listener belongs to the account and is gone when the forwarding is cancelled.

## TC-ACCOUNTS-133 Privileged port

- Clause: GoldBull design
- Expected: A port below 1024 that the rules allow is refused by the system to the account.

## TC-ACCOUNTS-134 Unscoped connector

- Clause: GoldBull design
- Expected: A connector that would work as the server stops the start.

## TC-ACCOUNTS-135 Agent socket

- Clause: RFC 9987 section 7
- Expected: The socket and its folder belong to the account, another user cannot connect, and they are gone with the session.

## TC-ACCOUNTS-136 X11 display

- Clause: RFC 4254 section 6.3
- Expected: The display listens as the account; a program with the cookie of its authority file reaches the display of the client, one without does not; the file is gone with the session, and the port stays the account's and closed until the login ends.

## TC-ACCOUNTS-137 Endpoint without a grant

- Clause: GoldBull design
- Expected: Agent and X11 forwarding that no policy grants are refused.

## TC-ACCOUNTS-138 Copy over the quota

- Clause: GoldBull design
- Expected: A copy that the quota has no room for is refused before the target changes.

## TC-ACCOUNTS-139 Copy between one file

- Clause: GoldBull design
- Expected: The monitor compares two open files by where their paths lead, asking no rule.

## TC-ACCOUNTS-140 Frames of a forwarded connection

- Clause: GoldBull design
- Expected: More data than the window, credit that was not used and a frame of another kind are violations.

## TC-ACCOUNTS-141 Answer for a display

- Clause: RFC 4254 section 6.3
- Expected: Anything but the loopback address and a display port is refused.

## TC-ACCOUNTS-142 Connection to a display without the cookie

- Clause: RFC 4254 section 6.3
- Expected: It is closed and takes no place; the one connection asked for closes the listener.

## TC-ACCOUNTS-143 Answer for an agent socket

- Clause: RFC 9987 section 6
- Expected: A path that is not that of an agent socket is refused.

## TC-ACCOUNTS-144 Answer for a listener

- Clause: GoldBull design
- Expected: Another address or port than asked is refused.

## TC-ACCOUNTS-145 Answer for an originator

- Clause: GoldBull design
- Expected: What is no address and port is refused.

## TC-ACCOUNTS-146 Agent socket elsewhere than configured

- Clause: GoldBull design
- Expected: The request is refused and the trail records that nothing was listened on.

## TC-ACCOUNTS-147 Silent connections to a display

- Clause: GoldBull design
- Expected: A connection with the cookie is admitted while silent ones fill the checks; the oldest of them is closed.

## TC-ACCOUNTS-148 Program that writes the authority file

- Clause: GoldBull design
- Expected: It is run from a full path only, a system location without a setting.

## TC-ACCOUNTS-149 A held shell is attached again with its state

- Clause: OPS-60 (GoldBull design)
- Preconditions: A server with system accounts and session resume, and a resumable shell of an account.
- Input: The connection is cut while the shell writes, and the client resumes.
- Expected: The same shell answers with what it held, and every line arrives once.

## TC-ACCOUNTS-150 The process of the account ends with the held time

- Clause: OPS-60 (GoldBull design)
- Preconditions: A server with system accounts and session resume, and a resumable shell of an account.
- Input: The connection is cut and the client does not resume.
- Expected: The process of the account runs while the session is held and ends after it.

## TC-ACCOUNTS-152 Password of a domain account

- Clause: GoldBull design
- Preconditions: A server with system accounts on a member of an Active Directory domain that SSSD serves, which is a Samba one in the test.
- Input: The account logs in with its password and runs a command.
- Expected: The command runs as the account, with its domain groups and home.

## TC-ACCOUNTS-153 Wrong password of a domain account

- Clause: GoldBull design
- Preconditions: A server with system accounts on a member of an Active Directory domain that SSSD serves, which is a Samba one in the test.
- Input: The account logs in with a wrong password.
- Expected: The login is refused.

## TC-ACCOUNTS-154 Key of a domain account

- Clause: GoldBull design
- Preconditions: A server with system accounts on a member of an Active Directory domain that SSSD serves, which is a Samba one in the test.
- Input: The account logs in with a key of the file in its home.
- Expected: The command runs as the account, with its domain groups and home.

## TC-ACCOUNTS-155 Kerberos ticket of a domain account

- Clause: GoldBull design
- Preconditions: A server with system accounts on a member of an Active Directory domain that SSSD serves, which is a Samba one in the test. GSS-API authentication is added.
- Input: The account logs in with its ticket.
- Expected: It logs in by `gssapi-with-mic` and runs as the account.

## TC-ACCOUNTS-156 Ticket for another account

- Clause: GoldBull design
- Preconditions: A server with system accounts on a member of an Active Directory domain that SSSD serves, which is a Samba one in the test. GSS-API authentication is added.
- Input: A client asks for one account with the ticket of another.
- Expected: The login is refused.

## TC-ACCOUNTS-157 Disabled domain account

- Clause: GoldBull design
- Preconditions: A server with system accounts on a member of an Active Directory domain that SSSD serves, which is a Samba one in the test.
- Input: A disabled account logs in with its password, then with its key.
- Expected: Both are refused, the key after it passed.

## TC-ACCOUNTS-158 Name in another case

- Clause: GoldBull design
- Preconditions: A server with system accounts on a member of an Active Directory domain that SSSD serves, which is a Samba one in the test.
- Input: The account logs in with its name in another case.
- Expected: It is the account under the name the domain gives it.

## TC-ACCOUNTS-159 Forms of a Windows account name

- Clause: GoldBull design
- Expected: name, .\name, DOMAIN\name and name@domain are taken apart; a text that is none of them, or with a character or end a name cannot have, is no name.

## TC-ACCOUNTS-160 Local Windows account however it is written

- Clause: GoldBull design
- Expected: Every spelling of a local account gives one account, with the name the system writes, its SID and its local groups.

## TC-ACCOUNTS-161 What is not a Windows user account

- Clause: GoldBull design
- Expected: A group, a well-known identity, the computer, an unknown name and a local account written as a principal name are no account.

## TC-ACCOUNTS-162 Windows administrator known by its groups

- Clause: GoldBull design
- Expected: An account of the local administrators is known as one before any logon.

## TC-ACCOUNTS-163 Token of a Windows logon

- Clause: GoldBull design
- Expected: A logon with and without a password gives a token that acts as the account.

## TC-ACCOUNTS-164 Wrong password of a Windows account

- Clause: GoldBull design
- Expected: The logon is refused with the error of the system.

## TC-ACCOUNTS-165 Token of a Windows administrator

- Clause: GoldBull design
- Expected: The administrators group is for denying only, one privilege is left, the integrity is at most medium and a system folder cannot be written.

## TC-ACCOUNTS-166 Identity of a GSSAPI exchange

- Clause: GoldBull design
- Expected: The identity becomes a token of its account, and of no other one.

## TC-ACCOUNTS-167 Flags of a Windows account

- Clause: GoldBull design
- Expected: A disabled, locked or expired account and an expired password are each refused with their reason.

## TC-ACCOUNTS-168 Restricted Windows account logs in

- Clause: GoldBull design
- Expected: By key and by password, a disabled, expired or locked account and one with an expired password are refused before success.

## TC-ACCOUNTS-169 Rule of the Windows administrators

- Clause: GoldBull design
- Expected: An administrator logs in only when the settings name it, by a key or Kerberos.

## TC-ACCOUNTS-170 Named Windows administrator

- Clause: GoldBull design
- Expected: It logs in by a key with a limited token and not by a password; logins of one account are bounded and a place is given back.

## TC-ACCOUNTS-171 Profile folder on a drive

- Clause: GoldBull design
- Expected: Only a path on a drive of the computer is one of a profile folder.

## TC-ACCOUNTS-172 Key file of a Windows profile

- Clause: GoldBull design
- Expected: A file that only its user may change is read, and a missing name is no file.

## TC-ACCOUNTS-173 Reparse point on the way to a key file

- Clause: GoldBull design
- Expected: A junction or a symbolic link is refused.

## TC-ACCOUNTS-174 Key file that others may write

- Clause: GoldBull design
- Expected: A file, folder or profile folder that another identity may write is refused.

## TC-ACCOUNTS-175 Key file of another account

- Clause: GoldBull design
- Expected: A file whose owner is another account is refused.

## TC-ACCOUNTS-176 Keys of a Windows profile

- Clause: GoldBull design
- Expected: They are read with the rights of the account; an account without a profile has none; an unsafe file fails the lookup.

## TC-ACCOUNTS-177 Name in another spelling asks for the account

- Clause: GoldBull design
- Expected: The key files are asked for the name the system gives the account, not for the one the client typed.

## TC-ACCOUNTS-178 Entry of the account under any spelling

- Clause: GoldBull design
- Expected: An expired entry of the library file keeps the key of the text file out, however the name is typed.

## TC-ACCOUNTS-179 Key file under an opportunistic lock

- Clause: GoldBull design
- Expected: The open does not wait for the holder of the lock, and the file is refused.

## TC-ACCOUNTS-180 Reads of one account that hang

- Clause: GoldBull design
- Expected: Further reads of that account wait in its own places, and other accounts are still read.

## TC-ACCOUNTS-181 Passwords of one account that were refused

- Clause: GoldBull design
- Expected: After three refused or running checks within half an hour no further password is handed to the system.

## TC-ACCOUNTS-182 Command of a Windows login

- Clause: GoldBull design
- Expected: The command runs as the account, with its variables and its profile loaded, by a password and by a key that a process of the account read; after the login the profile is unloaded.

## TC-ACCOUNTS-183 Variables of a Windows session

- Clause: GoldBull design
- Expected: A variable of the session is added and none replaces one that names the user or where programs are, or one that loads code into them.

## TC-ACCOUNTS-184 Output, errors and status of a Windows command

- Clause: GoldBull design
- Expected: The output and the error output arrive apart, and the status is that of the program.

## TC-ACCOUNTS-185 Windows shell

- Clause: GoldBull design
- Expected: With and without a pseudo-console, what the client types runs as the account.

## TC-ACCOUNTS-186 What the account may not open

- Clause: GoldBull design
- Expected: A file that only the system may open stays closed to a command of the login.

## TC-ACCOUNTS-187 End of a Windows login

- Clause: GoldBull design
- Expected: Closing the connection, or the death of the process of the account, ends every program of the login and unloads the profile.

## TC-ACCOUNTS-188 Logins of one Windows account

- Clause: GoldBull design
- Expected: A login over the limit of the account is refused, and admitted again once the processes of the earlier one are gone.

## TC-ACCOUNTS-189 Audit of a Windows login

- Clause: GoldBull design
- Expected: The trail names the security identifier of the account and whether the system took a password.

## TC-ACCOUNTS-190 Windows server compiled ahead of time

- Clause: GoldBull design
- Expected: A command of a login runs as the account through every process of a server compiled ahead of time.

## TC-ACCOUNTS-191 Windows profile that cannot be loaded

- Clause: GoldBull design
- Expected: The session is refused and the server logs that the profile is why.
