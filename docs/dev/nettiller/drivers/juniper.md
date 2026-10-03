# NetTiller — Juniper driver

## Scope

The Juniper package (`src/nettiller/Drivers/Juniper`) has one platform, Junos.

| Platform | Release of the recording | How it was checked |
|---|---|---|
| Junos OS Evolved | 26.2R1.7-EVO, a virtual PTX10001-36MR in a lab | typed over SSH and recorded |
| Junos on other hardware (MX, EX, SRX, QFX) | none | references only |

A statement on this page that is not under a "Scenarios" heading comes from a reference, not from a device.

## References

| URL | What it documents | Source |
|---|---|---|
| <https://supportportal.juniper.net/s/article/SRX-Getting-Started-Login> | a `root` login starts in the shell, and `cli` enters the CLI | vendor documentation |
| <https://supportportal.juniper.net/sfc/servlet.shepherd/document/download/0693c00000LXgNSAA1?operationContext=S1> | `commit and-quit` and `commit confirmed` | vendor documentation (book) |
| <https://www.juniper.net/documentation/en_US/junos12.2/topics/reference/command-summary/commit.html> | the syntax of `commit` | vendor documentation |
| <https://community.juniper.net/HigherLogic/System/DownloadDocumentFile.ashx?DocumentFileKey=7caaf413-8014-4cd0-b8b5-9c08eb2a4347> | a `show version` line of an older release | community post |

## Scenarios: Junos OS Evolved 26.2R1.7-EVO

### Log in and setup

The server asks for the password with keyboard-interactive prompts. The login here is a user that lands in the CLI.

    login as: admin
    Keyboard-interactive authentication prompts from server:
    | Password:
    End of keyboard-interactive prompts from server
    --- JUNOS 26.2R1.7-EVO Linux (none) 5.15.164-10.22.33.18-yocto-standard-juniper-19183-g14666b62b00b #1 SMP PREEMPT Thu May 14 16:03:56 UTC 2026 x86_64 x86_64 x86_64 GNU/Linux
    admin@router1> configure

Typed: `set cli screen-length 0`, `set cli screen-width 511`, `set cli complete-on-space off`

    admin@router1> set cli screen-length 0
    Screen length set to 0

    admin@router1> set cli screen-width 511
    Screen width set to 511

    admin@router1> set cli complete-on-space off
    Disabling complete-on-space

### Show commands

Typed: `show version`

    admin@router1> show version
    Hostname: router1
    Model: ptx10001-36mr
    Junos: 26.2R1.7-EVO
    Yocto: 4.0.28
    Linux Kernel: 5.15.164-10.22.33.18-yocto-standard-juniper-19183-g14666b62b00b
    JUNOS-EVO OS 64-bit [junos-evo-install-ptx-fixed-x86-64-26.2R1.7-EVO]

Typed: `show interfaces terse`

    admin@router1> show interfaces terse
    Interface               Admin Link Proto    Local                 Remote
    et-0/0/0                up    up
    et-0/0/0.16386          up    up   multiservice
    pfh-0/0/0               up    up
    pfh-0/0/0.16383         up    up   inet
    et-0/0/1                up    up
    [...]
    re0:mgmt-0              up    up
    re0:mgmt-0.0            up    up   inet     192.0.2.3/24
    dsc                     up    up
    [...]
    lo0                     up    up
    lo0.0                   up    up   inet
                                       inet6    2001:db8::38-->

Typed: `show interfaces et-0/0/0`

    admin@router1> show interfaces et-0/0/0
    Physical interface: et-0/0/0, Enabled, Physical link is Up
      Interface index: 1217, SNMP ifIndex: 517
      Link-level type: Ethernet, MTU: 1514, LAN-PHY mode, Speed: 400Gbps, BPDU Error: None, Loop Detect PDU Error: None, Ethernet-Switching Error: None, MAC-REWRITE Error: None, Loopback: Disabled, Source filtering: Disabled, Flow control: Enabled, Auto-negotiation: Disabled, Media type: Fiber
      Device flags   : Present Running
      Interface flags: SNMP-Traps
      CoS queues     : 8 supported, 8 maximum usable queues
      Current address: 00:00:5e:00:53:13, Hardware address: 00:00:5e:00:53:13
      Last flapped   : 2026-12-13 18:18:14 UTC (00:08:23 ago)
      Input rate     : 0 bps (0 pps)
      Output rate    : 0 bps (0 pps)
      Active alarms  : None

Typed: `show configuration`

    admin@router1> show configuration
    ## Last commit: 2026-12-13 18:25:58 UTC by admin
    version 26.2R1.7-EVO;
    system {
        host-name router1;
        root-authentication {
            encrypted-password "<redacted>"; ## SECRET-DATA
        }
        login {
            user admin {
                uid 500;
                class superuser;
                authentication {
                    encrypted-password "<redacted>"; ## SECRET-DATA
                }
            }
        }
        syslog {
            file interactive-commands {
                interactive-commands any;
            }
            file messages {
                any notice;
                authorization info;
            }
        }
        services {
            ssh;
        }
    }

Typed: `show log messages | match et-0/0/0 | last 50`. The log lines are left out; the output ends in a pager line
although paging is off.

    admin@router1> show log messages | match et-0/0/0 | last 50
    [...]
    ---(more 100%)---

### Rejected commands

Typed: `show bogus`

    admin@router1> show bogus
                         ^
    syntax error, expecting <command>.

Typed in configuration mode: `set system root-authentication plan-text-password` (misspelled)

    admin@router1# set system root-authentication plan-text-password
                                                   ^
    syntax error.

Typed: `show lldp neighbours`, `show lldp neighbors interface et-0/0/0`

    admin@router1> show lldp neighbours
                              ^
    syntax error, expecting <command>.
    [...]
    admin@router1> show lldp neighbors interface et-0/0/0
    error: the l2cpd-service subsystem is not running

Typed: `show poe interface et-0/0/0`

    admin@router1> show poe interface et-0/0/0
    error: command is not valid on the ptx10001-36mr

### Configuration and save or commit

Typed: `configure`

    admin@router1> configure
    Entering configuration mode

    [edit]

Typed: `commit check`, `commit confirmed 1`, then `commit`. The notice behind `#` follows the report of the trial
commit.

    admin@router1# commit check
    configuration check succeeds

    [edit]
    admin@router1# commit confirmed 1
    commit confirmed will be automatically rolled back in 1 minutes unless confirmed
    commit complete

    # commit confirmed will be rolled back in 1 minute
    [edit]
    admin@router1# commit
    commit complete

Typed: `commit comment "nt-test"`, `commit and-quit`

    admin@router1# commit comment "nt-test"
    commit complete
    [...]
    admin@router1# commit and-quit
    commit complete
    Exiting configuration mode

Typed: `commit ?`

    admin@router1# commit ?
    Possible completions:
      <[Enter]>            Execute this command
      activate             Activate a previously prepared commit
      and-quit             Quit configuration mode if commit succeeds
      at                   Time at which to activate configuration changes
      check                Check correctness of syntax; do not apply changes
      comment              Message to write to commit log
      confirmed            Automatically rollback if not confirmed
      no-peers-synchronize  Don't synchronize commit on remote peers
      peers-synchronize    Synchronize commit on remote peers
      prepare              Prepare for an upcoming commit activation
      |                    Pipe through a command
    [edit]

Typed: `commit confirmed 1 comment "nt"`, `commit comment "nt" and-quit`

    admin@router1# admin@router1# commit confirmed 1 comment "nt"
    commit confirmed will be automatically rolled back in 1 minutes unless confirmed
    commit complete
    [...]
    admin@router1# commit comment "nt" and-quit
    commit complete
    Exiting configuration mode

Typed: `show | compare`

    admin@router1# show | compare
    [edit system login]
    -   message nt-test2;
    +   message nt-test;

Typed: `rollback 0`

    admin@router1# rollback 0
    load complete

A `root-authentication` password is asked twice:

    admin@router1# admin@router1# set system root-authentication plai
    New password:
    Retype new password:

### Questions and errors

Typed: `exit configuration-mode` with uncommitted changes. No question is asked.

    admin@router1# exit configuration-mode
    The configuration has been changed but not committed
    Exiting configuration mode

    admin@router1> configure
    Entering configuration mode
    The configuration has been changed but not committed

Typed: `exit` with uncommitted changes, answered with Enter

    admin@router1# exit
    The configuration has been changed but not committed
    Exit with uncommitted changes? [yes,no] (yes)

    Exiting configuration mode

Typed: `commit confirmed 1 commit` (not valid)

    admin@router1# commit confirmed 1 commit
                                       ^
    syntax error.

Typed: `start shell sh`, `exit`

    admin@router1> start shell sh
    sh-5.1$ exit
    exit

## Not recorded

- A login that lands in a shell (a `root` user), `cli` from that shell, and the context line `{master:0}`.
- A rejected commit, `commit` that fails a check, `commit at`, and `configure private` or `configure exclusive`.
- A trial commit that runs out and is rolled back.
- Telnet, and every other Junos release and hardware family.
