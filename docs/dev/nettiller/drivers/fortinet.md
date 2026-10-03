# NetTiller — Fortinet driver

## Scope

The Fortinet package (`src/nettiller/Drivers/Fortinet`) has one platform, FortiOS.

| Platform | Release of the recording | How it was checked |
|---|---|---|
| FortiOS 8 | 8.0.3, a virtual firewall on a hypervisor | typed over SSH and recorded |
| FortiOS 7.6 | 7.6.9, a virtual firewall on a hypervisor | typed over SSH and recorded |
| FortiOS 7.2 | 7.2.14, a virtual firewall in a public cloud | typed over SSH and recorded |
| FortiOS 6 and hardware firewalls | none | references only |

A statement on this page that is not under a "Scenarios" heading comes from a reference, not from a device.

## References

| URL | What it documents | Source |
|---|---|---|
| <https://community.fortinet.com/fortigate-3/technical-tip-how-to-show-more-command-output-without-pressing-space-to-view-more-terminal-length-0-95838> | `set output standard` | community post |
| <https://community.fortinet.com/fortigate-3/technical-tip-cli-command-console-output-mode-93126> | the console output mode | community post |
| <https://community.fortinet.com/t5/FortiGate/Technical-Tip-Configuring-admin-disclaimer-page/ta-p/198609> | the post-login banner | community post |
| <https://community.fortinet.com/t5/FortiGate/Technical-Tip-How-to-enable-multiple-VDOMs/ta-p/193601> | switching virtual domains on | community post |
| <https://docs.fortinet.com/document/fortigate/6.2.0/cookbook/627485/subcommands> | `abort` and the other subcommands of a block | vendor documentation |
| <https://docs.fortinet.com/document/fortigate/6.4.10/cli-reference/125620/config-system-console> | `config system console` | vendor documentation |
| <https://docs.fortinet.com/document/fortigate/7.6.6/administration-guide/99980/default-administrator-password> | the first login | vendor documentation |

## Scenarios: FortiOS 8.0.3

### Log in and setup

The login lands at the prompt. A long output stops with `--More--` while the console output mode is `more`.

    login as: admin
    admin@192.0.2.48's password:
    firewall1 # get system status

Typed: `show full-configuration system console`, `get system console`

    firewall1 # show full-configuration system console
    config system console
        set output more
        set login enable
    end
    [...]
    firewall1 # get system console
    output              : more
    login               : enable

Typed: `config system console`, `set output standard`, `end`

    firewall1 # config system console
    [...]
    firewall1 (console) # set output standard
    [...]
    firewall1 (console) # end

A new login with the post-login banner on shows the banner and waits:

    exit
    ns of security regulations or
    unauthorized use, employees who violate security regulations or
    make unauthorized use of this system are subject to appropriate
    disciplinary action.

    (Press 'a' to accept):

### Show commands

Typed: `get system status`

    firewall1 # get system status
    Version: FortiGate-VM64-HV v8.0.3,build0253,261125 (GA.F)
    First GA patch build date: 260421
    Current Security Level: High
    Firmware Signature: certified
    [...]
    Proxy-AIAP-DB: 0.00000(2001-01-01 00:00)
    --More--          FMWP-DB: 0.00000(2001-01-01 00:00)
    [...]
    Serial-Number: <redacted>
    License Status: No License
    VM Resources: 1 CPU/0 allowed, 1801 MB RAM/0 MB allowed
    Log hard disk: Not available
    Log hard disk encryption: Disable
    Hostname: firewall1
    Private Encryption: Disable
    Operation Mode: NAT
    Current virtual domain: root
    --More--          Max number of virtual domains: 10
    Virtual domains status: 1 in NAT mode, 0 in TP mode
    [...]
    Last reboot reason: warm reboot

Typed: `get system status | grep version`, `get system status | grep Virtual`. The filter is case-sensitive: the first
word matches one line.

    firewall1 # get system status | grep version
    IMCL version: 0.00000(2001-01-01 00:00)

    firewall1 # get system status | grep Virtual
    Virtual domains status: 1 in NAT mode, 0 in TP mode
    Virtual domain configuration: disable

Typed: `show full-configuration`

    firewall1 # show full-configuration
    #config-version=FGVMH6-8.0.3-FW-build0253-261125:opmode=1:vdom=0:user=admin
    #conf_file_ver=<redacted>
    #buildno=0253
    #global_vdom=1
    config system global
        set admin-concurrent enable
        set admin-console-timeout 0
        set admin-forticloud-sso-login disable
        set admin-host ''
    [...]
    --More--              unset admin-https-ssl-banned-ciphers
        set admin-https-ssl-ciphersuites TLS-AES-128-GCM-SHA256 TLS-AES-256-GCM-SHA384 TLS-CHACHA20-POLY1305-SHA256

Typed: `get system interface physical port1`, in global scope

    firewall1 (global) # get system interface physical port1
    == [onboard]
            ==[port1]
                    mode: dhcp
                    ip: 192.0.2.48 255.255.240.0
                    ipv6: ::/0
                    status: up
                    speed: 10000Mbps (Duplex: full)
                    FEC: none
                    FEC_cap: none

Typed: `diagnose hardware deviceinfo nic port1`, in global scope

    Name:            port1
    Driver:          hv_netvsc
    Version:
    Bus:
    HWaddr:          00:00:5e:00:53:0f
    Permanent Hwaddr:00:00:5e:00:53:0f
    State:           up
    Link:            up
    Mtu:             1500

Typed: `show system interface port1`

    firewall1 (global) # show system interface port1
    config system interface
        edit "port1"
            set vdom "root"
            set mode dhcp
            set allowaccess ping https ssh http
            set type physical
            set snmp-index 1
        next
    end

### Rejected commands

Typed: `bogus`, `edit port 1`, `config global` with virtual domains off

    firewall1 # bogus
    Unknown action 0
    [...]
    firewall1 (interface) # edit port 1

    command parse error before '1'
    Command fail. Return code -61
    [...]
    firewall1 # config global

    command parse error before 'global'
    Command fail. Return code 1

Typed: `end` outside a block, `env` in a block

    firewall1 # end
    Unknown action 0
    [...]
    firewall1 (global) # env
    Unknown action 0

Typed: `show full-configuration system console` inside a virtual domain

    firewall1 (root) # show full-configuration system console

    command parse error before 'console'
    Command fail. Return code -61

Typed: `diagnose netlink interface list port1`

    firewall1 # diagnose netlink interface list port1
    8677: Unknown action 0
    Command fail. Return code -1

### Configuration and save or commit

There is no configuration mode and no save: a `config` block applies at its `end`.

Typed: `config system interface`, `edit port1`, `next`, `end`

    firewall1 (global) # config system interface
    [...]
    firewall1 (interface) # edit port1
    [...]
    firewall1 (port1) # next
    [...]
    firewall1 (interface) # end

Typed: `set description nt-test`, `abort`

    firewall1 (port1) # set description nt-test
    [...]
    firewall1 (port1) # abort

Typed: `config global`, then `get system status`, then `end`, with virtual domains on

    firewall1 # config global
    [...]
    firewall1 (global) # get system status
    Version: FortiGate-VM64-HV v8.0.3,build0253,261125 (GA.F)
    [...]
    firewall1 (global) # end

Typed: `config vdom`, `edit root`

    firewall1 # config vdom
    [...]
    firewall1 (vdom) # edit root
    current vf=root:0

### Questions and errors

Typed: `set vdom-mode multi-vdom` in `config system global`, then `end`

    firewall1 # config system global
    [...]
    firewall1 (global) # set vdom-mode multi-vdom
    [...]
    firewall1 (global) # end
    You will be logged out for the operation to take effect.
    Do you want to continue? (y/n)y

Administrator changes ask for the password of the administrator who is logged in:

    firewall1 (global) # config system admin
    [...]
    firewall1 (admin) # edit admin
    new entry 'admin' added
    [...]
    firewall1 (admin) # set password <redacted>
    Please enter current administrator password:
    [...]
    firewall1 (admin) # end
    Please enter current administrator password:

A first login with a password that must be changed:

    login as: admin
    admin@192.0.2.48's password:
    You are forced to change your password. Old password:
    Verifying password...
    According to the password policy enforced on this device, please change your password!
    New password must conform to the following policy:
    minimum-length=12 minimum-upper-case-letter=1 minimum-lower-case-letter=1 minimum-number=1 minimum-non-alphanumeric=1

    New Password:
    Confirm Password:
    Verifying password...
    firewall1 # exit

Typed: `delete admin`

    firewall1 (admin) # delete admin
    Please enter current administrator password:
    [...]
    firewall1 (admin) # end

## Scenarios: FortiOS 7.6.9

### Log in and setup

Typed: `get system status`

    firewall1 # get system status
    Version: FortiGate-VM64-HV v7.6.9,build3752,261124 (GA.M)
    [...]
    --More--          OT-Patch-DB: 0.00000(2001-01-01 00:00)
    [...]
    Serial-Number: <redacted>
    License Status: Invalid
    [...]
    Hostname: firewall1
    [...]
    Max number of virtual domains: 2
    Virtual domains status: 1 in NAT mode, 0 in TP mode
    Virtual domain configuration: disable

Typed: `show full-configuration system console`, `get system console`

    firewall1 # show full-configuration system console
    config system console
        set output more
        set login enable
    end
    [...]
    firewall1 # get system console
    output              : more
    login               : enable

## Scenarios: FortiOS 7.2.14

### Show commands

Typed: `get system status`

    firewall1 # get system status
    Version: FortiGate-ARM64-AZURE v7.2.14,build1778,260924 (GA.M)
    Security Level: High
    Firmware Signature: certified
    [...]
    Serial-Number: <redacted>
    License Status: Valid
    VM Resources: 2 CPU, 3942 MB RAM
    Log hard disk: Not available
    Hostname: firewall1
    [...]
    Current virtual domain: root
    --More--          Max number of virtual domains: 2

Typed: `show full-configuration system console`, `get system console`. This release also has a `mode` row.

    firewall1 # show full-configuration system console
    config system console
        set mode line
        set output more
        set login enable
    end
    [...]
    firewall1 # get system console
    mode                : line
    output              : more
    login               : enable

Typed: `get system status | grep Version`, `get system status | grep Virtual`

    firewall1 # get system status | grep Version
    Version: FortiGate-ARM64-AZURE v7.2.14,build1778,260924 (GA.M)
    Release Version Information: GA

    firewall1 # get system status | grep Virtual
    Virtual domains status: 1 in NAT mode, 0 in TP mode
    Virtual domain configuration: disable

Typed: `show full-configuration`

    firewall1 # show full-configuration
    #config-version=FGVMAA-7.2.14-FW-build1778-260924:opmode=1:vdom=0:user=admin
    #conf_file_ver=<redacted>
    #buildno=1778
    #global_vdom=1
    config system global
        set admin-concurrent enable

## Not recorded

- FortiOS 6, a hardware firewall and a multi-VDOM firewall beyond `config global` and `config vdom`.
- A `config` line that the device rejects inside a send and how far an `abort` cascade reaches.
- The answer to the administrator password question and to the `(y/n)` question with `n`.
- What Ctrl-C does at any of the questions.
