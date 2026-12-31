# Vendored gNMI and gNOI protocol definitions

The `.proto` files below `github.com/openconfig` are unmodified copies from four OpenConfig repositories. The package
generates internal message, client and server code from them at build time.

| Repository | Tag | Commit |
|---|---|---|
| `openconfig/gnmi` | v0.14.1 | `8b7dd494c4f6ff517431965d662621d8884bad0f` |
| `openconfig/gnoi` | v0.8.0 | `3d3c7f196a957397bb73e3c84c1ec67bbabad0be` |
| `openconfig/bootz` | v0.6.1 | `93f8eff167485d40e411306168a3650d87efc60d` |
| `openconfig/gnsi` | v1.9.0 | `97990782233b1dc4eeaa119bf74532f3411c374f` |

Each repository is licensed under the Apache License 2.0 and has no `NOTICE` file. The files keep the headers they have
upstream; `factory_reset.proto` has none.

Do not edit a file here: a test compares the SHA-256 of every `.proto` file with the pinned value, and `.gitattributes`
keeps the upstream line endings. To move to newer revisions, follow
[Refreshing the pin](../../../../../docs/dev/nettiller/gnmi-dependencies.md#refreshing-the-pin).
