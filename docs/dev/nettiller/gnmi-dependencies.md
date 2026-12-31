# NetTiller gNMI and gNOI dependencies

The packages, licences, protocol definitions and trimming results behind the
`GoldBull.NetTiller.Protocol.Gnmi` package. The package registers gNMI as an endpoint protocol and generates code from
the definitions; it has no client yet. Licences, revisions and measurements were read or taken on 31 December 2026.

## What the package depends on

gNMI and gNOI are gRPC services described in protocol buffers. The package takes the managed gRPC client and the
protobuf runtime, and generates its message, client and server types at build time from vendored `.proto` files. A
client for the two services is planned.

## Packages

Versions come from `Directory.Packages.props`.

| Package | Version | Licence | Shipped or referenced | Notice needed from GoldBull |
|---|---|---|---|---|
| `Grpc.Net.Client` | 2.85.0 | Apache-2.0 | referenced, not embedded | no |
| `Google.Protobuf` | 3.37.0 | BSD-3-Clause | referenced, not embedded | no |
| `Grpc.Tools` | 2.86.0 | Apache-2.0 | build only (`PrivateAssets=all`), not listed as a dependency | no |

These reach a consumer transitively:

| Package | Version | Licence | Shipped or referenced | Notice needed from GoldBull |
|---|---|---|---|---|
| `Grpc.Net.Common` | 2.85.0 | Apache-2.0 | referenced, not embedded | no |
| `Grpc.Core.Api` | 2.85.0 | Apache-2.0 | referenced, not embedded | no |
| `Microsoft.Extensions.Logging.Abstractions` | 10.0.16 | MIT | referenced, not embedded | no |
| `Microsoft.Extensions.DependencyInjection.Abstractions` | 10.0.16 | MIT | referenced, not embedded | no |

`GoldBull.NetTiller.Core` already references both `Microsoft.Extensions` packages, so they add nothing new.

All of these licences are permissive and can be used from an MIT repository; the Apache-2.0 parts stay under
Apache-2.0. The duties of Apache-2.0 section 4 and of BSD-3-Clause fall on whoever redistributes a library. GoldBull
does not redistribute these; an application that publishes the assemblies, including as native AOT or a single file,
does.

`Grpc.Tools` carries `protoc` 35.1 (BSD-3-Clause) and `grpc_csharp_plugin` (Apache-2.0). The linux-x64 binaries also
contain abseil-cpp (Apache-2.0), and `protoc` contains utf8_range (MIT). That list comes from inspecting strings in the
binaries, not their build files. The binaries run on the build machine only and are not distributed by GoldBull.

Not checked: known vulnerabilities, package signatures, the `Grpc.Tools` binaries for other platforms, the notice files
of the two `Microsoft.Extensions` packages, and any licence statement for the code `grpc_csharp_plugin` generates.
`THIRD-PARTY-NOTICES.md` names these libraries only as references that are not bundled, in the section for the
protocol definitions. Check the licences and that file again before adding or upgrading one of these packages.

## Vendored protocol definitions

The package needs 14 `.proto` files from four OpenConfig repositories, vendored unmodified. The set is larger than the
gNMI and gNOI repositories because gNOI's `os.proto` imports `bootconfig.proto`, which imports definitions from Bootz
and gNSI.

### Pinned revisions

| Repository | Tag | Commit |
|---|---|---|
| `openconfig/gnmi` | v0.14.1 | `8b7dd494c4f6ff517431965d662621d8884bad0f` |
| `openconfig/gnoi` | v0.8.0 | `3d3c7f196a957397bb73e3c84c1ec67bbabad0be` |
| `openconfig/bootz` | v0.6.1 | `93f8eff167485d40e411306168a3650d87efc60d` |
| `openconfig/gnsi` | v1.9.0 | `97990782233b1dc4eeaa119bf74532f3411c374f` |

gnoi v0.8.0 names the bootz and gnsi versions above, and bootz v0.6.1 names the same gnsi version and gnmi v0.14.1.

### Files

SHA-256 is over the upstream bytes, with LF line endings.

| Repository and path | SHA-256 | C# namespace |
|---|---|---|
| gnmi `proto/gnmi/gnmi.proto` | `45abf90bfee289544e2430c8ce1b5b10e4f851736a508ddba54d3cf12e82f7b7` | `Gnmi` |
| gnmi `proto/gnmi_ext/gnmi_ext.proto` | `b0e96bd0c540cf249512783ee5abeb3f0d05805115f18c7d714ac90316981e2e` | `GnmiExt` |
| gnoi `system/system.proto` | `fa5d4ff283af2178207dd94755ca5c901fd08a13ac44d28d8ae06a53cb8df30e` | `Gnoi.System` |
| gnoi `file/file.proto` | `9a2c133f0b745e5400ccb4c4ce0384e97854c38cb5445cd22dcde6414c01d971` | `Gnoi.File` |
| gnoi `os/os.proto` | `ad71f1e2e9a7cf6b4b0a88eabc872f45e2fd5867e6850fb441c43de9fe943a4c` | `Gnoi.Os` |
| gnoi `factory_reset/factory_reset.proto` | `72e950fa8d978a01d4289bcf631900077dc12e75cf45ec49751e25933a797a9f` | `Gnoi.FactoryReset` |
| gnoi `common/common.proto` | `45d64bbd89fd952cee3a83ee5657a14d534f09089f1ccd3c5088bd268c457f13` | `Gnoi.Common` |
| gnoi `types/types.proto` | `f2cfcaf19623b93e1ce5c075bd745ea0b81e6b982f0752e9fb8297da2b85c12b` | `Gnoi.Types` |
| gnoi `bootconfig/bootconfig.proto` | `b44a140adbd9870c919441f5e5972ce18dde8bea6e249971faf6f27d963debfe` | `Gnoi.Bootconfig` |
| bootz `proto/bootz.proto` | `3429ae2d14ebc1b28e6cb2808be60f68c5f67dea0cb0e1966dee17ff7c373e46` | `Bootz` |
| gnsi `authz/authz.proto` | `0b528a5befd033ca1be49a3936dae1eea3a7ddab6d74208626cd313d1ecddaab` | `Gnsi.Authz.V1` |
| gnsi `certz/certz.proto` | `76b83c8d5dce49be97a21f49c6bf700216059d61c658c1c0846fbfb5679e58ed` | `Gnsi.Certz.V1` |
| gnsi `credentialz/credentialz.proto` | `1716e50227b0569c6b442db5aeae9e74b017820dc9cde78df2891d31e7990fda` | `Gnsi.Credentialz.V1` |
| gnsi `pathz/pathz.proto` | `27d9bffb4c82ba8eb3abd3f1b79873a2c0cece0298d9bfc1fe055946d376988e` | `Gnsi.Pathz.V1` |

The files import each other as `github.com/openconfig/<repository>/<path>`, so the vendored folder has to keep that
layout. `gnsi/pathz/pathz.proto` imports `gnmi.proto`. The well-known types `any`, `descriptor`, `duration` and
`struct` come from the protobuf packages and are not vendored.

The files must stay byte-identical. `.gitattributes` converts text files to CRLF on checkout, so a `-text` rule
exempts the vendored files.

### Licence of the definitions

The `LICENSE` of each of the four repositories at the pinned commit is Apache License 2.0, and none has a `NOTICE`
file. 13 of the 14 files carry the Apache-2.0 header with a Google Inc. copyright line. `factory_reset.proto` has no
header and no copyright line, so only its repository's `LICENSE` covers it.

Apache-2.0 permits shipping the definitions and the code generated from them inside a package. The package has to:

- ship a copy of the Apache-2.0 licence
- keep the copyright and licence headers in any source it ships
- mark any changed file, which does not arise while the files stay unmodified

The section `OpenConfig gNMI and gNOI protocol definitions` of `THIRD-PARTY-NOTICES.md` names the four
repositories, their revisions, the licence and the copyright (2016 to 2024, Google Inc.), followed by the licence
text. The package ships it as `THIRD-PARTY-NOTICES.OpenConfig.md`. The package holds the generated code and not the
`.proto` files. It declares `MIT`, the NetTiller default, while the vendored files and the code generated from them
stay under Apache-2.0.

The four `LICENSE` files differ only in a leading blank line and in the placeholder brackets of the appendix. The
section quotes the one of `openconfig/gnmi`.

Contributor agreements and any patent position beyond the Apache-2.0 grant were not examined.

### Generated code

The generated types are internal to the package (`Access="Internal"` on the `Protobuf` items), so no OpenConfig type is
part of its public API. Client and server code is generated for `gnmi.proto` and for gNOI's `system`, `file`, `os` and
`factory_reset` (`GrpcServices="Both"`, and the tests use the server bases); every other file uses
`GrpcServices="None"`.

Some generated names clash with .NET names:

- the class `Gnoi.File.File` with `System.IO.File`
- the message `Gnmi.Path` with `System.IO.Path` under implicit usings (CS0104)
- the namespace `Gnoi.System`, which hides `System` inside `Gnoi`

Inside `GoldBull.NetTiller.Protocol.Gnmi`, refer to the generated namespace as `global::Gnmi`.

### Refreshing the pin

1. Choose the new gnoi release. Read its `go.mod` for the bootz, gnsi and gnmi versions, check that bootz's `go.mod`
   agrees, and resolve every tag to a commit.
2. Fetch the files by commit into a new empty folder and follow the `import` lines until nothing is missing.
3. Check each file's `git hash-object` against the upstream tree and record its SHA-256. Run the command outside this
   repository so that it uses the upstream hash format.
4. Compare file by file with the vendored copies. Read each `LICENSE` again, look for a new `NOTICE` file and check
   every header.
5. Replace the files byte for byte and regenerate with the pinned `protoc`.
6. Run the package's contract tests.
7. Update the revisions and hashes on this page and the section in `THIRD-PARTY-NOTICES.md`.

## Trimming and native AOT

A temporary program generated code from the 14 files and called a managed loopback server over TLS with a client
certificate. It was built with .NET SDK 10.0.405 (ILCompiler and ILLink 10.0.16) and the package versions above, and
published for linux-x64 and win-x64. The Windows run used Windows 10.0.26300 and Visual Studio Build Tools 2026 (MSVC
14.52.37025).

| Publish | linux-x64 warnings | win-x64 warnings | linux-x64 bytes | win-x64 bytes |
|---|---|---|---|---|
| native AOT | 0 | 0 | 9,644,248 | 9,330,688 |
| native AOT, client stack rooted | 0 | 0 | 12,766,296 | 12,746,240 |
| trimmed | 0 | 0 | 27,584,155 | 23,843,774 |
| trimmed, client stack rooted | 0 | 0 | 28,290,872 | 24,553,234 |

Warnings are the `IL2xxx` and `IL3xxx` codes. On both platforms every published program printed the same output as the
managed run.

The rooted publishes also analyze members that the program never calls, which is what matters for a library. The calls
made at run time were gNMI `Capabilities`, `Get`, `Set` (refused by the server) and a bidirectional `Subscribe`, and
gNOI `System.Time` and `File.Get`, plus the reflection-based protobuf APIs such as `JsonFormatter`, `JsonParser` and
`Any`. On linux-x64 an untrimmed self-contained publish, for comparison, was 84,470,359 bytes.

Not measured:

- arm64 and other runtime identifiers.
- At run time: gNOI OS, factory reset and boot configuration calls, compression, a retry that happens, DNS resolution
  or load balancing, and a real device.

Both platforms measured clean for the client stack, but the package makes no claim yet: its project file sets
`IsAotCompatible` to `false`, with the trim and AOT analyzers on. The claim follows once an AOT smoke host has exercised
the package, and keeping it then needs the analyzers and that host to stay clean.

A smoke host has to set `PublishAot` in its project file. Passed on the command line, the property also reaches the
`netstandard2.0` analyzer project in `src/foundation/CodeTools` and the publish fails (NETSDK1207).

Publishing native AOT on Windows needs the Visual Studio Installer folder on `PATH` for the publishing process.
Without it `vswhere.exe` is not found and the link step fails.

For the planned client: the measured program exported its PEM client certificate to PKCS#12 and loaded it again before
use, to avoid the problem Windows TLS has with in-memory keys. The package needs the same for
`ClientCertificatePem`. That requirement was not verified separately.

## Package-weight budget

The architecture tests hold this row, which is also in the
[budget table](../architecture.md#package-weight-budget). `Grpc.Tools` stays private (`PrivateAssets=all`), the project
declares no framework reference and it sets `IsAotCompatible` to `false`.

| Project | Project references | Package references |
|---|---|---|
| `NetTiller.Protocol.Gnmi` | `NetTiller.Core` only | exactly three: `Grpc.Net.Client`, `Google.Protobuf`, `Grpc.Tools` |
