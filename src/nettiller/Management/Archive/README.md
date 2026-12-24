# GoldBull.NetTiller.Management.Archive

A configuration archive for NetTiller. It captures the redacted configuration of a network device, keeps its versions in
a store and reports how they drift. It only reads devices.

The package is under construction. Register the archive with `UseGitArchive` or `UseArchive`, capture with
`ConfigArchiver` and get a drift report from `ConfigDriftAnalyzer`.

## Install

```shell
dotnet add package GoldBull.NetTiller.Management.Archive
```

## You also need

- `GoldBull.NetTiller.Core` (installed as a dependency).
- A protocol package and a driver package to read a device.
