# NetTiller — PaloAlto driver

## Scope

The Palo Alto Networks package (`src/nettiller/Drivers/PaloAlto`) has one platform, PAN-OS.

| Platform | Release of the recording | How it was checked |
|---|---|---|
| PAN-OS | 12.1.4-h5, a virtual firewall (PA-VM) in a public cloud, one virtual system | typed over SSH and recorded |
| PAN-OS hardware firewalls and other releases | none | references only |

A statement on this page that is not under a "Scenarios" heading comes from a reference, not from a device.

## References

| URL | What it documents | Source |
|---|---|---|
| <https://docs.paloaltonetworks.com/ngfw/pan-os-cli-quick-start/get-started-with-the-cli/customize-the-cli> | scripting mode | vendor documentation |
| <https://docs.paloaltonetworks.com/ngfw/pan-os-cli-quick-start/use-the-cli/commit-configuration-changes> | partial commits, `no-vsys` and `vsys` | vendor documentation |
| <https://docs.paloaltonetworks.com/ngfw/pan-os-cli-quick-start/cli-command-hierarchy/pan-os-11-1-configure-cli-command-hierarchy> | the order of the words of `commit` | vendor documentation |

## Scenarios: PAN-OS 12.1.4

### Log in and setup

The server asks for the password with keyboard-interactive prompts.

    login as: admin
    Keyboard-interactive authentication prompts from server:
    | Password:
    End of keyboard-interactive prompts from server
    Last login: Sun Dec 13 20:08:50 2026
    [...]
    Number of failed attempts since last successful login: 0

Typed: `set cli scripting-mode on`, `?`, `set cli pager off`, `set cli terminal width 500`. In scripting mode `?` is no
help. Each prompt line that the recording redraws while a command is typed is left as recorded.

    admin@firewall1> set admin@firewall1> set cli admin@firewall1> set cli scripting-mode admin@firewall1> set cli scripting-mode on
    admin@firewall1> ?
    Unknown command: ?
    admin@firewall1> set cli pager off
    admin@firewall1> set cli terminal width 500

### Show commands

Typed: `show system info`

    admin@firewall1> show system info

    hostname: firewall1
    ip-address: 192.0.2.65
    public-ip-address: unknown
    netmask: 255.255.255.0
    default-gateway: 192.0.2.66
    ip-assignment: dhcp
    ip6-assignment: static
    [...]
    ipv6-default-gateway:
    mac-address: 00:00:5e:00:53:26
    time: Sun Dec 13 20:10:56 2026
    uptime: 0 days, 0:09:14
    family: vm
    model: PA-VM
    [...]
    serial: <redacted>
    vm-uuid: <redacted>
    [...]
    vm-cpuid: <redacted>
    vm-license: VM-SERIES-4

Typed: `show config running`

    admin@firewall1> show config running

    config {
      mgt-config {
        users {
          admin {
            phash *;
            permissions {
              role-based {
                superuser yes;
              }
            }
          }
    [...]
        }
        password-complexity {
          enabled yes;
          minimum-length 8;
        }

Typed: `show interface all`

    admin@firewall1> show interface all

    total configured hardware interfaces: 0

    name                    id    speed/duplex/state            mac address
    --------------------------------------------------------------------------------

    aggregation groups: 0

    total configured logical interfaces: 0

    name                      id    vsys zone             forwarding               tag    address
    ------------------------- ----- ---- ---------------- ------------------------ ------ ------------------

### Rejected commands

Typed: `bogus`, `show bogus`

    admin@firewall1> bogus
    Unknown command: bogus
    admin@firewall1> show bogus

    Invalid syntax.

Typed in configuration mode: `set bogus`, `set deviceconfig system login-banner` without a value

    admin@firewall1# set bogus

    Invalid syntax.
    [edit]
    admin@firewall1# set deviceconfig system login-banner

    Invalid syntax.

Typed: `show interface ethernet1/99`

    admin@firewall1> show interface ethernet1/99

    Server error : Interface 'ethernet1/99' not found

Typed: `commit partial vsys vsys1`, `commit partial no-vsys` on a firewall with one virtual system

    admin@firewall1# commit partial vsys vsys1

    Invalid syntax.
    [...]
    admin@firewall1# commit partial no-vsys

    Invalid syntax.

Typed: `commit description "nt test" partial vsys vsys1 no-vsys`

    admin@firewall1# commit description "nt test" partial vsys vsys1 no-vsys

    Invalid syntax.

### Configuration and save or commit

Typed: `configure`, `edit deviceconfig system`, `top`

    admin@firewall1> configure
    Entering configuration mode
    [edit]
    [...]
    admin@firewall1# edit deviceconfig system
    [edit deviceconfig system]
    [...]
    admin@firewall1# top
    [edit]

Typed: `set deviceconfig system login-banner "nt-test banner"`, `run show config diff`

    admin@firewall1# set deviceconfig system login-banner "nt-test banner"

    [edit]
    admin@firewall1# run show config diff
    [...]
             phash <redacted>;
             permissions {
    @@ -255,6 +263,7 @@
                 disable-http yes;
               }
               hostname firewall1;
    +          login-banner "nt-test banner";
             }
             setting {
    [...]
    [edit]

Typed: `commit`, then `run show config diff`, then `commit` with nothing to commit

    admin@firewall1# commit

    Commit job 3 is in progress. Use Ctrl+C to return to command prompt
    ...........98%.............100%
    Configuration committed successfully
    Local configuration size: 10 KB
    Predefined configuration size: 13 MB
    Merged configuration size(local, panorama pushed, predefined): 16 MB
    Maximum recommended merged configuration size: 47 MB (34% configured)
    Warning: Default master-key configured please change to custom master-key

    [edit]
    admin@firewall1# run show config diff
    [edit]
    admin@firewall1# commit

    There are no changes to commit.
    [edit]

Typed: `set ...`, `revert config`

    admin@firewall1# set deviceconfig system login-banner "nt-test banner 2"

    [edit]
    admin@firewall1# revert config

    All changes were reverted from configuration

    [edit]

Typed: `commit description "nt test comment"`

    admin@firewall1# commit description "nt test comment"
    [...]
    Commit job 4 is in progress. Use Ctrl+C to return to command prompt
    ............70%.98%...........100%
    Configuration committed successfully
    Local configuration size: 10 KB
    Predefined configuration size: 13 MB
    Merged configuration size(local, panorama pushed, predefined): 16 MB
    Maximum recommended merged configuration size: 47 MB (34% configured)
    Warning: Default master-key configured please change to custom master-key

    [edit]

Typed: `commit ?`, `commit partial ?`, with scripting mode off

    admin@firewall1# commit admin@firewall1# commit
    + description   Enter commit description
    > force         force
    > partial       partial
      <Enter>       Finish input
    [...]
    admin@firewall1# commit admin@firewall1# commit partial admin@firewall1# commit partial
    + description          Enter commit description
    + device-and-network   device-and-network
    + policy-and-objects   policy-and-objects
    + shared-object        shared-object
    > admin                admin
    > object-xpaths        object-xpaths
      <Enter>              Finish input

Typed: `commit partial` with nothing new

    admin@firewall1# commit partial

    The result of this commit would be the same as the previous commit queued/processed.
    No edits have been made between these subsequent commits.
    Please check the previous commit status. If still needed, use commit force instead.

Typed: `commit partial policy-and-objects excluded`

    admin@firewall1# commit partial policy-and-objects excluded
    [...]
    Commit job 5 is in progress. Use Ctrl+C to return to command prompt
    ............98%...........100%
    Partial changes to commit: changes to configuration by all administrators
    Changes to configuration in device and network
    Configuration committed successfully
    Local configuration size: 10 KB
    Predefined configuration size: 13 MB
    Merged configuration size(local, panorama pushed, predefined): 16 MB
    Maximum recommended merged configuration size: 47 MB (34% configured)
    Warning: Default master-key configured please change to custom master-key

Typed: `commit partial device-and-network excluded`

    admin@firewall1# commit partial device-and-network excluded
    [...]
    Commit job 6 is in progress. Use Ctrl+C to return to command prompt
    ............98%............100%
    Partial changes to commit: changes to configuration by all administrators
    Changes to policy and objects configuration
    Configuration committed successfully
    Local configuration size: 10 KB
    Predefined configuration size: 13 MB
    Merged configuration size(local, panorama pushed, predefined): 16 MB
    Maximum recommended merged configuration size: 47 MB (34% configured)
    Warning: Default master-key configured please change to custom master-key

Typed: `commit description "nt test" force partial device-and-network excluded policy-and-objects excluded`

    admin@firewall1# commit description "nt test" force partial device-and-network excluded policy-and-objects excluded
    [...]
    Commit job 9 is in progress. Use Ctrl+C to return to command prompt
    .............98%............100%
    Configuration committed successfully
    Local configuration size: 10 KB
    Predefined configuration size: 13 MB
    Merged configuration size(local, panorama pushed, predefined): 16 MB
    Maximum recommended merged configuration size: 47 MB (34% configured)
    Warning: Default master-key configured please change to custom master-key

### Questions and errors

A commit that fails validation:

    admin@firewall1# set rulebase security rules nt-bad from any

    [edit]
    admin@firewall1# commit
    [...]
    Commit job 13 is in progress. Use Ctrl+C to return to command prompt
    ....
    Validation Error:
     rulebase -> security -> rules -> nt-bad  is missing 'to'
     rulebase -> security -> rules is invalid

Typed: `request restart system`. The answer is not in the recording.

    admin@firewall1> request restart system
    Executing this command will disconnect the current session. Do you want to continue? (y or n)

    Broadcast message from root@firewall1 (pts/1) (Sun Dec 13 20:29:50 2026):

    The system is going down for reboot NOW!

A firewall that is still starting accepted the login, printed no prompt and ended the session:

    Last login: Sun Dec 13 20:10:00 2026 from 192.0.2.17
    show system info

    Cannot connect to management server
    Server timeout : Session timed out

    Forced session timeout from management server

## Not recorded

- The shell that a root login reaches, a login over Telnet and `set cli config-output-format`.
- A commit on a firewall with several virtual systems, a commit that another administrator blocks, and a commit lock.
- A rejected line in the middle of a set of lines, and the reading and discard of a candidate that another
  administrator changed.
- Every release other than 12.1.4 and every hardware model.
