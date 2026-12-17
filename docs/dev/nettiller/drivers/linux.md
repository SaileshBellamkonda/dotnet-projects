# NetTiller — Linux driver

## Scope

The Linux package (`src/nettiller/Drivers/Linux`) has one platform, a Linux shell.

| Platform | Release of the recording | How it was checked |
|---|---|---|
| Ubuntu | 24.04.5 LTS, a container reached over SSH on the loopback interface | typed and recorded |
| Other distributions and shells | none | references only |

## References

| URL | What it documents | Source |
|---|---|---|
| none | the sources of this project list no reference for the shell behaviour below | n/a |

## Scenarios: Ubuntu 24.04.5 LTS

### Log in and setup

The welcome text of the first login also carries a notice about `sudo`.

    login as: admin
    admin@127.0.0.1's password:
    Welcome to Ubuntu 24.04.5 LTS (GNU/Linux 6.18.58.1-microsoft-standard-WSL2 x86_64)
    [...]
    Last login: Sun Dec 13 17:51:56 2026 from 192.0.2.26
    admin@router1:~$ uname -a

Typed: `uname -a`

    admin@router1:~$ uname -a
    Linux router1 6.18.58.1-microsoft-standard-WSL2 #1 SMP PREEMPT_DYNAMIC Tue Oct 27 00:24:11 UTC 2026 x86_64 x86_64 x86_64 GNU/Linux

Typed: `sudo -s`, with the right password, then `exit`

    admin@router1:~$ sudo -s
    [sudo] password for admin:
    root@router1:/home/<user># exit
    exit

### Show commands

Typed: `df -P /tmp`, `df -Pk -- /var/tmp`

    admin@router1:~$ df -P /tmp
    Filesystem     1024-blocks     Used Available Capacity Mounted on
    overlay          131001348 25417340  98856740      21% /
    [...]
    admin@router1:~$ df -Pk -- /var/tmp
    Filesystem     1024-blocks     Used Available Capacity Mounted on
    overlay          131001348 25324192  98949888      21% /

Typed: `printf abc > /tmp/nt`, `wc -c < /tmp/nt`, `sha256sum < /tmp/nt`

    admin@router1:~$ printf abc > /tmp/nt
    [...]
    admin@router1:~$ wc -c < /tmp/nt
    3
    admin@router1:~$ sha256sum < /tmp/nt
    <redacted>  -

Typed: `ip -s link show eth0`

    admin@router1:~$ ip -s link show eth0
    2: eth0@if2193: <BROADCAST,MULTICAST,UP,LOWER_UP> mtu 1500 qdisc noqueue state UP mode DEFAULT group default
        link/ether 00:00:5e:00:53:22 brd ff:ff:ff:ff:ff:ff link-netnsid 0
        RX:  bytes packets errors dropped  missed   mcast
         325952746  235491      0       0       0       0
        TX:  bytes packets errors dropped carrier collsns
          17589060  233572      0       0       0       0

Typed: `ethtool eth0` without root rights

    admin@router1:~$ ethtool eth0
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
            Port: Twisted Pair
            PHYAD: 0
            Transceiver: internal
            MDI-X: Unknown
    netlink error: Operation not permitted
            Link detected: yes

Typed: `ethtool -S eth0`

    admin@router1:~$ ethtool -S eth0
    NIC statistics:
         peer_ifindex: 2193
         rx_queue_0_xdp_packets: 0
         rx_queue_0_xdp_bytes: 0
         rx_queue_0_drops: 0

### Rejected commands

Typed: `nosuchcommand`, `sh -c 'fi'`

    admin@router1:~$ nosuchcommand
    -bash: nosuchcommand: command not found
    admin@router1:~$ sh -c 'fi'
    sh: 1: Syntax error: "fi" unexpected

Typed: `ip link show eth0` before the tool was installed

    admin@router1:~$ ip link show eth0
    -bash: ip: command not found

Typed: `wc -c < tmp/nc`

    admin@router1:~$ wc -c < tmp/nc
    -bash: tmp/nc: No such file or directory

### Configuration and save or commit

The platform has no configuration mode and no save. Changes are commands of the shell.

### Questions and errors

Typed: `sudo -k`, `sudo -s`, with a wrong password three times

    admin@router1:~$ sudo -k
    admin@router1:~$ sudo -s
    [sudo] password for admin:
    Sorry, try again.
    [sudo] password for admin:
    Sorry, try again.
    [sudo] password for admin:
    sudo: 3 incorrect password attempts

Typed: `sudo -k`, `sudo -s`, with one wrong password and then Ctrl-C or an empty answer; the recording does not show
which

    admin@router1:~$ sudo -k
    admin@router1:~$ sudo -s
    [sudo] password for admin:
    Sorry, try again.
    [sudo] password for admin:
    sudo: 1 incorrect password attempt

Typed: `sudo -k`, `sudo -s`, with two wrong passwords and then the right one

    admin@router1:~$ sudo -k
    admin@router1:~$ sudo -s
    [sudo] password for admin:
    Sorry, try again.
    [sudo] password for admin:
    Sorry, try again.
    [sudo] password for admin:
    root@router1:/home/<user># exit
    exit

## Not recorded

- A login shell other than bash, a `sudo` that asks no password, and a user that may not use `sudo`.
- Other distributions, BusyBox, and a login over Telnet.
