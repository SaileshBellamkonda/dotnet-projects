# NetTiller — Inventory

## 20. Inventory

NetTiller reads device inventories through `IDeviceInventorySource` ([section on inventory sources](02b-seams-and-a-host.md#a-host-end-to-end)).
Three packages add to the file and configuration sources of `NetTiller.Core`:

| Package | What it adds |
|---|---|
| `GoldBull.NetTiller.Inventory` | Merging several sources, caching a listing, a lifecycle file source and the hardware replacement report. |
| `GoldBull.NetTiller.Inventory.NetBox` | An inventory source for NetBox, and a lifecycle source for its netbox-lifecycle plugin. |
| `GoldBull.NetTiller.Inventory.Nautobot` | An inventory source for Nautobot, and a lifecycle source for its Device Lifecycle app. |

The packages only read. They write nothing to a server and call no vendor API.

### 20.1 A NetBox or Nautobot source

```csharp
using GoldBull.NetTiller.Inventory.NetBox;

services.AddNetTiller(options => options.Username = "netops")
    .ConfigureDrivers(drivers => drivers.AddDefaultDrivers())
    .UseSshProtocol()
    .ConfigureState(state => state.AddNetBoxInventorySource(netbox =>
    {
        netbox.BaseAddress = new Uri("https://netbox.example.net/");
        netbox.Token = configuration["NetBox:Token"];
        netbox.AllowedHosts.Add("192.0.2.0/24");
        netbox.PlatformMap["Cisco IOS XE"] = "cisco_xe";
        netbox.CredentialDomainField = "site";
        netbox.CredentialDomainMap["Berlin"] = "berlin";
        netbox.Filters.Roles.Add("access-switch");
    }));
```

`AddNautobotInventorySource` of `GoldBull.NetTiller.Inventory.Nautobot` is the same for Nautobot, where the place of a
device is its `location`. The options are checked when the host starts, and no message quotes a value. The source is
read through `InventorySourceRegistry` under its `Name` (`netbox` or `nautobot` by default).

**The token.** A read-only token is enough. On NetBox it has to read devices and device types. On Nautobot it has to
view devices, device types and what a device refers to: statuses, platforms, locations, roles, tags and IP addresses.
A device whose status, or configured credential domain field, the token may not view is skipped as unreadable. A NetBox
token that starts with `nbt_` is sent as a bearer token. Give `TokenProvider` instead of `Token` to fetch it from a
vault; it is asked for every request.

**Server releases.** The sources were written from the source code of NetBox 4.7.8 and Nautobot 3.3.2 (the lifecycle
source for Nautobot from Device Lifecycle app 4.3.0, the one for NetBox from the netbox-lifecycle plugin's source). They
are tested against recorded and invented answers, not against a running server, so try them against your release first.

**Connecting.** The address has to be `https`. `AllowInsecureHttp` accepts `http`, and then anyone on the path can read
the token and change the device addresses, which then receive device credentials within the allow list. Redirects are
not followed. An answer of 429, 502, 503 or 504 is retried up to three times. A refused token raises
`InventoryAuthenticationException`. A page that cannot be read fails the whole listing: a listing is never short
without saying so.

#### 20.1.1 Where device credentials go

Whoever edits the inventory chooses where device credentials are sent. A source therefore starts only with exactly one
of `AllowedHosts` and `AllowAnyHost`:

- `AllowedHosts` holds host name suffixes, addresses and CIDR ranges. An address is matched by addresses and ranges
  only, a name by names and suffixes only. `example.net` allows the name and what is below it, `.example.net` only what
  is below it. A range with host bits set, such as `192.0.2.1/24`, is refused.
- `AllowAnyHost` allows every host. Anyone who can change an address in the inventory then receives the credentials of
  that device's credential domain at an address of their choice.

#### 20.1.2 How a device becomes an entry

| Option | Default | What it sets |
|---|---|---|
| `HostSource` | `PrimaryIPv4` | The host: `PrimaryIPv4`, `PrimaryIPv6` or `Name`. |
| `PlatformMap` | empty | Device type by platform name, ignoring case. Nautobot falls back to the platform's Netmiko driver, else its network driver. |
| `CredentialDomainField`, `CredentialDomainMap` | none | The field (`role`, `tag`, `custom.<name>`, `site` on NetBox, `location` on Nautobot) and the domain of each of its values. Set both or neither. |
| `PortCustomField` | none | The custom field that holds the port. |
| `IncludedCustomFields` | empty | Custom fields that become `custom.<name>` attributes. |
| `Filters` | active devices | `Sites` (NetBox) or `Locations` (Nautobot), `Roles`, `Tags`, `Platforms` and `Statuses`. NetBox takes slugs, Nautobot names or ids. |

The server applies every filter except `Statuses`, which the source applies so that a device it leaves out is reported.
Every entry has the key `netbox:<source name>:<id>` or `nautobot:<source name>:<id>` and attributes such as
`manufacturer`, `model`, `partNumber`, `serialNumber`, `site` and `role` (`DeviceInventoryAttributes`). Nothing of a
device is read as a credential.

#### 20.1.3 Devices that are left out

A device that cannot become an entry does not fail the listing. `ListDetailedAsync` returns it in `SkippedDevices` with
one of these reasons, the log counts them (not those the status filter left out), and the lifecycle report lists them.

| Reason | When |
|---|---|
| `Unreadable` | The record, or what is needed of it, cannot be read. |
| `MissingName` | The device has no name. |
| `MissingAddress` | The chosen host field gives no usable address or name. |
| `InvalidField` | A field holds text that is refused, the port cannot be read, or the values of the credential domain field name two domains or are not plain values. |
| `HostNotAllowed` | The host is not on the allow list. |
| `StatusExcluded` | The status is not one of the filter. |
| `DuplicateName` | The name stands more than once, ignoring case. **Every** device of that name is skipped, because nobody can say which one a caller means. |

#### 20.1.4 A second server

The verb registers one source of a type. Add another server as an instance, with its own options and its own `Name`;
the name is part of every device key.

```csharp
NetBoxInventoryOptions lab = new() { Name = "netbox-lab", BaseAddress = new Uri("https://lab.example.net/"), Token = labToken };
lab.AllowedHosts.Add("lab.example.net");

state.AddInventorySource(new NetBoxInventorySource(Options.Create(lab)));
```

### 20.2 Merging sources

`CompositeDeviceInventorySource` merges sources, the one with the highest priority first. It is itself a source, so
register it instead of its members.

```csharp
NetBoxInventorySource netbox = new(Options.Create(netboxOptions));
FileDeviceInventorySource file = new(new DeviceInventoryFileOptions { Root = "/srv/nettiller/inventory", Path = "extra.csv" });

CompositeDeviceInventorySource fleet = new("fleet", [netbox, file], new CompositeInventoryOptions());
```

- Entries with the same device key are one device. Entries with the same name, ignoring case, are one device too, unless
  they are two entries of one source or come from the same server: two ids of one server are two devices.
- The first source that has a field wins it, and the attributes of all entries are combined.
- The credential domain, the port and the device type come from a later source only when its entry names the host that
  the device is listed with. A source that assigns domains but knows another address for a device does not supply them.
  Otherwise, whoever can edit an earlier source could have another device's credentials sent to a host of their choice.
- Entries merged with different hosts are listed in `MergeConflicts`.
- A name that would still stand twice keeps the device of the earlier source; the other is skipped as `DuplicateName`.
- Two differently filtered sources of one server cannot recognise a device they share, because keys carry the source
  name. It is listed once and also reported as skipped `DuplicateName`.
- Source names have to differ.

`OnSourceFailure` is `Fail` by default: the listing fails with the exception of the first source that cannot list.
`Skip` lists the devices of the others and names the failed source in `FailedSources`; it fails only when every source
does. Skipped devices, conflicts and failed sources are all in the listing and in the lifecycle report.

### 20.3 Caching

```csharp
CachedDeviceInventorySource cached = new(fleet, new InventoryCacheOptions
{
    TimeToLive = TimeSpan.FromMinutes(5),
    MaxStale = TimeSpan.Zero,
});

state.AddInventorySource(cached);
```

A listing is served from memory while it is younger than `TimeToLive` (5 minutes by default). After that the next call
reads again, and callers that arrive meanwhile share the read. When a read fails, the last listing is served with
`IsStale` set until it is older than `TimeToLive` plus `MaxStale` (1 hour by default; zero never serves a stale
listing). `RefreshAsync` reads at once. A refused token (`InventoryAuthenticationException`) drops the kept listing at
once.

Know the limits:

- **A reassigned address** gets the old device's credentials for up to `TimeToLive` plus `MaxStale`. Set `MaxStale` to
  zero where you push configuration.
- **During an outage**, once `TimeToLive` has passed, each call waits for a read to fail before it gets the stale
  listing, for a server source up to its `ListTimeout`.
- **A composite with `Fail`** stops at the first failure. A revoked token behind an unreachable source is then not seen,
  and its devices are served until `MaxStale` ends. With `Skip` they are dropped at once.
- **A composite with `Skip`** succeeds when some sources fail, so the cache keeps that shorter listing for
  `TimeToLive`.

### 20.4 Limits of a server listing

| Option | Default | What it bounds |
|---|---|---|
| `PageSize` | 500 | Items asked for in one request. |
| `MaxEntries` | 10,000 | Items of one collection. |
| `MaxResponseBytes` | 16 MiB | One answer. |
| `MaxListingBytes` | 128 MiB | All answers of one collection together. It bounds the memory of the items that are kept, which the two limits above do not: a parsed item can take several times its bytes, so lower it where that is too much. |
| `Timeout` | 30 seconds | One request. |
| `ListTimeout` | 5 minutes | One listing, every page and wait included. |

A listing over a limit fails.

### 20.5 Lifecycle dates and the replacement report

A lifecycle source states the end-of-support dates of hardware models. There are three: a file, NetBox with the
netbox-lifecycle plugin (`AddNetBoxLifecycleSource`) and Nautobot with the Device Lifecycle app
(`AddNautobotLifecycleSource`). The server ones take the same connection settings and limits as the inventory sources,
and need a token that may read the lifecycle records, device types and manufacturers. The `end_of_life` date that NetBox
4.7 added to device types is **not** read: lifecycle dates come from the netbox-lifecycle plugin only.

#### 20.5.1 The lifecycle file

```csharp
FileDeviceLifecycleSource dates = new(new DeviceLifecycleFileOptions { Root = "/srv/nettiller/lifecycle", Path = "hardware.csv" });
```

The file is CSV (a header row, then one row per model) or JSON (an array of objects). The columns and members are
`manufacturer`, `model`, `partNumber`, `endOfSale`, `endOfSoftwareMaintenance`, `endOfSecurityUpdates`,
`endOfSupport` and `reference`, with names matched ignoring case. `manufacturer` and `model` are required. Dates are
`yyyy-MM-dd`; leave a date empty when you do not know it.

```text
manufacturer,model,partNumber,endOfSale,endOfSoftwareMaintenance,endOfSecurityUpdates,endOfSupport,reference
ExampleCorp,EX-48,EX-48-P,2026-03-31,2027-03-31,2029-03-31,2031-03-31,https://example.net/notices/ex-48
```

An unknown or repeated column fails the file. A row that cannot be used is skipped and reported by its number. The file
is confined to `Root`, so give it a directory that only trusted principals can write. It is limited to 4 MiB, 10,000
rows and 1,024 characters a field by default.

**Filling it from a vendor feed.** Export the vendor's end-of-life notices and map their fields to the columns. For
Cisco, the EoX API (open to customers with the matching support contract) or its bulletins give:

| Column | Cisco EoX field |
|---|---|
| `partNumber` | `EOLProductID` |
| `endOfSale` | `EndOfSaleDate` |
| `endOfSoftwareMaintenance` | `EndOfSWMaintenanceReleases` |
| `endOfSecurityUpdates` | `EndOfSecurityVulSupportDate` |
| `endOfSupport` | `LastDateOfSupport` |
| `reference` | `LinkToProductBulletinURL` |

The API gives each date as an object with a `value`; write that value as `yyyy-MM-dd`. Set `manufacturer` and `model` to
the names your inventory uses.

#### 20.5.2 How a device is matched

A record matches by part number, **whatever the manufacturer**, so two vendors that share a part number would share
dates. Without a part number match it matches by manufacturer and model, ignoring case; a row that names another part
says nothing about a device whose part number no row has. Of two rows of one piece of hardware in one source the earlier
date counts. Across sources each date comes from the earliest source that states it, and a later source that states
another date is listed as a conflict.

The status follows the earlier of the end of security updates and the end of support: `Expired`, `ExpiringSoon` (within
`WarningMonths`, 12 by default) or `Supported`. A device with no matching record, or a record with neither date, is
`Unknown`, never `Supported`. The end of sale and of software maintenance do not decide the status.

#### 20.5.3 The report

```csharp
LifecycleReport report = await new LifecycleReportBuilder().BuildAsync(
    cached,
    [dates],
    new LifecycleReportOptions { WarningMonths = 18 },
    cancellationToken);

await using FileStream output = File.Create("lifecycle.md");
await LifecycleReportWriter.WriteMarkdownAsync(report, output, cancellationToken);
```

`WriteCsvAsync` and `WriteJsonAsync` write the same report. It classifies every device the inventory listed or skipped
for the current UTC date, and lists the skipped devices with their reason, skipped lifecycle rows, date conflicts, merge
conflicts, failed sources, the filters the servers applied and whether the listing is stale. A lifecycle source that
fails fails the report.
