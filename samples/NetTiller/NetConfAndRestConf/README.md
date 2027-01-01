# NetTiller NETCONF and RESTCONF

Model-driven operations over both management protocols, with certificates that are made for the run and server
certificates that are pinned:

- NETCONF over TLS against Netopeer2: capabilities, a dry run, an edit of the candidate datastore with commit, and a
  read with a subtree filter.
- RESTCONF against the Clixon example server: GET, a dry run of a PUT, then PUT, GET and DELETE.

## Run

```bash
dotnet run --project samples/NetTiller/NetConfAndRestConf
```

The exit code is 0 when every step behaved as expected.

## Needs

The .NET 10 SDK and a Docker-compatible engine. The sample pulls `sysrepo/netopeer2` and `clixon/hello` by digest on the
first run; the images have their own licences. Containers are created with `GoldBull.Berth`; see its
[guide](../../../docs/guide/berth/index.md). Where the published ports are not reachable through the default address (for
example WSL with an engine that runs on Windows), set `GB_BERTH_HOST_OVERRIDE=127.0.0.1`.

Usage guide: [NetTiller](../../../docs/guide/nettiller/index.md).
