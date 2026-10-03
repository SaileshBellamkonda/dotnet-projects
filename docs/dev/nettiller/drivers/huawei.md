# Huawei VRP device notes

## Scope

What three virtual Huawei devices printed, for someone who writes a driver for VRP. Each was reached through a lab console
server: the two VRP 8 devices over their console, the VRP 5 router over SSH from that server. Nothing here was checked on
hardware.

| Device | Release | Short name on this page | Reached over |
|---|---|---|---|
| CloudEngine 12800, virtual | VRP 8.180, V200R005C10SPC607B607 | CE, host name `switch1` | console |
| NetEngine 40E, virtual | VRP 8.180, V800R011C00SPC607B607 | NE, host name `router1` | console |
| AR1000V, virtual | VRP 5.170, V300R022C00SPC100 | AR, host name `router1` | SSH |

All had a factory host name, which this page replaces. Everything outside the reference table comes from the three
recordings. `[...]` marks a cut. Long command lines that were edited or recalled are shown as they stood when Enter was
pressed. The sections up to "Scenarios: VRP 5" describe VRP 8.

## References

| URL | What it documents | Source |
|---|---|---|
| <https://forum.huawei.com/enterprise/en/how-to-run-display-commands-in-batches-on-a-device/thread/569511-863> | `screen-length 0 temporary` | community post |
| <https://info.support.huawei.com/network/ptmngsys/Web/tsrev_ne/en/content/ne/10_edesk_vrp_new_or_modified_configuration_cannot_take_effect_v8/edesk_vrp_new_or_modified_configuration_cannot_take_effect_v8_edesk002.html> | the system view, `return`, the VRPv8 two-stage marks and the question on `quit` | vendor documentation |
| <https://forum.huawei.com/enterprise/en/how-to-save-configurations-on-a-switch-troubleshooting/thread/867933-861> | `save` and its question | community post |
| <https://info.support.huawei.com/network/ptmngsys/Web/tsrev_security/en/content/security/36_edesk_hot_standby_change_and_state_abnormal_V5R1/edesk_hot_standby_change_and_state_abnormal001.html> | the `HRP_M` and `HRP_S` prompt prefixes | vendor documentation |

## VRP 8 prompts

| Prompt | View |
|---|---|
| `<switch1>` | user view |
| `[~switch1]` | system view, nothing uncommitted |
| `[*switch1]` | system view, uncommitted lines |
| `[~switch1-aaa]`, `[*switch1-aaa]` | AAA view |
| `[*switch1-LoopBack199]`, `[~switch1-LoopBack199]` | interface view |
| `[*switch1-ui-console0]`, `[~switch1-ui-console0]` | console user-interface view |

- Nothing follows the closing bracket: no space, no `#` or `$`.
- The mark belongs to the whole candidate: after uncommitted lines, `quit` from a sub-view leaves `[*switch1]`.
- `system-view` answers `Enter system view, return user view with return command.`
- `interface LoopBack 199` for an interface that did not exist changed the mark to `*` at once.
- `return` goes from any view to the user view. `quit` goes from a sub-view to the view above it.

## VRP 8 terminal behaviour

### Paging

Without `screen-length 0 temporary`, long output stops at a line that reads `  ---- More ----`, with two leading
spaces. When the output went on, the pager line was rubbed out with these bytes, and the next text followed on the same
line:

    ESC[16D, 16 spaces, ESC[16D

The keys pressed at the pager are not visible in the recordings. In some places the user view prompt follows the erase
bytes directly. `screen-length 0 temporary` was typed on NE only; the next `display current-configuration` then printed
without a pause.

    <router1>screen-length 0 temporary
    Info: The configuration takes effect on the current user terminal interface only.

### Line ends and control bytes

| Seen | Where |
|---|---|
| `CR LF` | the echo of a command and every output line after login, both devices |
| `CR CR LF` | NE only, in the messages printed while the device was still booting |
| `ESC[1D`, space, `ESC[1D` | the console rubbing out characters while a line is edited |
| `ESC[nD`, `ESC[nC` | cursor left and right while a recalled line is redrawn |
| `ESC[1A` with `ESC[79C` or `ESC[78C` | the same, where the line was longer than 80 columns |
| `BEL` (0x07) | among the echoed characters during line editing, and after one question (NE `save`) |
| `NUL` (0x00) | behind the last line of the `quit` text, both devices |
| `ESC[40;32m`, `ESC[40;37m` | NE only, colours in boot messages |

The window-title sequence (`ESC]0;...BEL`) and the banner before the first prompt come from the console server, not from
the device.

## Scenarios: VRP 8

### Log in and setup

No login or password prompt was recorded: the console showed the user view directly. A session that opened after `quit`
began with these lines (CE):

    Info: The max number of VTY users is 5, the number of current VTY users online is 0, and total number of terminal users online is 1.
          The current login time is 2026-12-14 16:28:19.
    <switch1>system-view

NE was opened while it still booted. It printed messages of this form, between lines of the virtual platform, before
the first prompt:

    Broadcast message from admin@router1 (Mon 2026-12-14 16:11:51 UTC):

    location[2659]: [SVRPTIME(2659) VRP_InitSvrpTimeSharedDate-417] Not OSN SVRP, do not need to init svrp time shared date
    [...]
    [16:12:23] Step09: START-BOARD ...........................Finish
    [16:12:23] Step10: START-ROUTER ..........................Finish

    Info: The max number of VTY users is 5, the number of current VTY users online is 0, and total number of terminal users online is 1.
          The current login time is 2026-12-14 16:12:28.

### Show commands

Typed: `display version` (CE, then NE)

    <switch1>display version
    Huawei Versatile Routing Platform Software
    VRP (R) software, Version 8.180 (CE12800 V200R005C10SPC607B607)
    Copyright (C) 2012-2018 Huawei Technologies Co., Ltd.
    HUAWEI CE12800 uptime is 0 day, 0 hour, 7 minutes
    SVRP Platform Version 1.0
    <router1>display version
    Huawei Versatile Routing Platform Software
    VRP (R) software, Version 8.180 (NE40E V800R011C00SPC607B607)
    Copyright (C) 2012-2018 Huawei Technologies Co., Ltd.
    HUAWEI NE40E uptime is 0 day, 0 hour, 2 minutes
    SVRP Platform Version 1.0

Typed: `display clock` (both; NE shown)

    <router1>display clock
    2026-12-14 16:13:35
    Monday
    Time Zone(DefaultZoneName) : UTC

Typed: `display current-configuration` (CE, paged)

    <switch1>display current-configuration
    !Software Version V200R005C10SPC607B607
    !Last configuration was updated at 2026-12-14 16:13:26+00:00 by SYSTEM automatically
    !Last configuration was saved at 2021-09-21 11:30:39+00:00
    #
    sysname switch1
    #
    device board 17 board-type CE-MPUB
    device board 1 board-type CE-LPUE
    #
    aaa
     #
     authentication-scheme default
     #
     authorization-scheme default
     #
     accounting-scheme default
     #
     domain default
     #
     domain default_admin
    #
    interface MEth0/0/0
     undo shutdown
      ---- More ----
    interface GE1/0/0
     undo shutdown
    #
    [...]

Typed: `display current-configuration` (NE, after `screen-length 0 temporary`)

    <router1>display current-configuration
    !Software Version V800R011C00SPC607B607
    !Last configuration was updated at 2026-12-14 16:12:09+00:00 by SYSTEM automatically
    #
    sysname router1
    #
    set neid <redacted>
    #
    vsm on-board-mode enable
    #
    snmp-agent trap type base-trap
    #
    icmp rate-limit disable
    #
    ip dcn vpn-instance __dcn_vpn__
     ipv4-family
    #
    aaa
     #
     authentication-scheme default0
     #
     authentication-scheme default1
     #
     authentication-scheme default
      authentication-mode local radius
     #
     authorization-scheme default
     #
     accounting-scheme default0
     #
     accounting-scheme default1
     #
     domain default0
     #
     domain default1
     #
     domain default_admin
    #
    license
    #
    interface Ethernet1/0/0
     undo shutdown
     dcn
     dcn mode vlan
    #
    interface Ethernet1/0/0.4094
     vlan-type dot1q 4094
     ip binding vpn-instance __dcn_vpn__
     ip address unnumbered interface LoopBack2147483647
    [...]
    interface GigabitEthernet0/0/0
     undo shutdown
    #
    interface LoopBack2147483647
     description DCN loopback interface
     ip binding vpn-instance __dcn_vpn__
     ip address 192.0.2.56 255.255.0.0
    #
    interface NULL0
    #
    ospf 65534 vpn-instance __dcn_vpn__
     description DCN ospf create by default
     opaque-capability enable
     hostname
     vpn-instance-capability simple
     area 0.0.0.0
      network 0.0.0.0 255.255.255.255
    #
    !The DCN function implements the capability of plug-and-play for this device.
    !A NE IP address based on the unique NE ID is automatically generated in VPN
    !of DCN. It is recommended that the NE IP address be changed to the planned
    !one by running the ne-ip X.X.X.X <MASK> command after the device being online.
    dcn
    #
    lldp enable
    #
    ssh authorization-type default aaa
    #
    ssh server cipher aes256_gcm aes128_gcm aes256_ctr aes192_ctr aes128_ctr aes256_cbc aes128_cbc 3des_cbc
    #
    ssh server dh-exchange min-len 1024
    #
    ssh client cipher aes256_gcm aes128_gcm aes256_ctr aes192_ctr aes128_ctr aes256_cbc aes128_cbc 3des_cbc
    #
    user-interface con 0
    #
    user-interface aux 0
    #
    local-aaa-server
    #
    vm-manager
    #
    return

Typed: `display saved-configuration` (CE; NE printed nothing and returned to the prompt, on a device that had not been
saved)

    <switch1>display saved-configuration
    !Software Version V200R005C10SPC607B607
    !Last configuration was updated at 2021-09-21 11:30:27 UTC
    !Last configuration was saved at 2021-09-21 11:30:39 UTC
    !MKHash <redacted>
    #
    sysname switch1
    #
    device board 17 board-type CE-MPUB
    device board 1 board-type CE-LPUE
    #
    aaa
     #
     authentication-scheme default
     #
     authorization-scheme default
     #
     accounting-scheme default
     #
     domain default
     #
     domain default_admin
    #
    [...]

Typed: `display interface brief` (CE, then NE)

    <switch1>display interface brief
    PHY: Physical
    *down: administratively down
    ^down: standby
    (l): loopback
    (s): spoofing
    (b): BFD down
    (e): ETHOAM down
    (d): Dampening Suppressed
    (p): port alarm down
    (dl): DLDP down
    (c): CFM down
    InUti/OutUti: input utility rate/output utility rate
    Interface                  PHY      Protocol  InUti OutUti   inErrors  outErrors
    GE1/0/0                    up       up           0%     0%          0          0
    GE1/0/1                    up       up           0%     0%          0          0
    GE1/0/2                    up       up           0%     0%          0          0
    GE1/0/3                    up       up           0%     0%          0          0
    [...]
    GE1/0/9                    up       up           0%     0%          0          0
      ---- More ----
    MEth0/0/0                  up       down         0%     0%          0          0
    NULL0                      up       up(s)        0%     0%          0          0
    <router1>display interface brief
    PHY: Physical
    *down: administratively down
    ^down: standby
    (l): loopback
    (s): spoofing
    (E): E-Trunk down
    (b): BFD down
    (B): Bit-error-detection down
    (e): ETHOAM down
    (d): Dampening Suppressed
    (p): port alarm down
    (lh): link heartbeat down
    (ld): loop-detect trigger down
    (mf): mac-flapping blocked
    (c): CFM down
    InUti/OutUti: input utility/output utility
    Interface                   PHY   Protocol  InUti OutUti   inErrors  outErrors
    Ethernet1/0/0               up    down         0%     0%          0          0
    Ethernet1/0/0.4094          up    up           0%     0%          0          0
    Ethernet1/0/1               up    down         0%     0%          0          0
    Ethernet1/0/1.4094          up    up           0%     0%          0          0
    [...]
    GigabitEthernet0/0/0        up    down         0%     0%          0          0
    LoopBack2147483647          up    up(s)        0%     0%          0          0
    NULL0                       up    up(s)        0%     0%          0          0

Typed: `display interface GE1/0/0` (CE, paged)

    <switch1>display interface GE1/0/0
    GE1/0/0 current state : UP (ifindex: 5)
    Line protocol current state : UP
    Description:
    Switch Port, PVID :    1, TPID : 8100(Hex), The Maximum Frame Length is 9216
    Internet protocol processing : disabled
    IP Sending Frames' Format is PKTFMT_ETHNT_2, Hardware address is 0000-5e00-5301
    Last physical up time   : 2026-12-14 16:13:27
    Last physical down time : 2026-12-14 16:13:12
    Current system time: 2026-12-14 16:21:40
    Statistics last cleared:never
        Last 300 seconds input rate: 0 bits/sec, 0 packets/sec
        Last 300 seconds output rate: 0 bits/sec, 0 packets/sec
        Input peak rate 0 bits/sec, Record time: -
        Output peak rate 0 bits/sec, Record time: -
        Input: 0 bytes, 0 packets
        Output: 0 bytes, 0 packets
        Input:
          Unicast: 0 packets, Multicast: 0 packets
          Broadcast: 0 packets, JumboOctets: 0 packets
          CRC: 0 packets, Symbol: 0 packets
          Overrun: 0 packets, InRangeLength: 0 packets
          LongPacket: 0 packets, Jabber: 0 packets, Alignment: 0 packets
          Fragment: 0 packets, Undersized Frame: 0 packets
      ---- More ----
          RxPause: 0 packets
        Output:
          Unicast: 0 packets, Multicast: 0 packets
          Broadcast: 0 packets, JumboOctets: 0 packets
          Lost: 0 packets, Overflow: 0 packets, Underrun: 0 packets
          System: 0 packets, Overruns: 0 packets
          TxPause: 0 packets
        Last 300 seconds input utility rate:  0.00%
        Last 300 seconds output utility rate: 0.00%

Typed: `display interface Ethernet1/0/8` (NE)

    <router1>display interface Ethernet1/0/8
    Ethernet1/0/8 current state : UP (ifindex: 22)
    Line protocol current state : DOWN
    Link quality grade : GOOD
    Description:
    Route Port,The Maximum Transmit Unit is 1500
    Internet protocol processing : disabled
    IP Sending Frames' Format is PKTFMT_ETHNT_2, Hardware address is 0000-5e00-5302
    Loopback:none, LAN full-duplex mode, Pause Flowcontrol: Receive Enable and Send Enable
    Last physical up time   : 2026-12-14 16:12:10
    Last physical down time : 2026-12-14 16:12:09
    Current system time: 2026-12-14 16:14:07
    Statistics last cleared:never
        Last 300 seconds input rate: 0 bits/sec, 0 packets/sec
        Last 300 seconds output rate: 0 bits/sec, 0 packets/sec
        Input peak rate 0 bits/sec, Record time: -
        Output peak rate 0 bits/sec, Record time: -
        Input: 0 bytes, 0 packets
        Output: 0 bytes, 14 packets
        Input:
          Unicast: 0 packets, Multicast: 0 packets
          Broadcast: 0 packets, JumboOctets: 0 packets
          CRC: 0 packets, Symbol: 0 packets
          Overrun: 0 packets, InRangeLength: 0 packets
          LongPacket: 0 packets, Jabber: 0 packets, Alignment: 0 packets
          Fragment: 0 packets, Undersized Frame: 0 packets
          RxPause: 0 packets
        Output:
          Unicast: 0 packets, Multicast: 14 packets
          Broadcast: 0 packets, JumboOctets: 0 packets
          Lost: 0 packets, Overflow: 0 packets, Underrun: 0 packets
          System: 0 packets, Overruns: 0 packets
          TxPause: 0 packets
        Last 300 seconds input utility rate:  0.00%
        Last 300 seconds output utility rate: 0.00%

Typed: `display interface description GE1/0/0` (CE), `display interface description Ethernet1/0/8` (NE)

    <switch1>display interface description GE1/0/0
    PHY: Physical
    *down: administratively down
    ^down: standby
    (l): loopback
    (s): spoofing
    (b): BFD down
    (e): ETHOAM down
    (d): Dampening Suppressed
    (p): port alarm down
    (dl): DLDP down
    (c): CFM down
    Interface                     PHY     Protocol Description
    GE1/0/0                       up      up
    <router1>display interface description Ethernet1/0/8
    PHY: Physical
    *down: administratively down
    ^down: standby
    (l): loopback
    (s): spoofing
    (E): E-Trunk down
    (b): BFD down
    (B): Bit-error-detection down
    (e): ETHOAM down
    (d): Dampening Suppressed
    (p): port alarm down
    (lh): link heartbeat down
    (ld): loop-detect trigger down
    (c): CFM down
    Interface                     PHY     Protocol Description
    Eth1/0/8                      up      down

The description table prints the NE interface in the short form `Eth1/0/8`.

Typed: `display lldp neighbor interface GE1/0/0` (CE, no output), `display lldp neighbor interface Ethernet1/0/8` (NE)

    <router1>display lldp neighbor interface Ethernet1/0/8
    Ethernet1/0/8 has 0 neighbor(s)

Typed: `display logbuffer | include GE1/0/0` (CE), `display logbuffer | include Ethernet1/0/8` (NE)

    <switch1>display logbuffer | include GE1/0/0
    Logging buffer configuration and contents : enabled
    Allowed max buffer size : 10240
    Actual buffer size : 512
    Channel number : 4 , Channel name : logbuffer
    Dropped messages : 0
    Overwritten messages : 0
    Current messages : 12

    Dec 14 2026 16:13:27 switch1 %%01IFNET/2/linkDown_clear(l):CID=0x807a0404-alarmID=0x08520003-clearType=service_resume;The interface status changes. (ifName=GE1/0/0, AdminStatus=UP, OperStatus=UP, Reason=Interface physical link is up, mainIfname=GE1/0/0)
    <router1>display logbuffer | include Ethernet1/0/8
    Info: It will take a long time if the content you search is too much or the string you input is too long, you can press CTRL_C to break.
    Logging buffer configuration and contents : enabled
    Allowed max buffer size : 10240
    Actual buffer size : 512
    Channel number : 4 , Channel name : logbuffer
    Dropped messages : 0
    Overwritten messages : 0
    Current messages : 21

    Dec 14 2026 16:12:10 router1 %%01IFNET/2/linkDown_clear(l):CID=0x807a0416-alarmID=0x08520003-clearType=service_resume;The interface status changes. (ifName=Ethernet1/0/8.4094, AdminStatus=UP, OperStatus=UP, Reason=Interface physical link is up, mainIfname=Ethernet1/0/8)
    Dec 14 2026 16:12:10 router1 %%01IFNET/2/linkDown_clear(l):CID=0x807a0416-alarmID=0x08520003-clearType=service_resume;The interface status changes. (ifName=Ethernet1/0/8, AdminStatus=UP, OperStatus=UP, Reason=Interface physical link is up, mainIfname=Ethernet1/0/8)

Typed: `display configuration commit list` (both; CE shown). The description given to the commit is not in the list.

    <switch1>display configuration commit list
    --------------------------------------------------------------------------------
    No.  CommitId     Label                                                            User            TimeStamp
    --------------------------------------------------------------------------------
    1    1000000001   -                                                                                2026-12-14 16:23:48
    --------------------------------------------------------------------------------

Typed: `save ?` (CE, then NE). The command line is printed again after the list.

    <switch1>save ?
      STRING<5-64>  The name of specific file(*.cfg, *.zip, *.dat)
      all           All configurations
      cfcard2:      Device name
      cfcard:       Device name
      logfile       Save logfile
      <cr>
    <router1>save ?
      STRING<5-64>  The name of specific file(*.cfg, *.zip, *.dat)
      all           All configurations
      ap            The virtual-access node
      ap-id         Ap id
      cfcard2:      Device name
      cfcard:       Device name
      logfile       Save logfile
      <cr>

### Rejected commands

An error is a line with a caret under the position, then a line that begins `Error:`. Four texts were seen:

| Text | Typed |
|---|---|
| `Error: Unrecognized command found at '^' position.` | `display bogus` and others below |
| `Error: Wrong parameter found at '^' position.` | `display interface GigabitEthernet9/9/99` (both), `display interface drief` (NE) |
| `Error: Incomplete command found at '^' position.` | `clear` (NE) |
| `Error: Too many parameters found at '^' position.` | `commit comment "nt capture"` (both) |

    <switch1>display interface GigabitEthernet9/9/99
                              ^
    Error: Wrong parameter found at '^' position.
    <switch1>display bogus
                    ^
    Error: Unrecognized command found at '^' position.
    <router1>clear
                  ^
    Error: Incomplete command found at '^' position.
    <router1>display interface drief
                              ^
    Error: Wrong parameter found at '^' position.

These commands were unrecognized on both devices: `display transceiver interface <name> verbose` and
`display poe power-state interface <name>`. So were the mistyped `dystem-view` (CE), `dscreen-length 0 temporary`,
`ssystem-view`, `aaaaaa` (NE) and a `local-user` line typed behind `quit` without Enter (CE).

    <switch1>display transceiver interface GE1/0/0 verbose
                    ^
    Error: Unrecognized command found at '^' position.
    <switch1>display poe power-state interface GE1/0/0
                    ^
    Error: Unrecognized command found at '^' position.

`Warning:` and `Info:` begin lines that are not rejections; examples are in the sections below.

### Configuration and save or commit

Typed: `commit ?` (both)

    [~switch1]commit ?
      description  Specifies the description of configuration commit
      label        Specifies the label name of checkpoint
      trial        Trial configurations
      <cr>

`description`, `label` and `trial` are listed; `comment` is not. The command line is printed again after the list. `label`
and `trial` were not typed.

Typed: `interface LoopBack 199`, `description nt-capture`, `display configuration candidate` (both; CE shown)

    [~switch1]interface LoopBack 199
    [*switch1-LoopBack199]description nt-capture
    [*switch1-LoopBack199]display configuration candidate
    interface LoopBack 199
     description nt-capture

Typed: `commit comment "nt capture"`, refused on both

    [*switch1-LoopBack199]commit comment "nt capture"
                                ^
    Error: Too many parameters found at '^' position.

Typed: `commit description "nt capture"` (CE only). An accepted commit prints nothing; the mark turns from `*` to `~` and
the view stays.

    [*switch1-LoopBack199]commit description "nt capture"
    [~switch1-LoopBack199]

Typed: `undo interface LoopBack 199`, `commit`, `commit` with nothing uncommitted (both)

    [~switch1]undo interface LoopBack 199
    [*switch1]commit
    [~switch1]commit
    [~switch1]

Typed: `aaa`, `local-user` three times, `quit`, `user-interface console 0`, `authentication-mode aaa`, `commit`,
`return` (CE, then NE). The first CE `quit` was mistyped and repeated.

    <switch1>system-view
    Enter system view, return user view with return command.
    [~switch1]aaa
    [~switch1-aaa]local-user admin password irreversible-cipher <redacted>
    Info: A new user is added.
    [*switch1-aaa]local-user admin service-type terminal
    Warning: The service type configured contains unsecured protocol(terminal). It is recommended to configure the secure service type only.
    [*switch1-aaa]local-user admin level 3
    [...]
    [*switch1-aaa]quit    quit
    [*switch1]user-interface console 0
    [*switch1-ui-console0]authentication-mode aaa
    Warning: The level of the user-interface(s) will be the default level of AAA users, please check whether it is correct. After the authentication mode is set to AAA, you need to enter the user name and password to log in.
    [*switch1-ui-console0]commit
    [~switch1-ui-console0]return
    [~router1]aaa
    [~router1-aaa]local-user admin password irreversible-cipher <redacted>
    Info: A new user is added.
    [*router1-aaa]local-user admin service-type terminal
    Warning: The service type configured contains unsecured protocol(terminal). It is recommended to configure the secure service type only.
    [*router1-aaa]local-user admin level 3
    [*router1-aaa]quit
    [*router1]user-interface console 0
    [*router1-ui-console0]authentication-mode aaa
    [*router1-ui-console0]commit
    [~router1-ui-console0]return

CE warns about the console authentication; NE printed nothing for it. The recordings end before the first login that the
setting asks for.

Typed: `save`, answered `Y`. CE asks on one line, NE on two.

    <switch1>save
    Warning: The current configuration will be written to the device. Continue? [Y/N]:Y
    Now saving the current configuration to the slot 17
    Info: Save the configuration successfully.
    <router1>save
    Warning: The current configuration will be written to the device.
    Are you sure to continue? [Y/N]:Y
    Now saving the current configuration to the slot 17
    Info: Save the configuration successfully.

Typed: `save`, answered `N`. The prompt returns with no message.

    <switch1>save
    Warning: The current configuration will be written to the device. Continue? [Y/N]:N
    <switch1>
    <router1>save
    Warning: The current configuration will be written to the device.
    Are you sure to continue? [Y/N]:N
    <router1>

### Questions and errors

`return` with uncommitted lines asks a question. The wording differs between the two devices:

| Device | Question |
|---|---|
| CE | `Warning: Uncommitted configurations found. Are you sure to commit them before exiting? [Y(yes)/N(no)/C(cancel)]:` |
| NE | `Warning: Uncommitted configurations found, commit them before exiting? [Y(yes)/N(no)/C(cancel)]:` |

No space or line end follows the colon.

| Answer | Seen on | What happened |
|---|---|---|
| `C` | both | the view and its `*` prompt returned |
| `N` | both | the user view, with no message; the candidate was not read back afterwards |
| `Y` | NE | the user view, with no message; the commit list then held one entry |

    [*switch1-LoopBack199]return
    Warning: Uncommitted configurations found. Are you sure to commit them before exiting? [Y(yes)/N(no)/C(cancel)]:C
    [*switch1-LoopBack199]
    [*switch1-LoopBack198]return
    Warning: Uncommitted configurations found. Are you sure to commit them before exiting? [Y(yes)/N(no)/C(cancel)]:N
    <switch1>
    [*router1-LoopBack199]return
    Warning: Uncommitted configurations found, commit them before exiting? [Y(yes)/N(no)/C(cancel)]:Y
    <router1>

The question on `quit` was not recorded.

Typed: `quit` in the user view (both). It ends the console session.

    <switch1>quit
    Info: The max number of VTY users is 5, and the number of current VTY users on line is 0.
    Info: The connenction is interrupted!

The device's spelling is `connenction`.

## Scenarios: VRP 5

The AR router, in two sessions. The SSH client of the console server showed the host key and asked for the password; those lines are the
client's, not the device's.

### Log in and setup

    AR1000v's SSH host key is SHA256:<redacted> (ecdsa-sha2-nistp256)
    login as: admin
    admin@router1's password:

The device then printed this block, with blanks at the line ends, before its first prompt:

      -----------------------------------------------------------------------------
      User last login information:
      -----------------------------------------------------------------------------
      Access Type: Serial
      IP-Address : --
      Time       : 2017-01-01 00:00:48+00:00
      -----------------------------------------------------------------------------
    <router1>

The second session showed `Access Type: SSH` and the client's address:

      Access Type: SSH
      IP-Address : 192.0.2.58

Typed: `screen-length 0 temporary`

    <router1>screen-length 0 temporary
    Info: The configuration takes effect on the current user terminal interface only.

### Prompts

| Prompt | View |
|---|---|
| `<router1>` | user view |
| `[router1]` | system view |
| `[router1-GigabitEthernet0/0/1]`, `[router1-LoopBack99]` | interface view |

- The system view has no `~` or `*` mark, unlike VRP 8.
- `system-view` answers `Enter system view, return user view with Ctrl+Z.`, another wording than VRP 8.
- `quit` went from an interface view to the system view, and `return` to the user view. `return` asked nothing, also
  after `interface LoopBack 99` and after `undo interface LoopBack 99`.

### Terminal behaviour

- Output lines and command echoes end in `CR LF`.
- Line editing showed `ESC[1D` with a space to rub out, `ESC[nD` and `ESC[nC`, `ESC[1A` with `ESC[79C` or `ESC[78C` past
  column 80, and `BEL`.
- The first session typed `screen-length 0 temporary` at once and showed no pager line. The second did not, and long
  output stopped at `  ---- More ----`.
- The pager line was rubbed out with `ESC[42D`, 42 spaces, `ESC[42D` (VRP 8: 16). The next text followed on the same
  line. Where the output was not continued, the prompt followed the erase bytes.
- After `screen-length 10 temporary`, `display current-configuration` paused after every 10 lines.

Typed: `display interface GigabitEthernet0/0/1` before any `screen-length`. The pager stopped behind the last line.

        Input bandwidth utilization threshold : 100.00%
        Output bandwidth utilization threshold: 100.00%
        Input bandwidth utilization  : --
        Output bandwidth utilization : --
      ---- More ----

Typed: `screen-length 10 temporary`, `display current-configuration`; the output was left at the second pause

    <router1>screen-length 10 temporary
    Info: The configuration takes effect on the current user terminal interface only.
    <router1>display current-configuration
    [V300R022C00SPC100]
    #
    ipv6
    #
    authentication-profile name default_authen_profile
    authentication-profile name dot1x_authen_profile
    authentication-profile name dot1xmac_authen_profile
    authentication-profile name mac_authen_profile
    authentication-profile name multi_authen_profile
    authentication-profile name portal_authen_profile
      ---- More ----
    #
    dhcp enable
    #
    radius-server template default
    #
    pki realm default
     certificate-check none
    #
    ssl policy default_policy type server
     pki-realm default
      ---- More ----

### Show commands

Typed: `display version`

    <router1>display version
    Huawei Versatile Routing Platform Software
    VRP (R) software, Version 5.170 (AR1000V V300R022C00SPC100)
    Copyright (C) 2011-2022 HUAWEI TECH CO., LTD
    Huawei AR1000V Router uptime is 0 week, 0 day, 0 hour, 22 minutes

    MPU 0(Master) : uptime is 0 week, 0 day, 0 hour, 22 minutes
    SDRAM Memory Size    : 8192    M bytes
    MPU version information :
    1. PCB      Version  : AR01SRU0B VER.A
    2. MAB      Version  : 0
    3. Board    Type     : AR1000V
    4. BootROM  Version  : 0

Typed: `display clock`. The time zone line differs from VRP 8.

    <router1>display clock
    2017-01-01 00:34:38
    Sunday
    Time Zone(Default Zone Name) : UTC+00:00

Typed: `display ip interface brief`, in the system view

    [router1]display ip interface brief
    *down: administratively down
    ^down: standby
    (l): loopback
    (s): spoofing
    (E): E-Trunk down
    The number of interface that is UP in Physical is 8
    The number of interface that is DOWN in Physical is 0
    The number of interface that is UP in Protocol is 2
    The number of interface that is DOWN in Protocol is 6

    Interface                         IP Address/Mask      Physical   Protocol
    GigabitEthernet0/0/0              192.0.2.55/24     up         up
    GigabitEthernet0/0/1              unassigned           up         down
    GigabitEthernet0/0/2              unassigned           up         down
    GigabitEthernet0/0/3              unassigned           up         down
    GigabitEthernet0/0/4              unassigned           up         down
    GigabitEthernet0/0/5              unassigned           up         down
    GigabitEthernet0/0/6              unassigned           up         down
    NULL0                             unassigned           up         up(s)

Typed: `display interface brief`

    <router1>display interface brief
    PHY: Physical
    *down: administratively down
    (l): loopback
    (s): spoofing
    (b): BFD down
    ^down: standby
    (e): ETHOAM down
    (v): VirtualPort
    InUti/OutUti: input utility/output utility
    Interface                   PHY   Protocol  InUti OutUti   inErrors  outErrors
    GigabitEthernet0/0/0        up    up           --     --          0          0
    GigabitEthernet0/0/1        up    down         --     --          0          0
    GigabitEthernet0/0/2        up    down         --     --          0          0
    GigabitEthernet0/0/3        up    down         --     --          0          0
    GigabitEthernet0/0/4        up    down         --     --          0          0
    GigabitEthernet0/0/5        up    down         --     --          0          0
    GigabitEthernet0/0/6(v)     up    down         --     --          0          0
    NULL0                       up    up(s)        --     --          0          0

Typed: `display interface GigabitEthernet0/0/1`

    <router1>display interface GigabitEthernet0/0/1
    GigabitEthernet0/0/1 current state : UP
    Line protocol current state : DOWN
    Description:HUAWEI, AR Series, GigabitEthernet0/0/1 Interface
    Route Port,The Maximum Transmit Unit is 1500
    Internet protocol processing : disabled
    IP Sending Frames' Format is PKTFMT_ETHNT_2, Hardware address is 0000-5e00-5303
    Last physical up time   : 2017-01-01 00:00:26
    Last physical down time : 2017-01-01 00:00:13
    Current system time: 2017-01-01 00:24:38
    Last 300 seconds input rate 0 bits/sec, 0 packets/sec
    Last 300 seconds output rate 176 bits/sec, 0 packets/sec
    Input peak rate 0 bits/sec,Record time: -
    Output peak rate 936 bits/sec,Record time: 2017-01-01 00:03:45

    Input:  0 packets, 0 bytes
      Discard:                  0,  Total Error:                 0

    Output:  104 packets, 30610 bytes
      Discard:                  0,  Total Error:                 0

        Input bandwidth utilization threshold : 100.00%
        Output bandwidth utilization threshold: 100.00%
        Input bandwidth utilization  : --
        Output bandwidth utilization : --

Typed: `display current-configuration`. The first line of the output is the release in square brackets,
`[V300R022C00SPC100]`, which has the same form as a system-view prompt `[name]`. A reader that takes any bracketed line
for a prompt stops there.

    <router1>display current-configuration
    [V300R022C00SPC100]
    #
    ipv6
    #
    authentication-profile name default_authen_profile
    authentication-profile name dot1x_authen_profile
    authentication-profile name dot1xmac_authen_profile
    authentication-profile name mac_authen_profile
    authentication-profile name multi_authen_profile
    authentication-profile name portal_authen_profile
    #
    dhcp enable
    #
    radius-server template default
    #
    pki realm default
     certificate-check none
    #
    ssl policy default_policy type server
     pki-realm default
    [...]
    aaa
     authentication-scheme default
      authentication-mode local
     authentication-scheme radius
      authentication-mode radius
     authorization-scheme default
      authorization-mode local
     accounting-scheme default
      accounting-mode none
     local-aaa-user password policy administrator
     domain default
      authentication-scheme default
      accounting-scheme default
      radius-server default
     domain default_admin
      authentication-scheme default
      accounting-scheme default
     local-user admin password irreversible-cipher <redacted>
     local-user admin privilege level 15
     local-user admin service-type ssh
    [...]
    interface GigabitEthernet0/0/0
     ipv6 enable
     ipv6 address auto link-local
     ipv6 address auto global default
     ip address dhcp-alloc
     ipv6 address auto dhcp
    #
    [...]
    interface GigabitEthernet0/0/6
     description VirtualPort
     ipv6 enable
     ipv6 address auto link-local
     ipv6 address auto global default
     ip address dhcp-alloc
     ipv6 address auto dhcp
    #
    interface NULL0
    #
    undo icmp name timestamp-request receive
    #
     snmp-agent local-engineid <redacted>
     snmp-agent trap enable
    #
     ssh user admin authentication-type password
     stelnet server enable
     ssh server permit interface GigabitEthernet0/0/0
    #
    fib regularly-refresh disable
    #
    user-interface con 0
     authentication-mode aaa
    user-interface vty 0 4
     authentication-mode aaa
     user privilege level 15
     protocol inbound ssh
    #
    [...]
     ms-channel

    #
    return

Typed: `display saved-configuration`, on a router that had not been saved

    <router1>display saved-configuration
      Info: There is no correct configuration file

Typed: `display interface description GigabitEthernet0/0/2`, in an interface view

    [router1-LoopBack99]display interface description GigabitEthernet0/0/2
    PHY: Physical
    *down: administratively down
    (l): loopback
    (s): spoofing
    (b): BFD down
    ^down: standby
    (e): ETHOAM down
    (v): VirtualPort
    Interface                     PHY     Protocol Description
    GE0/0/2                       up      down     HUAWEI, AR Series, GigabitEtherne
                                                   t0/0/2 Interface

Typed: `display logbuffer | include GigabitEthernet0/0/2`, and the same for `GigabitEthernet0/0/1`

    [router1-LoopBack99]display logbuffer | include GigabitEthernet0/0/2
    Logging buffer configuration and contents: enabled
    Allowed max buffer size: 1024
    Actual buffer size: 512
    Channel number: 4, Channel name: logbuffer
    Dropped messages: 0
    Overwritten messages: 0
    Current messages: 19

    Jan  1 2017 00:03:53+00:00 router1 %%01IFNET/4/LINK_STATE(l)[5]:The line protocol IPv6 on the interface GigabitEthernet0/0/2 has entered the UP state.
    Jan  1 2017 00:00:26+00:00 router1 %%01IFPDT/4/IF_STATE(l)[14]:Interface GigabitEthernet0/0/2 has turned into UP state.

### Rejected commands

The form is that of VRP 8: a caret, then an `Error:` line. Only `Unrecognized command` was seen on this router.

    <router1>bogus
            ^
    Error: Unrecognized command found at '^' position.
    [router1-LoopBack99]display interface NoSuch0/0/9
                                         ^
    Error: Unrecognized command found at '^' position.

A port that does not exist got this error on VRP 5, not `Wrong parameter` as on VRP 8:

    <router1>display interface GigabitEthernet9/9/99
                              ^
    Error: Unrecognized command found at '^' position.

The same error answered `bogus` in an interface view, `display lldp neighbor interface GigabitEthernet0/0/2`,
`display transceiver interface GigabitEthernet0/0/2 verbose` and
`display poe power-state interface GigabitEthernet0/0/2`.

### Configuration and save

Typed: `interface GigabitEthernet0/0/1`, `quit`, `interface GigabitEthernet0/0/1`, `return`

    [router1]interface GigabitEthernet0/0/1
    [router1-GigabitEthernet0/0/1]quit
    [router1]interface GigabitEthernet0/0/1
    [router1-GigabitEthernet0/0/1]return
    <router1>

Typed: `interface LoopBack 99`, `quit`, `undo interface LoopBack 99`, `return`

    [router1]interface LoopBack 99
    [router1-LoopBack99]quit
    [router1]undo interface LoopBack 99
    Info: This operation may take a few seconds. Please wait for a moment...succeeded.
    [router1]return
    <router1>

`commit` was not typed, and no line asked for one.

Typed: `interface GigabitEthernet0/0/6`, `description nt-capture`, `display this`

    [router1]interface GigabitEthernet0/0/6
    [router1-GigabitEthernet0/0/6]description nt-capture
    [router1-GigabitEthernet0/0/6]display this
    [V300R022C00SPC100]
    #
    interface GigabitEthernet0/0/6
     description nt-capture
     ipv6 enable
     ipv6 address auto link-local
     ipv6 address auto global default
     ip address dhcp-alloc
     ipv6 address auto dhcp
    #
      ---- More ----
    return

`display this` also begins with the bracketed version line. The pager (10 lines a page at this point) stopped before
the closing `return`.

Typed: `shutdown`, `undo shutdown`, `undo description`, `quit`, `return`. None of them printed a line, and the interface
was not read back afterwards.

    [router1-GigabitEthernet0/0/6]shutdown
    [router1-GigabitEthernet0/0/6]undo shutdown
    [router1-GigabitEthernet0/0/6]undo description
    [router1-GigabitEthernet0/0/6]quit
    [router1]return
    <router1>

Typed: `save`, answered `Y`. The lines after the question start with two spaces.

    <router1>save
     Warning: The current configuration will be written to the device.
     Are you sure to continue?[Y/N]:Y
      It will take several minutes to save configuration file, please wait..........
      Configuration file had been saved successfully
      Note: The configuration file will take effect after being activated
    <router1>

Typed: `save`, answered `n`. The question has a leading space and no space before `[Y/N]`.

    <router1>save
     Warning: The current configuration will be written to the device.
     Are you sure to continue?[Y/N]:n
    <router1>

### Questions and errors

Typed: `quit` in the user view. It ends the session; the line about the closed session is the console server's.

    <router1>quit

      Info:Configuration console exit, please retry to log on

## Not recorded

- The login and password prompts that a device prints itself, a failed login, the SSH login questions of a device and any
  login over Telnet. VRP 8 over SSH.
- VRP 8: `quit` with uncommitted lines, `commit label`, `commit trial`, and a commit that the device refuses for its
  content.
- VRP 5: the keys pressed at the pager, a log message about a shutdown, `display saved-configuration` after the save,
  `commit`, and the AAA and console setup.
- The `HRP_M` and `HRP_S` prompts, an enable or privilege change, file transfer, and a log message that arrives while a
  line is typed.
- Hardware devices and any other release.
