# NetTiller — MikroTik driver

## Scope

The MikroTik package (`src/nettiller/Drivers/MikroTik`) has one platform, RouterOS.

| Platform | Release of the recording | How it was checked |
|---|---|---|
| RouterOS 7 | 7.24.8 (long-term), a Cloud Hosted Router virtual machine | typed over SSH and recorded |
| RouterOS 6 and hardware routers | none | references only |

The driver was also built against captures of RouterOS 7.23.8; those are kept with the test kit and are described in the
[driver catalogue](../../../guide/nettiller/07a-driver-catalogue.md). This page shows the 7.24.8 recording only.

## References

| URL | What it documents | Source |
|---|---|---|
| <https://manual.mikrotik.com/docs/getting-started/installation-and-upgrade/install/chr-installation> | installing the virtual router used for the recording | vendor documentation |
| <https://manual.mikrotik.com/docs/getting-started/routeros-licensing/chr/chr-licensing> | the licence levels of that router | vendor documentation |

## Scenarios: RouterOS 7.24.8

### Log in and setup

A first login asks to change the password and offers to skip with Ctrl-C; the recording skips it once and changes
it later.

    login as: admin
    [...]
      MMM      MMM       KKK                          TTTTTTTTTTT      KKK
      MMMM    MMMM       KKK                          TTTTTTTTTTT      KKK
      MMM MMMM MMM  III  KKK  KKK  RRRRRR     OOOOOO      TTT     III  KKK  KKK
      MMM  MM  MMM  III  KKKKK     RRR  RRR  OOO  OOO     TTT     III  KKKKK
      MMM      MMM  III  KKK KKK   RRRRRR    OOO  OOO     TTT     III  KKK KKK
      MMM      MMM  III  KKK  KKK  RRR  RRR   OOOOOO      TTT     III  KKK  KKK

      MikroTik RouterOS 7.24.8 (c) 1999-2026       https://www.mikrotik.com/
    [...]
    Press F1 for help
    [...]
    Change your password (Ctrl-C to skip)
    new password>

A changed password:

    Change your password (Ctrl-C to skip)
    new password> *********
    repeat new password> *********
    [...]
    Password changed

### Show commands

Typed: `/system resource print without-paging`

    [admin@router1] > /system resource print without-paging[admin@router1] > /system resource print without-paging
                       uptime: 3m16s
                      version: 7.24.8 (long-term)
                   build-time: 2026-12-07 11:13:53
              minimum-version: 7.1
                  free-memory: 3716.5MiB
                 total-memory: 4096.0MiB
                          cpu: Intel(R)
                    cpu-count: 8
                cpu-frequency: 2261MHz
                     cpu-load: 0%
               free-hdd-space: 69.1MiB
              total-hdd-space: 89.2MiB
      write-sect-since-reboot: 1256
             write-sect-total: 1256
            architecture-name: x86_64
                   board-name: CHR Microsoft Corporation Virtual Machine
                     platform: MikroTik

Typed: `/system identity print`

    [admin@router1] > /system identity print[admin@router1] > /system identity print
      name: router1

Typed: `/interface print terse without-paging where name=ether1`, `/interface print without-paging where name=ether1`

    [admin@router1] > /interface print terse without-paging where name=ether1[admin@router1] > /interface print terse without-paging where name=ether1
    0 R name=ether1 default-name=ether1 type=ether mtu=1500 actual-mtu=1500 vrf=main mac-address=00:00:5e:00:53:23 last-link-up-time=2026-12-13 18:50:14 link-downs=0

    [admin@router1] > /interface print without-paging where name=ether1[admin@router1] > /interface print without-paging where name=ether1
    Flags: R - RUNNING
    Columns: NAME, TYPE, ACTUAL-MTU, MAC-ADDRESS
    #   NAME    TYPE   ACTUAL-MTU  MAC-ADDRESS
    0 R ether1  ether        1500  00:00:5e:00:53:23

Typed: the same commands for a name that does not exist. The output is empty.

    [admin@router1] > /interface print terse without-paging where name=nosuch[admin@router1] > /interface print terse without-paging where name=nosuch

Typed: `/export`

    [admin@router1] > /expexport
    # 2026-12-13 18:53:47 by RouterOS 7.24.8
    # system id = <redacted>
    #
    /interface ethernet
    set [ find default-name=ether1 ] disable-running-check=no
    /ip dhcp-client
    add interface=ether1 name=client1

Typed: `/system license print`

    [admin@router1] > /system license print[admin@router1] > /system license print
      system-id: <redacted>
          level: free

Typed: `/ip route print detail`

    [admin@router1] > /ip route print detail[admin@router1] > /ip route print detail
    Flags: D - DYNAMIC; A - ACTIVE; c - CONNECT, d - DHCP
    DAd dst-address=0.0.0.0/0 routing-table=main gateway=192.0.2.62
        immediate-gw=192.0.2.62%ether1 distance=1 scope=30 target-scope=10
        vrf-interface=ether1

    DAc dst-address=192.0.2.61/20 routing-table=main gateway=ether1
        immediate-gw=ether1 distance=0 scope=10 target-scope=5
        local-address=192.0.2.60%ether1

### Rejected commands

Typed: `/bogus`, `/interface print bogus`

    [admin@router1] > /bogus
    bad command name bogus (line 1 column 2)
    [admin@router1] > /interface print bogus[admin@router1] > /interface print bogus
    bad parameter bogus (line 1 column 23)

Typed: `/interface disable nosuchinterface`

    [admin@router1] > /interface disable nosuchinterface[admin@router1] > /interface disable nosuchinterface
    no such item

Typed: `/system routerboard print` on a router that is no hardware board

    [admin@router1] > /system routerboard print[admin@router1] > /system routerboard print
    bad command name routerboard (line 1 column 9)

Typed: `/ip address add address=192.0.2.1/32 interface=ether2`

    [admin@router1] > /ip address add address=192.0.2.1/32 interface=ether2[admin@router1] > /ip address add address=192.0.2.1/32 interface=ether2
    input does not match any value of interface

### Configuration and save or commit

A command takes effect as it is entered; there is no save.

Typed: `/system identity set name="lab test"`. The prompt follows the new name.

    [admin@router1] > /system identity set name="lab test"[admin@router1] > /system identity set name="lab test"
    [admin@lab test] > [admin@lab test] > /system identity set name="lab testCHR

### Questions and errors

A value that is missing is asked for. Here the answer ends the command:

    [admin@router1] > /ip address add address=192.0.2.1/32[admin@router1] > /ip address add address=192.0.2.1/32
    interface:
    Script Error: action cancelled

Safe mode, entered and released. The recording does not show the key that was pressed:

    [admin@router1] >
    Taking Safe Mode session... Success!
    [...]
    Releasing Safe Mode... Success!
    [admin@router1] > Safe Mode released

Typed: `/quit` in safe mode, answered `y`

    Taking Safe Mode session... Success!
    [admin@router1] <SAFE> /system identity set name="safe test"[admin@router1] <SAFE> /system identity set name="safe test"
    [admin@safe test] <SAFE> /ququiquit
    You are in Safe Mode. Quitting will unroll changes. Quit? [y/N]: y
    interrupted

The log of a failed login is printed into an open session:

    2026-12-13 18:57:48 system,error,critical login failure for user admin from 192.0.2.62 via ssh

Typed: `/system shutdown`, answered `y`

    /syssystetem sushshutdown
    Shutdown, yes? [y/N]:
    y
    system will shutdown promptly

## Not recorded

- The pager of a long output, the licence question of a new router and an expired password.
- A rejected line in the middle of a set of lines, `/export verbose`, and a login name with options.
- RouterOS 6, hardware routers and a login over Telnet.
