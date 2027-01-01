# Lode native AOT sample

Writes a value with richer types (collections, a tuple, a flags enum, IP addresses, an end point, a subnet, a version and
a duration), reads it back and compares the two. The metadata comes from the Lode source generator, so nothing is found
by reflection and the program publishes with native AOT without warnings.

## Run

From the repository root:

```bash
dotnet run --project samples/Lode/NativeAot/Lode.Sample.NativeAot.csproj
```

Publish it as a native executable (needs the
[native AOT prerequisites](https://learn.microsoft.com/dotnet/core/deploying/native-aot/#prerequisites)):

```bash
dotnet publish samples/Lode/NativeAot/Lode.Sample.NativeAot.csproj -f net10.0 -r linux-x64
samples/Lode/NativeAot/bin/Release/net10.0/linux-x64/publish/GoldBull.Lode.Sample.NativeAot
```

## Sample output

The native executable prints the same as `dotnet run`:

```text
name: "core-sw-01"
address: @ip("2001:db8::1")
listener: "192.0.2.10:830"
subnet: "192.0.2.0/24"
protocols: [
  "Ssh"
  "NetConf"
]
firmware: "17.9.4"
vlans: [
  10
  20
  30
]
roles: [
  "core"
  "gateway"
]
counters: {
  errors: 0
  restarts: 2
}
location: [
  "lab"
  7
]
uptime: 1d6h
round trip: the same
```
