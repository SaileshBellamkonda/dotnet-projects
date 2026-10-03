# NetTiller — Arista driver

## Scope

The Arista package (`src/nettiller/Drivers/Arista`) has one platform, EOS.

| Platform | Release of the recording | How it was checked |
|---|---|---|
| EOS | 4.37.0F, a container switch (cEOSLab), engineering build | typed over SSH and recorded |
| EOS hardware and other releases | none | references only |

A statement on this page that is not under a "Scenarios" heading comes from a reference, not from a device.

## References

| URL | What it documents | Source |
|---|---|---|
| <https://containerlab.dev/manual/kinds/ceos/> | the container switch used for the recording | community documentation |
| <https://github.com/networktocode/ntc-templates> | sample `show version` output of other EOS builds | community repository |

## Scenarios: EOS 4.37.0F

### Log in and setup

The server asks for the password with keyboard-interactive prompts.

    login as: admin
    Keyboard-interactive authentication prompts from server:
    | Password:
    End of keyboard-interactive prompts from server
    Last login: Sun Dec 13 18:10:57 2026 from 192.0.2.5
    router1>show version

Typed: `enable`, `terminal length 0`, `terminal width 511`. Enable asks for no secret here.

    router1>enable
    router1#terminal length 0
    Pagination disabled.
    router1#terminal width 511
    Width set to 511 columns.

### Show commands

Typed: `show version`

    router1>show version
    Arista cEOSLab
    Hardware version:
    Serial number: <redacted>
    Hardware MAC address: 0000.5e00.5309
    System MAC address: 0000.5e00.5309
    [...]
    Software image version: 4.37.0F-51574443.4370F (engineering build)
    Architecture: x86_64
    Internal build version: 4.37.0F-51574443.4370F
    Internal build ID: <redacted>
    Image format version: 1.0
    Image optimization: None

    Kernel version: 6.1.0-58-amd64

    Uptime: 7 minutes
    Total memory: 10179772 kB
    Free memory: 7021192 kB

Typed: `show running-config`

    router1#show running-config
    ! Command: show running-config
    ! device: router1 (cEOSLab, EOS-4.37.0F-51574443.4370F (engineering build))
    !
    no aaa root
    !
    username admin privilege 15 role network-admin secret sha512 <redacted>
    !
    [...]
    !
    hostname router1
    [...]
    interface Management0
       ip address 192.0.2.7/24
       ipv6 address 2001:db8::7/64
    !
    no ip routing
    !
    ip route 0.0.0.0/0 192.0.2.5
    !
    ipv6 route ::/0 2001:db8::5
    !
    end

Typed: `show interfaces Ma0 counters errors`, `show interfaces Ma0 description`

    router1#show interfaces Ma0 counters errors
    Port               FCS    Align   Symbol       Rx    Runts   Giants       Tx
    Ma0                  0        0        0        0        0        0        0
    [...]
    router1#show interfaces Ma0 description
    Interface                      Status         Protocol           Description
    Ma0                            up             up

With paging on (a new login), a long output stops with `--More--`.

    no service interface inactive port-id allocation disabled
    !
    service routing protocols model multi-agent
    !
    hostname router1
     --More-- !
    spanning-tree mode mstp
    [...]
    !
     --More-- no ip routing
    !
    ip route 0.0.0.0/0 192.0.2.5

### Rejected commands

Typed: `show bogus`

    router1#show bogus
    % Invalid input

Typed: `commit` in the privileged mode

    router1#commit
    % Invalid input

Typed: `show lldp neighbours Ma0 detail` (British spelling)

    router1#show lldp neighbours Ma0 detail
    % Invalid input

Typed: `interface` in configuration mode

    router1#configure terminal
    router1(config)#interface
    % Incomplete command

Typed: `enable secret nt-test` in configuration mode

    router1(config)#enable secret nt-test
    % Invalid input

Typed: `configure terminal no s` in the user mode

    router1>configure terminal no s
    % Invalid input (privileged mode required)

Typed: `show interface s Ma0 phy detail`

    router1>show interface s Ma0 phy detail
    Management0: displaying PHY details not supported

### Configuration and save or commit

Typed: `configure terminal`, `exit`

    router1#configure terminal
    router1(config)#exit

Typed: `configure session nt-test`, lines, `commit timer 00:01:00`

    router1#configure session nt-test
    router1(config-s-nt-test)#interface Loopback99
    router1(config-s-nt-test-if-Lo99)#description nt-test
    router1(config-s-nt-test-if-Lo99)#commit timer 00:01:00

Typed: `configure session nt-abort`, `abort`

    router1#configure session nt-abort
    router1(config-s-nt-abort)#abort

Typed: `write memory`

    router1#write memory
    Copy completed successfully.

Typed: `copy running-config startup-config`, `show startup-config`

    router1#copy running-config startup-config
    Copy completed successfully.
    router1#show startup-config
    ! Command: show startup-config
    ! Startup-config last modified at Sun Dec 13 18:15:13 2026 by admin
    ! device: router1 (cEOSLab, EOS-4.37.0F-51574443.4370F (engineering build))
    !

### Questions and errors

Typed: `bash`, then `exit` in the Linux shell

    router1#bash

    Arista Networks EOS shell

    [admin@router1 ~]$ exit
    logout

## Not recorded

- A secret question of `enable`, a banner and a question before the first prompt.
- The confirmation of a configuration session started with `commit timer`, and the change of the prompt while a
  session is pending.
- `Invalid command` and `Ambiguous command` rejections, a failed save, and a login over Telnet.
- EOS hardware and every other release.
