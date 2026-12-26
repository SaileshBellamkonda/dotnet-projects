# Test cases: operating system accounts

Logins of operating system accounts and the reading of their login keys, which is GoldBull design. The cases that need
root run in a container, through the script for the root tests.

## TC-ACCOUNTS-001 Server that cannot yet run work as the user

- Clause: GoldBull design
- Expected: A server with operating system accounts does not start while it would run work as itself.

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
