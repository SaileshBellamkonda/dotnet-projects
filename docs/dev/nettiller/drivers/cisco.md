# NetTiller — Cisco driver

## Scope

The Cisco package (`src/nettiller/Drivers/Cisco`) has four platforms: IOS and IOS XE, ASA, IOS XR and NX-OS.

| Platform | Release of the recording | How it was checked |
|---|---|---|
| IOS XE | 17.15.01a, a virtual router (C8000V) in a lab | typed on a console and recorded |
| ASA | 9.22(1)1, a virtual firewall (ASAv) in a lab | typed on a console and recorded |
| IOS XR | 25.3.1, a container router (XRd) | typed over SSH and recorded |
| NX-OS | 7.3(0)D1(1), a virtual switch (NX-OSv) in a lab | typed on a console and recorded |

A statement on this page that is not under a "Scenarios" heading comes from a reference, not from a device.

## References

| URL | What it documents | Source |
|---|---|---|
| <https://www.cisco.com/c/en/us/support/docs/ios-nx-os-software/ios-software-releases-121-mainline/46960-config-telnet.pdf> | Telnet login of IOS, `Password required, but none set` | vendor documentation |
| <https://www.cisco.com/c/en/us/td/docs/security/asa/asa-cli-reference/I-R/asa-command-ref-I-R/m_log-lz.html> | the ASA `login` command | vendor documentation |
| <https://www.cisco.com/c/en/us/td/docs/security/asa/asa919/configuration/general/asa-919-general-config/admin-management.html> | the ASA login and privilege level | vendor documentation |
| <https://www.cisco.com/c/en/us/td/docs/security/asa/asa-cli-reference/S/asa-command-ref-S/m_show_u-show_z.html> | the ASA `show version` | vendor documentation |
| <https://www.cisco.com/c/en/us/td/docs/iosxr/cisco8000/system-management/b-system-management/m-conf-mgmt-commands.html> | the IOS XR `commit` options | vendor documentation |
| <https://www.cisco.com/c/en/us/td/docs/iosxr/asr9000/general-administration/command/b-general-administration-command-ios-xr-asr9000/m_yr_conf.html> | IOS XR configuration commands | vendor documentation |
| <https://community.cisco.com/t5/service-providers-knowledge-base/xr-configuration-auto-backup/ta-p/3162049> | the IOS XR question for a large configuration | community post |
| <https://www.cisco.com/c/en/us/td/docs/switches/datacenter/nexus9000/sw/6-x/command_reference/config_612I22/b_n9k_command_ref/b_n9k_command_ref_chapter_010110.html> | NX-OS `terminal length` and `terminal width` | vendor documentation |
| <https://www.cisco.com/c/en/us/td/docs/dcn/nx-os/nexus9000/103x/configuration/fundamentals/cisco-nexus-9000-nx-os-fundamentals-configuration-guide-103x/m-using-nnxos-setup-utility.html> | the NX-OS setup dialog | vendor documentation |

## Scenarios: IOS XE 17.15.01a

### Log in and setup

The recording reaches the router through a lab console server. The login is in the user mode, without a secret.

Typed: `show version`, then `terminal length 0`, `terminal width ?`, `terminal width 511`

    router1>
    router1>show version
    Cisco IOS XE Software, Version 17.15.01a
    Cisco IOS Software [IOSXE], Virtual XE Software (X86_64_LINUX_IOSD-UNIVERSALK9-M), Version 17.15.1a, RELEASE SOFTWARE (fc1)
    [...]
    router1>terminal length 0
    router1>terminal width ?
      <0-512>  Number of characters on a screen line

    router1>terminal width 511

Typed: `enable`, without a secret and then with one

    router1>disable
    router1>enable
    router1#configure terminal
    [...]
    router1(config)#enable secret <redacted>
    router1(config)#end
    router1#disable
    [...]
    router1>enable
    Password:
    router1#disable
    [...]
    router1>enable
    Password: 
    router1#show file systems

### Show commands

Typed: `show file systems`

    router1#show file systems
    File Systems:

           Size(b)       Free(b)      Type  Flags  Prefixes
                 -             -    opaque     rw   system:
                 -             -    opaque     rw   tmpsys:
    *   5173313536    3980304384      disk     rw   bootflash: flash: crashinfo:
        2000285696    1865945088      disk     ro   webui:
                 -             -   network     rw   tftp:
                 -             -    opaque     rw   null:
                 -             -    opaque     ro   tar:
          33554432      33543803     nvram     rw   nvram:
                 -             -    opaque     wo   syslog:
                 -             -   network     rw   rcp:
                 -             -   network     rw   http:
                 -             -   network     rw   ftp:
                 -             -   network     rw   scp:
                 -             -   network     rw   sftp:
                 -             -   network     rw   https:
                 -             -    opaque     ro   cns:

Typed: `dir flash:`

    router1#dir flash:
    Directory of bootflash:/

    30      drwx             4096  Dec 13 2026 19:27:21 +00:00  tracelogs
    86      -rw-              927  Dec 13 2026 19:23:03 +00:00  cvac.log
    [...]
    13      -rw-         11310156  Aug 22 2024 04:58:09 +00:00  c8000v-firmware_ngwic_t1e1.17.15.01a.SPA.pkg
    16      -rw-          2933832  Aug 22 2024 04:58:09 +00:00  c8000v-firmware_nim_ge.17.15.01a.SPA.pkg
    14      -rw-         12928076  Aug 22 2024 04:58:09 +00:00  c8000v-firmware_nim_async.17.15.01a.SPA.pkg

    5173313536 bytes total (3980304384 bytes free)

Typed: `dir flash:nosuchfile`

    router1#dir flash:nosuchfile
    %Error opening bootflash:/nosuchfile (No such file or directory)

Typed: `show interfaces description`, `show interfaces Gi1`

    router1>show interfaces description
    Interface                      Status         Protocol Description
    Gi1                            admin down     down
    Gi2                            admin down     down
    Gi3                            admin down     down
    Gi4                            admin down     down
    router1>show interfaces Gi1
    GigabitEthernet1 is administratively down, line protocol is down
      Hardware is vNIC, address is 0000.5e00.530d (bia 0000.5e00.530d)
    [...]
         0 output buffer failures, 0 output buffers swapped out

### Rejected commands

Typed: `show bogus`, `show`, `c`

    router1>show bogus
                               ^
    % Invalid input detected at '^' marker.

    router1>show
    % Type "show ?" for a list of subcommands
    router1>c
    % Ambiguous command:  "c"

Typed: `show file systems` in the user mode

    router1>show file systems
                              ^
    % Invalid input detected at '^' marker.

Typed: `interface` in configuration mode

    router1#configure terminal
    Enter configuration commands, one per line.  End with CNTL/Z.
    router1(config)#interface
    % Incomplete command.

Typed: `show lldp neighbors Gi1 detail`, `show cdp neighbors Gi1 detail`, `show power inline Gi1 detail`

    router1>show lldp neighbors Gi1 detail
    % LLDP is not enabled
    router1>show cdp neighbors Gi1 detail
    % CDP is not enabled
    [...]
    router1>show power inline Gi1 detail
    Interface Gi1: inline power not supported

### Configuration and save or commit

Typed: `copy running-config flash:nt-test.cfg`, `verify /md5 flash:nt-test.cfg`

    router1#copy running-config flash:nt-test.cfg
    Destination filename [nt-test.cfg]?
    5464 bytes copied in 0.197 secs (27736 bytes/sec)
    router1#verify /md5 flash:nt-test.cfg
    .Done!
    verify /md5 (bootflash:nt-test.cfg) = <redacted>

Typed: `write memory` while a log message arrives, then `copy running-config startup-config`

A log message can print inside the line that is being typed (the recorded line reads `writ`, the message, `e memory`).

    router1#writ
    *Dec 13 19:29:49.796: %SYS-5-CONFIG_I: Configured from console by consolee memory
    Building configuration...
    [OK]
    router1#
    *Dec 13 19:29:55.132: %SYS-6-PRIVCFG_ENCRYPT_SUCCESS: Successfully encrypted private config file
    router1#copy running-config startup-config
    Destination filename [startup-config]?
    Building configuration...
    [OK]
    router1#
    *Dec 13 19:30:16.972: %SYS-6-PRIVCFG_ENCRYPT_SUCCESS: Successfully encrypted private config filedelete /force flash:nt-test.cfg

Typed: `write erase`, `reload`

    router1#write erase
    ************************************************************************************************************
    Erasing Nvram will not clear license trust code.
    ************************************************************************************************************
    Erasing the nvram filesystem will remove all configuration files! Continue? [confirm]
    [OK]
    Erase of nvram: complete
    router1#
    *Dec 13 19:35:22.237: %SYS-7-NV_BLOCK_INIT: Initialized the geometry of nvramreload

    System configuration has been modified. Save? [yes/no]: no
    Proceed with reload? [confirm]

    *Dec 13 19:35:35.825: %SYS-5-RELOAD: Reload requested by console. Reload Reason: Reload Command.Dec 13 19:35:41.330: %PMAN-5-EXITACTION: R0/0: pvp: Process manager is exiting: process exit with reload chassis code

### Questions and errors

The router printed the following after `exit`.

    router1 con0 is now available
    [...]
    Press RETURN to get started.

Typed: `show running-config` in the user mode

    router1>show running-config
                              ^
    % Invalid input detected at '^' marker.

## Scenarios: ASA 9.22(1)1

### Log in and setup

Typed: `enable`, `disable`, `show version`

    router1> enable
    Password: ********
    router1# disable
    router1> show version

    Cisco Adaptive Security Appliance Software Version 9.22(1)1
    SSP Operating System Version 2.16(0.128)
    [...]
    router1 up 17 mins 11 secs

Typed: `terminal pager 0` and `terminal width 511` in the user mode

    router1> terminal pager 0
                          ^
    ERROR: % Invalid input detected at '^' marker.
    router1> terminal width 511
                          ^
    ERROR: % Invalid input detected at '^' marker.

Typed: `terminal pager 0`, `terminal width 511`, `terminal ?` in privileged mode. The width is refused.

    router1> enable
    Password: ********
    router1# terminal pager 0
    router1# terminal width 511
                                  ^
    ERROR: % Invalid input detected at '^' marker.
    router1# terminal ?

      interactive  enable '?' as help
      monitor      Syslog monitor
      no           Turn off syslogging to this terminal
      pager        Control page length for pagination. The page length set here is
                   not saved to configuration.

Typed: `configure terminal`, `terminal width 511`. The width is accepted in configuration mode.

    router1# configure terminal
    router1(config)# terminal width 80
    router1(config)# terminal width 511
    router1(config)# end

### Show commands

Without `terminal pager 0` the firewall pauses with `<--- More --->`.

Typed: `show version`

    ASAv Platform License State: Unlicensed
    <--- More --->              No active entitlement: no feature tier and no throughput level configured
    <--- More --->              Firewall throughput limited to 100 Kbps

    [...]
    Serial Number: <redacted>
    <--- More --->
    Image type          : Release
    Key version         : A

    Configuration has not been modified since last system restart.

Typed: `show curpriv`

    router1> show curpriv
    Username : enable_1
    Current privilege level : 1
    Current Mode/s : P_UNPR

Typed: `show interface ip brief`

    router1# show interface ip brief
    Interface                  IP-Address      OK? Method Status                Protocol
    GigabitEthernet0/0         unassigned      YES unset  administratively down up
    Internal-Data0/0           192.0.2.38     YES unset  up                    up
    Management0/0              unassigned      YES unset  administratively down up

Typed: `show running-config`

    router1# show running-config
    : Saved

    :
    : Serial Number: <redacted>
    [...]
    :
    ASA Version 9.22(1)1
    !
    hostname router1
    enable password ***** pbkdf2
    [...]
    Cryptochecksum:<redacted>
    : end

### Rejected commands

Typed: `show bogus`, `changeto context ?`

    router1# show bogus
                                ^
    ERROR: % Invalid input detected at '^' marker.
    [...]
    router1# changeto context ?
    ERROR: % Unrecognized command

### Configuration and save or commit

Typed: `write mem`

    router1# write mem
    Building configuration...
    Cryptochecksum: <redacted>

    10455 bytes copied in 0.60 secs
    [OK]

### Questions and errors

Typed: `quit`, then a new login

    router1> quit

    Logoff

    User enable_1 logged in to router1
    Logins over the last 1 days: 8.  Last login: 19:23:44 UTC Dec 13 2026 from console
    Failed logins since the last login: 0.
    Type help or '?' for a list of available commands.
    router1> ?

## Scenarios: IOS XR 25.3.1

### Log in and setup

The server asks for the password with keyboard-interactive prompts. The recording shows
`Access denied` and a second round of questions before the login succeeds.

    login as: admin
    Keyboard-interactive authentication prompts from server:
    | Password:
    End of keyboard-interactive prompts from server
    Access denied
    Keyboard-interactive authentication prompts from server:
    | Password:
    End of keyboard-interactive prompts from server
    Last login: Mon Dec 14 05:12:13 2026 from 192.0.2.39
    [...]
    RP/0/RP0/CPU0:router1#configure

Typed: `terminal length 0`, `terminal width 511`, `admin`, `exit`

    RP/0/RP0/CPU0:router1#terminal length 0
    Mon Dec 14 05:12:28.986 UTC
    RP/0/RP0/CPU0:router1#terminal width 511
    Mon Dec 14 05:12:34.403 UTC
    RP/0/RP0/CPU0:router1#admin
    Mon Dec 14 05:12:37.410 UTC
    WARNING: Admin mode has been deprecated. Please consult the Command Line Interface Guide.
    RP/0/RP0/CPU0:router1#exit

### Show commands

Typed: `show version`

    RP/0/RP0/CPU0:router1#show version
    Mon Dec 14 05:12:23.237 UTC
    Cisco IOS XR Software, Version 25.3.1 LNT
    Copyright (c) 2013-2025 by Cisco Systems, Inc.

    Build Information:
    [...]
    cisco XRd Control Plane
    cisco XRd-CP-C-01 processor with 24GB of memory
    router1 uptime is 2 minutes
    XRd Control Plane Container

Typed: `show running-config`

    RP/0/RP0/CPU0:router1#show running-config
    Mon Dec 14 05:21:00.841 UTC
    !! Building configuration...
    !! IOS XR Configuration 25.3.1
    !! Last configuration change at Mon Dec 14 05:20:47 2026 by admin
    !
    hostname router1
    logging console debugging
    logging monitor debugging
    username admin
     group root-lr
     group cisco-support
     secret 10 <redacted>
    [...]
    interface Loopback0
     ipv4 address 192.0.2.40 255.255.255.255
    !
    interface Loopback99
     description nt-test-4
    !
    interface MgmtEth0/RP0/CPU0/0
    [...]
    end

Typed: `show interfaces description`

    RP/0/RP0/CPU0:router1#show interfaces description
    Mon Dec 14 05:21:08.791 UTC

    Interface          Status      Protocol    Description
    --------------------------------------------------------------------------------
    Lo0                up          up
    Lo99               up          up          nt-test-4
    Nu0                up          up
    srte_c_100_e       up          up
    Mg0/RP0/CPU0/0     up          up
    Gi0/0/0/0          up          up
    Gi0/0/0/1          up          up
    Gi0/0/0/2          up          up

### Rejected commands

Typed: `end` in the exec mode, `commit replace` in the exec mode

    RP/0/RP0/CPU0:router1#end
                                                                 ^
    % Invalid input detected at '^' marker.
    [...]
    RP/0/RP0/CPU0:router1#commit replace
                          ^
    % Invalid input detected at '^' marker.

Typed: `show lldp neighbors Gi0/0/0/0 detail`, `show cdp neighbors Gi/0/0/0/0 detail`

    RP/0/RP0/CPU0:router1#show lldp neighbors Gi0/0/0/0 detail
    Mon Dec 14 05:21:57.121 UTC
    % LLDP is not enabled
    RP/0/RP0/CPU0:router1#show cdp neighbors Gi/0/0/0/0 detail
                                             ^
    % Invalid input detected at '^' marker.
    RP/0/RP0/CPU0:router1#show cdp neighbors Gi
    Mon Dec 14 05:22:25.049 UTC
    % CDP is not enabled

### Configuration and save or commit

Typed: `commit ?` in configuration mode

    RP/0/RP0/CPU0:router1(config)#commit ?
      best-effort          Commit the configuration changes via best-effort operatio
    n
      comment              Assign a comment to this commit
      confirmed            Rollback this commit unless there is a confirming commit
      force                Override the memory checks
      label                Assign a label to this commit
      replace              Replace the contents of running configuration
      save-running         Save running configuration to a file
      script-verification  Precommit script options
      show-error           Displays commit failures immediately
      <cr>                 Commit the configuration changes via pseudo-atomic operat
    ion

Typed: `commit`, then `commit confirmed 60`, then `commit` to confirm it

    RP/0/RP0/CPU0:router1(config-if)#commit
    Mon Dec 14 05:17:54.934 UTC
    RP/0/RP0/CPU0:router1(config-if)#description nt-test-2
    RP/0/RP0/CPU0:router1(config-if)#commit confirmed 60
    Mon Dec 14 05:18:12.782 UTC
    RP/0/RP0/CPU0:router1(config-if)#commit
    Mon Dec 14 05:18:18.486 UTC

    % Confirming commit for trial session.

Typed: `commit replace`, answered `no`

    RP/0/RP0/CPU0:router1(config)#commit replace
    Mon Dec 14 05:20:22.143 UTC

    This commit will replace or remove the entire running configuration. This
    operation can be service affecting.
    Do you wish to proceed? [no]: no

Typed: `commit label np1 comment test`

    RP/0/RP0/CPU0:router1(config-if)#commit label np1 comment test
    Mon Dec 14 05:20:47.363 UTC

A commit that the router refuses, typed in a BGP configuration:

    RP/0/RP0/CPU0:router1(config-bgp-nbr-af)#route-policy NT-NOPE in
    RP/0/RP0/CPU0:router1(config-bgp-nbr-af)#commit
    Mon Dec 14 05:27:08.267 UTC

    % Failed to commit one or more configuration items during a pseudo-atomic operation. All changes made have been reverted. Please issue 'show configuration failed [inheritance]' from this session to view the errors

Typed: `show configuration failed`

    RP/0/RP0/CPU0:router1(config-bgp-nbr-af)#show configuration failed
    Mon Dec 14 05:27:16.461 UTC
    !! SEMANTIC ERRORS: This configuration was rejected by
    !! the system due to semantic errors. The individual
    !! errors with each failed configuration command can be
    !! found below.

    router bgp 100
     neighbor 192.0.2.1
      address-family ipv4 unicast
    !!% 'BGP' detected the 'warning' condition 'The address family has not been initialized'
       route-policy NT-NOPE in
    !!% Could not find entry in list: Policy [NT-NOPE] must be defined before it can be attached.
      !
     !
    !
    end

### Questions and errors

Typed: `exit` with uncommitted changes, answered `no`; `end` with uncommitted changes, answered `cancel`

    RP/0/RP0/CPU0:router1(config-if)#root
    RP/0/RP0/CPU0:router1(config)#exit
    Uncommitted changes found, commit them before exiting(yes/no/cancel)? [cancel]:no
    [...]
    RP/0/RP0/CPU0:router1(config-if)#description nt-test-3
    RP/0/RP0/CPU0:router1(config-if)#end
    Uncommitted changes found, commit them before exiting(yes/no/cancel)? [cancel]:cancel
    RP/0/RP0/CPU0:router1(config)#abort

Two sessions configure at once. The second session sees the first one:

    RP/0/RP0/CPU0:router1(config)#configure
    Mon Dec 14 05:15:39.445 UTC
    Current Configuration Session  Line       User     Date                     Lock
    <redacted>     vty1       admin    Mon Dec 14 05:15:31 2026

A commit after another session committed, answered `no`:

    RP/0/RP0/CPU0:router1#commit
    Mon Dec 14 05:16:24.350 UTC

    One or more commits have occurred from other
    configuration sessions since this session started
    or since the last commit was made from this session.
    You can use the 'show configuration commit changes'
    command to browse the changes.
    Do you wish to proceed with this commit anyway? [no]: no
    RP/0/RP0/CPU0:router1(config-if)#abort

## Scenarios: NX-OS 7.3(0)D1(1)

The switch is a virtual NX-OSv, reached through a lab console server and not over SSH. In the recording the echo of a
typed command ends with `CR CR LF` and other lines with `CR LF`, and either can have one more `CR` behind it.

### Log in and setup

Typed: `terminal length 0`, `terminal width 511`, after the login as `admin`

     login: admin
    Password: 
    [...]
    Cisco NX-OS Software
    Copyright (c) 2002-2016, Cisco Systems, Inc. All rights reserved.
    [...]
    switch# terminal length 0
    switch# terminal width 511

Typed: `configure terminal`, `hostname` with a name of 38 characters (replaced here by `switch1`). The prompt held the
whole name.

    switch# configure terminal
    Enter configuration commands, one per line.  End with CNTL/Z.
    switch(config)# hostname switch1
    Note: Using a long VDC name (>32 characters) is supported in this release but is not supported if downgraded to release 7.2 or earlier.

    switch1(config)#

### Show commands

Typed: `show version`

    switch# show version
    Cisco Nexus Operating System (NX-OS) Software
    TAC support: http://www.cisco.com/tac
    [...]
    NX-OSv is a demo version of the Nexus Operating System

    Software
      loader:    version N/A
      kickstart: version 7.3(0)D1(1)
      system:    version 7.3(0)D1(1)
    [...]
      Processor Board ID <redacted>

      Device name: switch
    [...]

Typed: `show running-config`

    switch# show running-config

    !Command: show running-config
    !Time: Mon Dec 14 16:58:03 2026

    version 7.3(0)D1(1)
    power redundancy-mode redundant
    [...]
    username admin password 5 <redacted>  role network-admin
    [...]
    interface Ethernet2/1
      shutdown
      no switchport
      mac-address 00:00:5e:00:53:0f
    [...]

Typed: `show interface status`, `show interface Eth2/1`

    switch# show interface status

    --------------------------------------------------------------------------------
    Port             Name            Status    Vlan      Duplex  Speed   Type
    --------------------------------------------------------------------------------
    mgmt0            --              connected routed    full    a-1000  --
    Eth2/1           --              disabled  routed    auto    auto
    [...]
    switch# show interface Eth2/1
    Ethernet2/1 is down (Administratively down)
    admin state is down, Dedicated Interface
      Hardware:  Ethernet, address: 00:00:5e:00:53:0f (bia 00:00:5e:00:53:11)
    [...]

Typed: `show cdp neighbors interface Eth2/1 detail`, `show interface Eth2/1 transceiver details`

    switch# show cdp neighbors interface Eth2/1 detail
    Note: CDP Neighbor entry not found
    [...]
    switch# show interface Eth2/1 transceiver details
    Ethernet2/1
        transceiver is not applicable

### Rejected commands

Typed: `show bogus`, `bogus` and `q` in configuration mode, `show lldp neighbors interface Eth2/1 detail`

    switch# show bogus
                   ^
    % Invalid command at '^' marker.
    [...]
    switch1(config)# bogus
                                                      ^
    % Invalid command at '^' marker.
    [...]
    switch1(config)# q
                                                     ^
    % Incomplete command at '^' marker.
    [...]
    switch# show lldp neighbors interface Eth2/1 detail
                  ^
    % Invalid command at '^' marker.

Typed: `interface ethernet1/1`, an interface that the switch does not have. The answer has no percent sign; the driver
reads a configuration reply line that starts with `Error:` as a rejection.

    switch1(config)# interface ethernet1/1
    Error: Invalid range: Ethernet1/1

### Configuration and save or commit

Typed: `copy running-config startup-config`. The progress bar is cut here.

    switch1# copy running-config startup-config
    [#                                       ]   1%
    [...]
    [########################################] 100%
    Copy complete.

### Questions and errors

Typed: `write erase`, `reload`, each answered `y`

    switch# write erase
    Warning: This command will erase the startup-configuration.
    Do you wish to proceed anyway? (y/n)  [n] y
    switch# reload
    This command will reboot the system. (y/n)?  [n] y

After the restart the erased switch asked the following. The driver does not answer the first question, and the
recording stops in the password setup, before any question about the basic configuration dialog.

    Abort Auto Provisioning and continue with normal setup ?(yes/no)[n]: y
    Disabling PoAP service, please wait ...
    [...]
             ---- System Admin Account Setup ----
    [...]
    Do you want to enforce secure password standard (yes/no) [y]: y

      Enter the password for "admin": 

## Not recorded

- NX-OS: a login over SSH or Telnet, `enable`, the basic configuration dialog, a save that fails, a hardware switch and
  any other release.
- IOS (not IOS XE), `cisco_ioswlc` controllers, and any other release than those above.
- IOS XE: the initial configuration dialog and the save question with a destination other than the defaults shown.
- ASA: a wrong secret, a firewall without an enable password, security contexts, the question about anonymous error
  reporting, and a successful `write mem` on other releases.
- IOS XR: the question for a large configuration, `commit` with an empty candidate, a `commit replace` that was
  answered `yes`, and a login over Telnet.
- A login over Telnet on any of the four platforms, and file transfer over SCP.
