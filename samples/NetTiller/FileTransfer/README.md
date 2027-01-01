# NetTiller file transfer

Uploads a file from memory over SCP with hash verification, shows that an identical upload is skipped, downloads the
file again and compares it. The server is an OpenSSH container that the sample starts and removes; its host key is
pinned.

## Run

```bash
dotnet run --project samples/NetTiller/FileTransfer
```

The exit code is 0 when every step behaved as expected.

## Needs

The .NET 10 SDK and a Docker-compatible engine. The sample pulls `lscr.io/linuxserver/openssh-server` at a pinned tag
on the first run; the image has its own licences. Containers are created with `GoldBull.Berth`; see its
[guide](../../../docs/guide/berth/index.md). Where the published port is not reachable through the default address (for
example WSL with an engine that runs on Windows), set `GB_BERTH_HOST_OVERRIDE=127.0.0.1`.

Usage guide: [NetTiller](../../../docs/guide/nettiller/index.md).
