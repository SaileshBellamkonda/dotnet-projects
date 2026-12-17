# NetTiller — FRR driver

## Scope

The FRRouting package (`src/nettiller/Drivers/Frr`) has one platform, FRRouting through its `vtysh` shell.

| Platform | Release of the recording | How it was checked |
|---|---|---|
| FRRouting | 10.7.1, a container router whose login shell is `vtysh`, reached over SSH | typed and recorded |
| FRRouting of other releases and other installations | none | references only |

## References

| URL | What it documents | Source |
|---|---|---|
| none | no vendor page was read for this platform; the recording below is the only source | n/a |

## Scenarios: FRRouting 10.7.1

### Log in and setup

The banner is that of the container image. `vtysh` prints two lines about a missing `vtysh.conf` at this login.

    admin@127.0.0.1's password:
    [...]
    % Can't open configuration file /etc/frr/vtysh.conf due to 'No such file or directory'.
    Configuration file[/etc/frr/frr.conf] processing failure: 11

    Hello, this is FRRouting (version 10.7.1_git).
    Copyright 1996-2005 Kunihiro Ishiguro, et al.

    router1# terminal length 0

Typed: `terminal length 0`, `terminal width 511`. The width command is unknown.

    router1# terminal length 0
    router1# terminal width 511
    % Unknown command: terminal width 511

### Show commands

Typed: `show version`

    router1# show version
    FRRouting 10.7.1_git (router1) on Linux(6.18.58.1-microsoft-standard-WSL2).
    Copyright 1996-2005 Kunihiro Ishiguro, et al.
    configured with:
        '--prefix=/usr' '--sysconfdir=/etc' '--localstatedir=/var' '--sbindir=/usr/lib/frr' '--libdir=/usr/lib' '--enable-rpki' '--enable-vtysh' '--enable-multipath=64' '--enable-vty-group=frrvty' '--enable-user=frr' '--enable-group=frr' '--enable-pcre2posix' '--enable-scripting' 'CC=cc' 'CXX=c++'

Typed: `show running-config`

    router1# show running-config
    Building configuration...

    Current configuration:
    !
    frr version 10.7.1_git
    frr defaults traditional
    hostname router1
    domainname localdomain
    !
    end

Typed: `show interface eth0`

    router1# show interface eth0
    Interface eth0 is up, line protocol is up
      Link ups:       0    last: (never)
      Link downs:     0    last: (never)
      Total Carrier Changes: 2
      vrf: default
      index 2 metric 0 mtu 1500 speed 10000 txqlen 0
      flags: <UP,LOWER_UP,BROADCAST,RUNNING,MULTICAST>
      MPLS  Not specified by CLI
      Multicast config is Not specified by CLI
      Shutdown config is Not specified by CLI
      Type: Ethernet
      HWaddr: 00:00:5e:00:53:10
      inet 192.0.2.50/16
      Interface Type VETH
      Interface Slave Type None
      protodown: off
      Parent ifindex: 2262

Typed: `show interface np0`, an interface whose peer is down

    router1# show interface np0
    Interface np0 is up, line protocol is down
      Link ups:       0    last: (never)
      Link downs:     1    last: 2026/12/14 05:50:18.15
      Total Carrier Changes: 1
      vrf: default
      index 4 metric 0 mtu 1500 speed 10000 txqlen 1000
      flags: <UP,BROADCAST,MULTICAST>
      MPLS  Not specified by CLI
      Multicast config is Not specified by CLI
      Shutdown config is Not specified by CLI
      Type: Ethernet
      HWaddr: 00:00:5e:00:53:11
      Interface Type VETH
      Interface Slave Type None
      protodown: off
      Parent interface: np1

Typed: `show interface brief`

    router1# show interface brief
    Interface       Status  VRF             Addresses
    ---------       ------  ---             ---------
    dum0            down    default
    eth0            up      default         192.0.2.50/16
    lo              up      default         192.0.2.54/32
    np0             up      default
    np1             down    default

### Rejected commands

Typed: `show interface nosuch0`, `frobnicate`, `show`, `c`

    router1# show interface nosuch0
    % Can't find interface nosuch0
    [...]
    router1# frobnicate
    % Unknown command: frobnicate
    router1# show
    % Command incomplete: show
    router1# c
    % Ambiguous command: c

Typed in configuration mode: `bogus command`, `ip route 192.0.2.33/8`, `ip address 999.1.1.1/24`

    router1(config)# bogus command
    % Unknown command: bogus command
    router1(config)# ip route 192.0.2.33/8
    % Command incomplete: ip route 192.0.2.33/8
    router1(config)# interface eth0
    router1(config-if)# ip address 999.1.1.1/24
    % Unknown command: ip address 999.1.1.1/24

A line that a daemon refuses at its commit. The recording's line is long and names the reason.

    router1(config-if)# ip address 224.0.0.1/24
    % Configuration failed.

    commit failed session-id 1004 on Unknown-FD-16 req-id 43 source-ds: candidate target-ds: running validate-only: 0: reason: 'Failed to create cfgdata: invalid address 224.0.0.1/24'

Lines for a daemon that does not run:

    router1(config)# router bgp 65000
    bgpd is not running
    router1(config-router)# exit
    bgpd is not running
    router1(config)# router ospf
    ospfd is not running

Lines that are applied with a note:

    router1(config)# ip route 192.0.2.51/16 192.0.2.11 nexthop-vrf nosuch
    router1(config)# ip route 192.0.2.52/16 192.0.2.11 vrf nosuch
    % Configuration applied with notes:
    STATICD: Static Route to 192.0.2.52/16 not installed currently because dependent config not fully available

Other refusals:

    router1(config)# hostname -bad
    Please specify string starting with alphabet or number
    [...]
    router1(config)# no ip route 192.0.2.56/16 blackhole
    % Refusing to remove a non-existent route

### Configuration and save or commit

A line takes effect as it is entered; `write memory` saves.

Typed: `configure terminal`, `interface dum0`, `description`, `shutdown`, `do show interface dum0`, `end`

    configure terminal
    router1(config)# interface dum0
    router1(config-if)# description nt recording
    router1(config-if)# shutdown
    router1(config-if)# do show interface dum0
    Interface dum0 is down
      Link ups:       0    last: (never)
      Link downs:     0    last: (never)
      Total Carrier Changes: 0
      vrf: default
      Description: nt recording
      pseudo interface
    router1(config-if)# end

Typed: `write memory`

    router1# write memory
    Note: this version of vtysh never writes vtysh.conf
    Building Configuration...
    Configuration saved to /etc/frr//mgmtd.conf
    Configuration saved to /etc/frr/zebra.conf
    Configuration saved to /etc/frr/staticd.conf

Typed: a line that changes nothing

    router1(config-if)# ip address 192.0.2.54/32
    router1(config-if)# ip address 192.0.2.54/32
    % Configuration applied with notes:
    No changes found to be committed!

A daemon that cannot write its file:

    write memory
    Note: this version of vtysh never writes vtysh.conf
    Building Configuration...
    Configuration saved to /etc/frr//mgmtd.conf
    Can't backup old configuration file /etc/frr/zebra.conf.sav.
    Configuration saved to /etc/frr/staticd.conf

Typed: `write memory` when no daemon can write its own file. The reply ends in `[OK]`.

    write memory
    Note: this version of vtysh never writes vtysh.conf
    % Can't open configuration file /etc/frr/vtysh.conf due to 'No such file or directory'.
    Configuration file[/etc/frr/frr.conf] processing failure: 11
    Building Configuration...
    Integrated configuration saved to /etc/frr/frr.conf
    [OK]

### Questions and errors

A router without a host name shows `(null)`:

    router1# configure terminal
    router1(config)# no hostname
    (null)(config)# end
    (null)#

Typed: `exit` with an unsaved change. No question is asked, and the next login shows the change.

    configure terminal
    (null)(config)# interface dum0
    % Configuration applied with notes:
    No changes found to be committed!
    (null)(config-if)# description unsaved change
    (null)(config-if)# end
    (null)# exit
    [...]
    interface dum0
     description unsaved change
     shutdown
    exit
    !

## Not recorded

- A long host name that wraps the prompt, a paged output, a password question and a login over Telnet.
- Another release, a Linux shell login that starts `vtysh` by hand, and the daemons that did not run here
  (`bgpd`, `ospfd`, `bfdd`, `pathd`).
