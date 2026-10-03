# NetTiller — driver pages

One page for each vendor package under `src/nettiller/Drivers/`, for a maintainer who checks a driver against what its
platforms print. A page holds the reference URLs of the vendor and command scenarios, with every private value replaced.
A page marked as device notes records what devices printed and describes no package.
The steps of writing a driver are in [Adding a NetTiller driver](../adding-a-driver.md).

## Pages

| Page | Scenarios |
|---|---|
| [Arista](arista.md) | recorded |
| [Cisco](cisco.md) | recorded |
| [Fortinet](fortinet.md) | recorded |
| [FRRouting](frr.md) | recorded |
| [Huawei](huawei.md) | device notes for VRP 5 and VRP 8, from recordings |
| [Juniper](juniper.md) | recorded |
| [Linux](linux.md) | recorded |
| [MikroTik](mikrotik.md) | recorded |
| [Nokia](nokia.md) | recorded |
| [PaloAlto](paloalto.md) | recorded |
| [VyOS](vyos.md) | recorded |

## Layout of a page

Every page is named after its vendor package in lower case (`cisco.md`) and has these sections in this order. A vendor
package with several platforms has one scenario section for each platform.

```markdown
# NetTiller — <Vendor> driver

## Scope

The platforms and releases the page covers, and how each statement was checked: recorded on a device or a lab
image, or taken from a reference only.

## References

| URL | What it documents | Source |
|---|---|---|
| <url> | <subject> | vendor documentation or community post |

## Scenarios: <platform> <release>

### <Log in and setup | Show commands | Rejected commands | Configuration and save or commit | Questions and errors>

Typed: `<command>`

    <output of the device>

## Not recorded

The scenarios, platforms and releases for which there is no output.
```

## Scenarios

- Show only commands that were typed on a device and output that the device printed. Leave out a scenario that was not
  recorded and name it under "Not recorded"; never write its output from a manual or from the driver code.
- Keep the device text exact apart from the replaced values: prompts, spacing, spelling and error markers.
- Trim long output to the lines that show its form, and mark each cut with a line holding `[...]`.
- State the platform and release of each scenario section.

## Replacement rules

A page holds no value that identifies a device, a network or a person.

| Value | Replacement |
|---|---|
| IPv4 address | `192.0.2.0/24`, `198.51.100.0/24` or `203.0.113.0/24` |
| IPv6 address | `2001:db8::/32` |
| MAC address | `00:00:5e:00:53:xx`, in the notation of the device |
| Host name | `router1`, `switch1` or `firewall1` |
| User name | `admin` |
| Domain name and e-mail domain | `example.com` |
| Password, secret, hash, key, fingerprint, serial number, UUID, system id | `<redacted>` |

Netmasks, wildcard masks, loopback, unspecified and multicast addresses stay as printed. Where the width of a column
matters, pad the replacement to the width of the value it replaces.
