# GoldBull.NetTiller.Management.Compliance.Baselines

Hardening rules for Cisco IOS and IOS XE, Arista EOS and VyOS, as a rule pack for
`GoldBull.NetTiller.Management.Compliance`. The rules are the wording of this project. They follow no published benchmark
and claim no compliance with one.

## Install

```shell
dotnet add package GoldBull.NetTiller.Management.Compliance.Baselines
```

## Register

```csharp
services.AddNetTiller()
    .AddBaselineRules()
    .AddComplianceJsonFileSink("/var/lib/nettiller/compliance");
```

## What was checked

No rule has been checked by a lab test or on a real device, and the title of every rule says so. The rules are written
from the public documentation of the platforms and tested on invented configurations. Before you rely on a result, check
the rule against a device of your release.

A rule reads what a configuration says. Where a platform does not print a default, a rule asks for the line that changes
it, so a setting that a release has on or off by default can be reported although the device is safe. The Cisco rules for
the HTTP server and for source routing ask for `no ip http server` and `no ip source-route` for this reason: their
defaults were not confirmed.

- **Cisco IOS and IOS XE** (`cisco_ios`, `cisco_xe`): passwords and local users, AAA, SSH and the terminal lines, the HTTP
  server, source routing, SNMP communities and receivers, logging, time and the login banner.
- **Arista EOS** (`arista_eos`): Telnet, the command API, idle sessions, AAA, the root account and accounts without a
  password, password length (8 or more), SNMP communities and receivers, logging, time and the login banner. The Telnet
  server and the command API are off unless their block says `no shutdown`.
- **VyOS** (`vyos`): the brace format of `show configuration`, which the archive stores. SSH, Telnet (a service of
  releases up to 1.3), SNMP communities and trap targets, logging, time, the login, passwords in clear text, users with
  neither a password hash nor a public key, the default user and the global firewall options. Two of the firewall rules
  ask for a line under `firewall global-options`, as releases 1.4 and later write it.

The AAA rules ask for the `default` method list and refuse `none` in it. A named list is not looked at. A banner rule asks
for a banner with a text.

What a rule cannot tell:

- A `snmp-server host` receiver with no `version` sends with version 1. Its community is masked where the version would
  stand, so the SNMP rule of Cisco and EOS gives `Error` for it, not `Failed`.
- EOS: redaction reads `minimum` in `password minimum length 12` as a password, so the evidence shows
  `password <redacted> length 12`. The number is still read.
- EOS: a `no shutdown` of a VRF inside a shut down command API counts as the API being on.
- VyOS: the `timeout` of a RADIUS or TACACS+ server under `login` satisfies the idle timeout rule.

The ids of the rules start with `cisco-ios-`, `arista-eos-` and `vyos-`. To change a rule or leave one out, write your own
pack and add it with `AddComplianceRulePack`.
