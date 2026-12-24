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
it, so a setting that a release has on or off by default can be reported although the device is safe.

- **Cisco IOS and IOS XE** (`cisco_ios`, `cisco_xe`): passwords and local users, AAA, SSH and the terminal lines, the HTTP
  server, source routing, SNMP, logging, time and the login banner.
- **Arista EOS** (`arista_eos`): Telnet, the command API, idle sessions, AAA, the root account and accounts without a
  password, password length, SNMP, logging, time and the login banner.
- **VyOS** (`vyos`): the output of `show configuration commands`. SSH, Telnet (a service of releases up to 1.3), SNMP,
  logging, time, the login, the default user and the global firewall options.

The ids of the rules start with `cisco-ios-`, `arista-eos-` and `vyos-`. To change a rule or leave one out, write your own
pack and add it with `AddComplianceRulePack`.
