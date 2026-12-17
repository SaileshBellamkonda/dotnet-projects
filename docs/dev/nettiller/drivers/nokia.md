# NetTiller — Nokia driver

## Scope

The Nokia package (`src/nettiller/Drivers/Nokia`) has one platform, SR Linux.

| Platform | Release of the recording | How it was checked |
|---|---|---|
| SR Linux | 26.7.2, a container switch (chassis 7220 IXR-D3L) reached over SSH | typed and recorded |
| SR Linux hardware and other releases | none | references only |

## References

| URL | What it documents | Source |
|---|---|---|
| none | no vendor page was read for this platform; the recording below is the only source | n/a |

## Scenarios: SR Linux 26.7.2

### Log in and setup

The prompt has two lines: a context line in braces, then `A:user@host#`. `[FACTORY]` in the context line is the state of
this container.

    admin@127.0.0.1's password:
    Last login: Mon Dec 14 06:09:04 2026 from 192.0.2.26
    Loading environment configuration file(s): ['/etc/opt/srlinux/srlinux.rc']
    Welcome to the Nokia SR Linux CLI.

    --{ + running }--[  ]--

Typed: `environment complete-on-space false`, `environment cli-engine type basic`

    A:admin@router1# environment complete-on-space false
    [...]
    --{ + running }--[  ]--
    [...]
    A:admin@router1# environment cli-engine type basic
    [...]
    --{ [FACTORY] + running }--[  ]--

### Show commands

Typed: `show version`

    A:admin@router1# show version
    ------------------------------------------------------------------------------------------------------------------------
    Hostname             : router1
    Chassis Type         : 7220 IXR-D3L
    Part Number          : Sim Part No.
    Serial Number        : Sim Serial No.
    System HW MAC Address: 00:00:5e:00:53:24
    OS                   : SR Linux
    Software Version     : v26.7.2
    Build Number         : 519-g94fbd638fa8
    Architecture         : x86_64
    Last Booted          : 2026-12-14T06:08:14.507Z
    Total Memory         : 32715952 kB
    Free Memory          : 23879228 kB
    ------------------------------------------------------------------------------------------------------------------------

Typed: `show interface ethernet-1/1`

    A:admin@router1# show interface ethernet-1/1
    ===============================================================================================================================================================================================================================================================================================================================================================================================================================================================================================================================
    ethernet-1/1 is down, reason port-admin-disabled
    -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------
    ===============================================================================================================================================================================================================================================================================================================================================================================================================================================================================================================================

Typed: `show interface ethernet-99/99`, a port that does not exist. No error is printed.

    A:admin@router1# show interface ethernet-99/99
    ===============================================================================================================================================================================================================================================================================================================================================================================================================================================================================================================================
    ===============================================================================================================================================================================================================================================================================================================================================================================================================================================================================================================================

Typed: `info from running /` prints the whole running configuration as nested blocks. Its first lines:

    A:admin@router1# info from running /
        system {
            control-plane-traffic {
                input {
                    acl {
                        acl-filter cpm type ipv4 {
                        }
                        acl-filter cpm type ipv6 {
                        }
                    }
                }

### Rejected commands

Typed: `terminal length 0`, `frobnicate`

    A:admin@router1# terminal length 0
    Parsing error: Unknown token 'terminal'. Options are ['!', '#', '..', '/', 'acl', 'back', 'bash', 'bfd', 'cls', 'date', 'diff', 'echo', 'enter', 'environment', 'exit', 'file', 'help', 'history', 'info', 'interface', 'list', 'monitor', 'network-instance', 'passwd', 'ping', 'ping6', 'platform', 'pwc', 'qos', 'quit', 'references', 'routing-policy', 'save', 'show', 'source', 'ssh', 'system', 'tcptraceroute', 'tech-support', 'tools', 'traceroute', 'traceroute6', 'tree', 'tunnel', 'tunnel-interface', 'watch', '{']
    [...]
    A:admin@router1# frobnicate
    Parsing error: Unknown token 'frobnicate'. Options are ['!', '#', '..', '/', 'acl', 'back', 'bash', 'bfd', 'cls', 'date', 'diff', 'echo', 'enter', 'environment', 'exit', 'file', 'help', 'history', 'info', 'interface', 'list', 'monitor', 'network-instance', 'passwd', 'ping', 'ping6', 'platform', 'pwc', 'qos', 'quit', 'references', 'routing-policy', 'save', 'show', 'source', 'ssh', 'system', 'tcptraceroute', 'tech-support', 'tools', 'traceroute', 'traceroute6', 'tree', 'tunnel', 'tunnel-interface', 'watch', '{']

Typed: `show interface nosuch0`

    A:admin@router1# show interface nosuch0
    ===============================================================================================================================================================================================================================================================================================================================================================================================================================================================================================================================
    Error: Failed to parse value 'nosuch0' for key 'name' (node 'interface') - Invalid value "nosuch0": Must match the pattern '(mgmt0|mgmt0-standby|mgmtA|mgmtB|system0|sync0-a|sync0-b|<rest of the pattern cut>

Typed in a candidate: `set / interface ethernet-1/1 bogus 1`, `mtu 5`, a missing value

    A:admin@router1# set / interface ethernet-1/1 bogus 1
    Parsing error: Unknown token 'bogus'. Options are ['!!', '!!!', '#', '>', '>>', 'admin-state', 'breakout-mode', 'description', 'dynamic-subinterfaces', 'ethernet', 'lag', 'loopback-mode', 'mtu', 'sflow', 'subinterface', 'tpid', 'transceiver', 'vlan-tagging', '|']
    [...]
    A:admin@router1# set / interface ethernet-1/1 mtu 5
    Error: Failed to parse value '5' for field '.interface{.name=="ethernet-1/1"}.mtu' (node 'interface') - Invalid value "5": Must be an integer in range 1450..9500
    [...]
    A:admin@router1# set / interface ethernet-1/1 admin-state
    Parsing error: While parsing 'admin-state': Missing value for 'value'

### Configuration and save or commit

Typed: `enter candidate private`

    --{ + running }--[  ]--
    A:admin@router1# enter candidate private

    --{ + candidate private private-admin }--[  ]--

Typed: `set`, `diff`, `commit stay`, then `commit stay` with nothing to commit

    A:admin@router1# set / interface ethernet-1/1 admin-state enable
    [...]
    A:admin@router1# diff
    +     interface ethernet-1/1 {
    +         admin-state enable
    +     }
    [...]
    A:admin@router1# commit stay
    All changes have been committed. Starting new transaction.
    [...]
    A:admin@router1# commit stay
    Nothing to commit. Starting new transaction.

Typed: `discard stay`

    A:admin@router1# discard stay
    All changes have been discarded. Starting new transaction.

Typed: `discard now`

    A:admin@router1# discard now
    All changes have been discarded. Leaving candidate mode.

Typed: `save startup`

    A:admin@router1# save startup
    /system:
        Saved current running configuration as initial (startup) configuration '/etc/opt/srlinux/config.json'

Typed: `commit validate` and `commit stay` of a configuration that does not pass

    A:admin@router1# commit validate
    Error in /network-instance[name=default]/interface[name=ethernet-1/5.7]:
        subinterface ethernet-1/5.7 not found
    Error: Validate failed
    [...]
    A:admin@router1# commit stay
    Error in /network-instance[name=default]/interface[name=ethernet-1/5.7]:
        subinterface ethernet-1/5.7 not found
    Error: Commit failed

### Questions and errors

No question is asked when a session leaves uncommitted lines. `exit` stays in the candidate, `enter running` leaves it
and keeps it, and the next `enter candidate private` of the same user says so:

    --{ +* candidate private private-admin }--[  ]--
    A:admin@router1# exit

    --{ +* candidate private private-admin }--[  ]--
    A:admin@router1# exit all

    --{ +* candidate private private-admin }--[  ]--
    A:admin@router1# enter running

    --{ + running }--[  ]--
    A:admin@router1# enter candidate private
    Candidate 'private-admin' is not empty

A second session of the same account that enters `enter candidate private` shares the first session's candidate, and can
discard its lines:

    enter candidate private
    Candidate 'private-admin' is not empty

    --{ +* candidate private private-admin }--[  ]--
    A:admin@router1# diff
          interface ethernet-1/1 {
    -         description "Error: link to core"
    +         description from-C1
          }

    --{ +* candidate private private-admin }--[  ]--
    A:admin@router1# discard stay
    All changes have been discarded. Starting new transaction.

Another user committed the same leaf while the candidate was open:

    A:admin@router1# commit stay
    /interface[name=ethernet-1/1]/description:
        field has changed (was theirs) - change applied

    All changes have been committed. Starting new transaction.

A commit while another user holds an exclusive candidate, and while a confirmed commit of another session is pending:

    A:admin@router1# commit stay
    Error: Cannot commit transaction (there is an exclusive configuration session in progress: session id 18 username 'root' candidate name 'default')
    [...]
    A:admin@router1# commit stay
    Error: Cannot commit transaction (commit confirmed in progress)

A save that cannot write its file:

    A:admin@router1# save startup
    Error in /system:
        Rename of temporary output '/etc/opt/srlinux/config.tmp' to '/etc/opt/srlinux/config.json' failed with error_code = 21 [Is a directory]
    Error: Tools command failed

## Not recorded

- SR Linux hardware, other releases, a login over Telnet and a named candidate (`enter candidate private name <name>`),
  which the driver uses.
- A router that holds no more candidates, and the clearing of abandoned ones.
- A `commit confirmed` typed by the recording session itself.
