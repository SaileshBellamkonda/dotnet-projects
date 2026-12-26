# Test cases: operating system accounts, continued

The life of the processes of a login and what the audit trail says of it, which is GoldBull design. The other cases are
in [the first accounts file](accounts-00001.md).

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
