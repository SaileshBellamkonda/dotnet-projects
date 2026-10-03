# NetTiller — Vyos driver

## Scope

The VyOS package (`src/nettiller/Drivers/Vyos`) has one platform, VyOS.

| Platform | Release of the recording | How it was checked |
|---|---|---|
| VyOS | rolling 2026.12.13-0021, a virtual machine on a hypervisor | typed over SSH and recorded |
| VyOS long-term support releases | none | references only |

A statement on this page that is not under a "Scenarios" heading comes from a reference, not from a device.

## References

| URL | What it documents | Source |
|---|---|---|
| <https://docs.vyos.io/en/rolling/cli.html> | the command line, `exit discard` | vendor documentation |
| <https://github.com/vyos/vyatta-cfg> | the source of the commit algorithm (`src/commit/commit-algorithm.cpp`) | vendor source code |

## Scenarios: VyOS rolling 2026.12.13

### Log in and setup

    login as: admin
    admin@192.0.2.68's password:
    Welcome to VyOS!

    [...]
    You can change this banner using "set system login banner post-login" command.
    [...]
    Last login: Sun Dec 13 18:42:47 2026 from 192.0.2.62
    admin@router1:~$ configure

Typed: `set terminal width 512`, `set terminal length 0`

    admin@router1:~$ set terminal width 512
    admin@router1:~$ set terminal length 0

### Show commands

Typed: `show version`

    admin@router1:~$ show version
    Version:          VyOS 2026.12.13-0021-rolling
    Release train:    rolling
    Release flavor:   generic

    Built by:         admin@example.com
    Built on:         Sun 13 Dec 2026 00:21 UTC
    Build UUID:       <redacted>
    Build commit ID:

    Architecture:     x86_64
    Boot via:         installed image
    System type:      Microsoft Hyper-V guest
    Secure Boot:      n/a (BIOS)

    Hardware vendor:  Microsoft Corporation
    Hardware model:   Virtual Machine
    Hardware S/N:     <redacted>
    Hardware UUID:    <redacted>

Typed: `show configuration`

    admin@router1:~$ show configuration
    interfaces {
        ethernet eth0 {
            address dhcp
            address 192.0.2.68/20
            offload {
                gro
                gso
                rx
                sg
                tso
            }
        }
        loopback lo {
        }
    }
    [...]
    system {
        config-management {
            commit-revisions 100
        }
        console {
            device ttyS0 {
                speed 115200
            }
        }
        host-name router1
        login {
            operator-group default {
                command-policy {
                    allow "*"
                }
            }
            user admin {
                authentication {
                    encrypted-password ****************
                    plaintext-password ****************
                }
            }
        }
        option {
    [...]
    }

Typed: `show interfaces ethernet eth0`

    admin@router1:~$ show interfaces ethernet eth0
    eth0: <BROADCAST,MULTICAST,UP,LOWER_UP> mtu 1500 qdisc mq state UP group default qlen 1000
        link/ether 00:00:5e:00:53:27 brd ff:ff:ff:ff:ff:ff
        inet 192.0.2.68/20 brd 192.0.2.73 scope global eth0
           valid_lft forever preferred_lft forever
        inet 192.0.2.74/20 brd 192.0.2.73 scope global secondary dynamic eth0
           valid_lft 86205sec preferred_lft 86205sec
        inet6 2001:db8::4a/64 scope link
           valid_lft forever preferred_lft forever

        RX:   bytes  packets  errors  dropped  overrun       mcast
             175226     1759       0        0        0          21
        TX:   bytes  packets  errors  dropped  carrier  collisions
             163814     1092       0        0        0           0

Typed: `show interfaces ethernet eth0 physical`. The typed line in the recording is redrawn; the output follows it.

    Settings for eth0:
            Supported ports: [  ]
            Supported link modes:   Not reported
            Supported pause frame use: No
            Supports auto-negotiation: No
            Supported FEC modes: Not reported
            Advertised link modes:  Not reported
            Advertised pause frame use: No
            Advertised auto-negotiation: No
            Advertised FEC modes: Not reported
            Speed: 10000Mb/s
            Duplex: Full
            Auto-negotiation: off
            Port: Other
            PHYAD: 0
            Transceiver: internal
            Current message level: 0x000000f7 (247)
                                   drv probe link ifdown ifup rx_err tx_err
            Link detected: yes
    [...]
    driver: hv_netvsc
    version: 6.18.67-1-vyos
    firmware-version: N/A
    expansion-rom-version:
    bus-info: <redacted>
    supports-statistics: yes
    supports-test: no
    supports-eeprom-access: no
    supports-register-dump: yes
    supports-priv-flags: no

Typed: `show lldp neighbors interface eth0`

    LLDP is not configured

Typed: `show log | match eth0`

    Dec 13 18:36:51 vyos-net-name-resolve.py[1859]: new hardware 00:00:5e:00:53:27 named 'eth0'
    Dec 13 18:36:51 vyos-configd[744]: commit_scripts: ['system_host-name', 'system_console', 'interfaces_loopback_lo', 'interfaces_ethernet_eth0', 'system_syslog', 'system_config-management', 'system_login', 'service_ntp', 'system_option']
    Dec 13 18:36:51 vyos-configd[744]: Received message: {"type": "node", "last": false, "data": "VYOS_TAGNODE_VALUE=eth0/usr/libexec/vyos/conf_mode/interfaces_ethernet.py"}
    [...]
    Dec 13 18:37:38 systemd[1]: Starting DHCP client on eth0...
    Dec 13 18:37:38 systemd[1]: Started DHCP client on eth0.

### Rejected commands

Typed: `set bogus`

    admin@router1# set bogus

      Configuration path: [bogus] is not valid
      Set failed

    [edit]

Typed: `set interfaces ethernet eth0 address not-an-address`

      Error: not-an-address is not a valid network interface address

      Invalid value
      Value validation failed
      Set failed

    [edit]

Typed: `show configuration` in configuration mode

    admin@router1# show configuration

      Configuration path: [configuration] is not valid
      Show failed

    [edit]

Typed: a misspelled `show interfaces ehternet eth0 physical`

    admin@router1:~$ show interfaces ehternet eth0 physical

      Invalid command: show interfaces [ehternet]

### Configuration and save or commit

Typed: `configure`, a `delete` line, `commit`, `save`, `exit`

    admin@router1:~$ configure
    [edit]
    admin@router1# delete interfaces ethernet eth0 description
    [edit]
    admin@router1# commit
    [edit]
    admin@router1# save
    [edit]
    admin@router1# exit
    exit

Typed: `commit comment "t"`

    admin@router1# commit comment "t"
    [edit]

Typed: `commit` with nothing to commit

    admin@router1# commit
    No configuration changes to commit
    [edit]

### Questions and errors

Typed: `exit` with uncommitted changes, then `exit discard`

    admin@router1# exit
    Cannot exit: configuration modified.
    Use 'exit discard' to discard the changes and exit.
    [edit]
    admin@router1# exit discard
    Warning: configuration changes have not been saved.
    exit

## Not recorded

- A commit that fails, a commit that another commit blocks, and `commit-confirm`.
- A long-term support release, a login over Telnet, and any question the router asks before the first prompt.
