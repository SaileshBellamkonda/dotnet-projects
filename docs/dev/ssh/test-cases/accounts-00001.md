# Test cases: operating system accounts

Logins of operating system accounts and the reading of their login keys, which is GoldBull design. The cases that need
root run in a container, through the script for the root tests.

## TC-ACCOUNTS-001 Server with accounts is separated

- Clause: GoldBull design
- Expected: A server with operating system accounts is separated, whatever its settings say.

## TC-ACCOUNTS-002 Settings of a named server

- Clause: GoldBull design
- Expected: The settings given to the verb are the ones of that server.

## TC-ACCOUNTS-003 Malformed name

- Clause: GoldBull design
- Expected: A name that no account can have is refused without asking the system.

## TC-ACCOUNTS-004 Over-long name

- Clause: GoldBull design
- Expected: A name longer than a login name can be is refused.

## TC-ACCOUNTS-005 Resolved account

- Clause: GoldBull design
- Expected: An account resolves with its ids, home, shell and groups, the primary one first.

## TC-ACCOUNTS-006 Groups of an account

- Clause: GoldBull design
- Expected: The account of this process resolves with the groups the system gives it.

## TC-ACCOUNTS-007 Unknown name

- Clause: GoldBull design
- Expected: A name without an account is no account.

## TC-ACCOUNTS-008 Account with user id 0

- Clause: GoldBull design
- Expected: An account with user id 0 logs in only when it is named, and by a key or Kerberos.

## TC-ACCOUNTS-009 Unprivileged account

- Clause: GoldBull design
- Expected: An unprivileged account is not held to the rule of user id 0.

## TC-ACCOUNTS-010 Provider registration

- Clause: GoldBull design
- Expected: The verb registers the provider of the system.

## TC-ACCOUNTS-011 Answer of a key reader

- Clause: GoldBull design
- Expected: An answer keeps the expiry and the options of a key.

## TC-ACCOUNTS-012 Unacceptable key in an answer

- Clause: GoldBull design
- Expected: An answer with a key type the server does not take, or a key over the size, is refused.

## TC-ACCOUNTS-013 Malformed answer

- Clause: GoldBull design
- Expected: An answer that claims more than it may, or is cut short, is refused.

## TC-ACCOUNTS-014 Role of a helper process

- Clause: GoldBull design
- Expected: A helper process is told its role on the command line, which has to name one.

## TC-ACCOUNTS-020 Both key files

- Clause: GoldBull design
- Expected: The keys of both files are returned, the entry of the library's file alone for a key in both.

## TC-ACCOUNTS-021 No key files

- Clause: GoldBull design
- Expected: An account without key files has no keys, and that is no refusal.

## TC-ACCOUNTS-022 Unknown account

- Clause: GoldBull design
- Expected: A name without an account and a malformed name have no keys.

## TC-ACCOUNTS-023 Named account with user id 0

- Clause: GoldBull design
- Expected: The keys of an account with user id 0 are read only when the settings name it.

## TC-ACCOUNTS-024 File only root reads

- Clause: GoldBull design
- Expected: The reader runs as the account: a file only root can read gives no keys.

## TC-ACCOUNTS-025 Supplementary group

- Clause: GoldBull design
- Expected: The reader has the supplementary groups of the account.

## TC-ACCOUNTS-026 Link to another user's file

- Clause: GoldBull design
- Expected: A key file that is a symbolic link to the file of another user gives no keys.

## TC-ACCOUNTS-027 Linked folder

- Clause: GoldBull design
- Expected: A symbolic link among the folders below the home gives no keys.

## TC-ACCOUNTS-028 Linked home

- Clause: GoldBull design
- Expected: A home that is a link is resolved: to a folder of the user it is read, to one of another user it is refused.

## TC-ACCOUNTS-029 Hard link to another user's file

- Clause: GoldBull design
- Expected: A key file that is a hard link to the file of another user gives no keys.

## TC-ACCOUNTS-030 Named pipe

- Clause: GoldBull design
- Expected: A named pipe in the place of a key file gives no keys and does not hold the reader.

## TC-ACCOUNTS-031 Folder in place of a file

- Clause: GoldBull design
- Expected: A folder in the place of a key file gives no keys.

## TC-ACCOUNTS-032 Owner

- Clause: GoldBull design
- Expected: A home, folder or file owned by another user gives no keys; one owned by root is taken.

## TC-ACCOUNTS-033 Writable by others

- Clause: GoldBull design
- Expected: A home, folder or file that its group or others can write gives no keys.

## TC-ACCOUNTS-034 One refused file

- Clause: GoldBull design
- Expected: A key file that cannot be used gives no keys of either file.

## TC-ACCOUNTS-035 Over-large file

- Clause: GoldBull design
- Expected: A key file over the size limit gives no keys.

## TC-ACCOUNTS-036 Swapped file

- Clause: GoldBull design
- Expected: While a key file is swapped with links to the file of another user, no lookup returns a key of that user.

## TC-ACCOUNTS-037 Swapped folder

- Clause: GoldBull design
- Expected: While the key folder is swapped with a link to that of another user, no lookup returns a key of that user.

## TC-ACCOUNTS-038 Slow reader

- Clause: GoldBull design
- Expected: A lookup that takes longer than the limit is refused and recorded.

## TC-ACCOUNTS-039 Reader without an answer

- Clause: GoldBull design
- Expected: A reader that ends without an answer refuses the lookup.

## TC-ACCOUNTS-040 More lookups than readers

- Clause: GoldBull design
- Expected: Lookups beyond the number of readers wait and then answer.

## TC-ACCOUNTS-041 Reader that does not end

- Clause: GoldBull design
- Expected: A reader that does not end holds up neither its lookup nor the readers of others.

## TC-ACCOUNTS-042 Readers of one account

- Clause: GoldBull design
- Expected: One account has no more readers than its limit, counted until they are gone.

## TC-ACCOUNTS-043 Name without an account

- Clause: GoldBull design
- Expected: A name without an account is read as the service account below `/`, which is asked for once, and gets no key and no refusal.

## TC-ACCOUNTS-044 Name service that does not answer

- Clause: GoldBull design
- Expected: A name service that does not answer holds a bounded number of calls, each until it returns.

## TC-ACCOUNTS-045 Service account at start

- Clause: GoldBull design
- Expected: A start says when the service account does not exist or is privileged.

## TC-ACCOUNTS-046 Services of the application in a reader

- Clause: GoldBull design
- Expected: The services of the application are made in a reader after it took the account.

## TC-ACCOUNTS-050 Password at the helper

- Clause: GoldBull design
- Expected: The right password of an account is taken and a wrong one is not.

## TC-ACCOUNTS-051 Password that cannot log in

- Clause: GoldBull design
- Expected: A name without an account, a locked or empty password and the password of an account with user id 0 are not taken.

## TC-ACCOUNTS-052 Session of an admitted account

- Clause: GoldBull design
- Expected: The session of an admitted account is open until the login of the connection is disposed of.

## TC-ACCOUNTS-053 Another user at the end of PAM

- Clause: GoldBull design
- Expected: PAM ending with another user id than the account refuses.

## TC-ACCOUNTS-054 No service file

- Clause: GoldBull design
- Expected: Without the PAM service file of the server nothing passes, since the library would take another service.

## TC-ACCOUNTS-055 Privileges of the helper

- Clause: GoldBull design
- Expected: The PAM helper may gain privileges; a key reader may not.

## TC-ACCOUNTS-060 Password login

- Clause: GoldBull design
- Expected: A password login carries the account, and its session ends with the connection.

## TC-ACCOUNTS-061 Locked password with a key

- Clause: GoldBull design
- Expected: A locked password stops the password and not a key.

## TC-ACCOUNTS-062 Expired, by a key

- Clause: GoldBull design
- Expected: An expired password or account refuses a key login, with the reason in the audit trail.

## TC-ACCOUNTS-063 Expired, by the password

- Clause: GoldBull design
- Expected: An expired password or account refuses the right password.

## TC-ACCOUNTS-064 File that stops logins

- Clause: GoldBull design
- Expected: `/etc/nologin` refuses logins when the service file names its module.

## TC-ACCOUNTS-065 Shell that lets nobody in

- Clause: GoldBull design
- Expected: An account with such a shell logs in, for SFTP and forwarding.

## TC-ACCOUNTS-066 Named account with user id 0, over the wire

- Clause: GoldBull design
- Expected: It logs in by a key and not by its password.

## TC-ACCOUNTS-067 Failing account checks

- Clause: GoldBull design
- Expected: A login whose account checks fail is refused.

## TC-ACCOUNTS-056 Slow close of a session

- Clause: GoldBull design
- Expected: Disposing of a login returns when the session is closed, however slow its modules are.

## TC-ACCOUNTS-057 Login given up while the session opens

- Clause: GoldBull design
- Expected: The session is closed, and disposing of the login returns after that.

## TC-ACCOUNTS-058 Server killed

- Clause: GoldBull design
- Expected: The session of a connection is closed when the server is killed.

## TC-ACCOUNTS-059 Helper after a wrong password

- Clause: GoldBull design
- Expected: A helper that a password did not get through with is ended.

## TC-ACCOUNTS-068 Time of a refused password

- Clause: GoldBull design
- Expected: Whatever refuses a password, the refusal comes no sooner than the minimum time.

## TC-ACCOUNTS-069 Time of a partial success

- Clause: GoldBull design
- Expected: A partial success comes no sooner than the minimum time, and an account that is refused gets none.

## TC-ACCOUNTS-070 Time of a refused keyboard-interactive login

- Clause: GoldBull design
- Expected: It comes no sooner than the minimum time.

## TC-ACCOUNTS-071 Server stop

- Clause: GoldBull design
- Expected: A server that stops returns when the sessions of its connections are closed.

## TC-ACCOUNTS-072 Password checks at once

- Clause: GoldBull design
- Expected: Only so many passwords are checked at once; a place is held while a check runs and no longer.

## TC-ACCOUNTS-073 Setting of the minimum time

- Clause: GoldBull design
- Expected: The minimum time of a refusal can be raised and not lowered.

## TC-ACCOUNTS-074 Check that waits

- Clause: GoldBull design
- Expected: What a password check waits for before it runs does not take up the time of its refusal.

## TC-ACCOUNTS-075 Share of one address

- Clause: GoldBull design
- Expected: One client address holds no more than its share of the password checks, and others pass it while it waits.

## TC-ACCOUNTS-076 Order of the waiting

- Clause: GoldBull design
- Expected: Who waits for a password check is served in the order of arrival.

## TC-ACCOUNTS-080 Identity of the process of an account

- Clause: GoldBull design
- Expected: A command has the user id, group id, groups and file mode mask of the account, and no capability.

## TC-ACCOUNTS-081 Process of an account is not dumpable

- Clause: GoldBull design
- Expected: The process that runs the programs of an account has every user id of the account, and its files under /proc are root's (prctl(2)).

## TC-ACCOUNTS-082 Command in the account's shell

- Clause: GoldBull design
- Expected: A command is run by the account's shell, its output and error output arrive apart and its exit status is told.

## TC-ACCOUNTS-083 Shell on a pseudo-terminal

- Clause: GoldBull design
- Expected: A shell runs on a terminal of the account, reads what the client types and ends with its status.

## TC-ACCOUNTS-084 Command on a pseudo-terminal

- Clause: GoldBull design
- Expected: A command with a pseudo-terminal runs on a terminal the account owns.

## TC-ACCOUNTS-085 Much data both ways

- Clause: GoldBull design
- Expected: More data than the parts allow on their way arrives whole in both directions.

## TC-ACCOUNTS-086 Signal to a program

- Clause: GoldBull design
- Expected: A signal of the client ends the program, and its name is told.

## TC-ACCOUNTS-087 Two accounts at once

- Clause: GoldBull design
- Expected: Each session runs as its own account.

## TC-ACCOUNTS-088 Account without a home

- Clause: GoldBull design
- Expected: A program starts in the root folder.

## TC-ACCOUNTS-089 Account whose shell refuses logins

- Clause: GoldBull design
- Expected: Neither a command nor a shell runs anything.

## TC-ACCOUNTS-090 Lost process of an account

- Clause: GoldBull design
- Expected: The connection ends.

## TC-ACCOUNTS-091 Work that would run as the server

- Clause: GoldBull design
- Expected: A server with accounts does not start with a registration that does not work through the session of the user.

## TC-ACCOUNTS-092 Environment of a program

- Clause: GoldBull design
- Expected: It holds the account's HOME, USER, LOGNAME and SHELL and a fixed PATH, the variables of the login and of the session, and nothing of the server's environment.

## TC-ACCOUNTS-093 Variables a client cannot set

- Clause: GoldBull design
- Expected: A client replaces none of the identity variables, and a variable that changes what a program loads does not arrive.

## TC-ACCOUNTS-094 Command set by a key

- Clause: GoldBull design
- Expected: The command of the key runs, as the account, with the client's in SSH_ORIGINAL_COMMAND.

## TC-ACCOUNTS-095 Session of an account in another process

- Clause: GoldBull design
- Expected: The terminal handler starts nothing for an account in a process that is not that of the account.

## TC-ACCOUNTS-096 Separation turned off

- Clause: GoldBull design
- Expected: A server with accounts whose separation a later setting turns off does not start.

## TC-ACCOUNTS-097 Stopped process of an account

- Clause: GoldBull design
- Expected: The server's writes end, the connection ends and none of its processes is left.

## TC-ACCOUNTS-098 Helper with a side that takes no more

- Clause: GoldBull design
- Expected: The copying between the server and the process of the account ends.

## TC-ACCOUNTS-099 Channel that takes no more

- Clause: GoldBull design
- Expected: A write ends after a bounded time with an error, and the channel is closed.

## TC-ACCOUNTS-100 Variables that control a shell

- Clause: GoldBull design
- Expected: A session sets none of the variables a shell or the loader acts on before the program's own code.

## TC-ACCOUNTS-101 File mode mask of a session

- Clause: GoldBull design
- Expected: A session starts with the mask 022, whatever the server runs with; a module of PAM may change it.

## TC-ACCOUNTS-102 Registration in the network process

- Clause: GoldBull design
- Expected: A server with accounts does not start when its network process registers something that does not work through the session of the user.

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
