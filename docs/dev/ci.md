# CI build, pipeline and coverage

### CI Build Scope

CI builds/tests/packs solution filters, not `dotnet-projects.slnx` directly. There are three:

- `dotnet-projects.linux.slnf` holds the projects for Linux and macOS. The `build` job, and so the test and `pack` jobs,
  the CodeQL scan and every leg of `build-other-os` except `windows-x64` use it.
- `dotnet-projects.windows-ci.slnf` holds the projects for Windows that CI can build: every project of the solution
  except `Sap.NCo` and `Sap.NCo.Tests`. The `windows-x64` leg of `build-other-os` builds it.
- `dotnet-projects.windows.slnf` holds every project for a Windows developer machine, `Sap.NCo` included, so it needs
  the SAP NCo binaries. CI does not build it.

What is left out, from which filter (in brackets), and why:

- `Sap.NCo` and `Sap.NCo.Tests` (Linux and Windows CI filters) require proprietary SAP NCo 3.1 binaries (`build/ref/sapnco31/`, see `build/ref/README.md`) that are
  licensed per S-user account and can't be restored in CI.
- `Sap.GuiScripting.Tests` and `Sap.GuiScripting.Testing.Tests` (Linux filter) target `-windows`, and the integration tests of
  `Sap.GuiScripting` (`[Trait("Category", "SapGui")]`) need a Windows desktop with SAP GUI installed. CI builds both on
  Windows and does not run them. The two libraries, `Sap.GuiScripting` and `Sap.GuiScripting.Testing`, need no SAP binary,
  are in both filters, and are packed.
- `WinNative.Tests` (`test/foundation/WinNative`, Linux filter) targets `-windows` and tests the P/Invoke declarations of
  `WinNative`; its privilege lookup round trip runs on Windows only. The `windows-x64` leg runs it. `WinNative` itself is
  in both filters.
- `NetTiller.Integration.AotSmoke` (`test/nettiller/Integration/AotSmoke`), `Json.AotSmoke` (`test/foundation/JsonAotSmoke`)
  and `Ssh.AotSmoke` (`test/ssh/AotSmoke`) (Linux filter) are executables, not test projects, and are not packable. The
  `aot-smoke` job publishes each native and runs it; the `windows-x64` leg only compiles them as managed code, except
  `Ssh.AotSmoke`, which it also publishes native and runs.

The `windows-x64` leg also runs the `LocalPathGuard` classes of `NetTiller.Core.Tests`, whose Windows-specific cases skip
elsewhere, `NetTiller.Protocol.RestConf.Tests` and `NetTiller.Protocol.NetConf.Tests`, because certificate handling and TLS differ on Windows, and the SSH test projects (`test/ssh`), because the SSH libraries are supported on Windows and Linux.
`Ssh.Interop.Tests` is the exception: all of its tests need Linux containers, so `test-ssh` alone runs it.

The benchmark projects under `benchmark/` are in all three filters: every build compiles them, and no job runs, tests or
packs one, nor carries its output to another job.

This is machine-enforced by `BuildSystemInvariantTests` in `test/architecture/Architecture.Tests.csproj`, which fails
the build if a filter ever drifts from the solution, or holds a project that references one left out of it.

Locally, `dotnet build dotnet-projects.slnx` still includes the SAP projects (`Sap.NCo` compiles only if
`build/ref/sapnco31/` is populated). Any PR touching `src/sap/**` must be built/tested locally before merge and noted in the PR
description. CI cannot build `Sap.NCo` (run `Sap.NCo.Tests` locally) and does not test `Sap.GuiScripting`. For `Sap.GuiScripting` that means `dotnet test` on
Windows; the integration tests skip when SAP GUI is not running, so run them against SAP GUI
7.40, 7.70, 8.00 and 8.10 before changing the supported range.

When adding a new project to `dotnet-projects.slnx`, add it to all three filters. Leave it out of one only when it does
not belong to that platform, or when CI cannot build or run it (an unrestorable binary, or software CI does not have),
and declare it in that filter's exclusion list in `BuildSystemInvariantTests`. A project that references a left-out one
is left out too.

A new test project also goes into the list of its product in the `build` job's `List the projects of each build archive` step in `build-and-publish.yml` (its guard fails
otherwise) and gets a `dotnet-test` step of its own in the job of that product ([which job runs which project](#which-job-runs-which-project)). A step that feeds the coverage gate sets
`coverage: true`, and the package it measures gets an entry in `coverage-thresholds.json` ([Coverage gate](#coverage-gate)).
A test project that only the Windows filters hold gets its step in `build-other-os` instead, which `CiJobRules` has to
allow.

### CI pipeline

`.github/workflows/build-and-publish.yml` (push and pull request on `main` and the [release branches](#release-branches),
`workflow_dispatch`, and a published release) checks the
file format once, builds once, tests from that build output, packs, and for a release publishes
([Releases and publishing](#releases-and-publishing)):

```
validate-format ─┬─► build-other-os  (the other OS/arch legs; build, and on windows-x64 the Windows and SSH tests)
                 ├─► berth-runtimes  (the Berth tests on the other runtimes; builds for itself; pack needs it)
                 └─► release-version ─► build   (ubuntu-x64; Release, archived)
                       ├─► test-foundation ─────────────────────────────┬─► coverage-gate ┐
                       ├─► test-nettiller, -drivers, -engines ──────────┤                 │
                       ├─► test-<product> (workflow, dtfx, opsrotaplus, │                 │
                       │                   logmgmt, servicenow, berth) ─┘                 │
                       ├─► test-ssh ──────────────────────────────────────────────────────┤
                       ├─► test-architecture ─────────────────────────────────────────────┤
                       ├─► test-browser, test-browser-wasm ───────────────────────────────┤
                       ├─► test-nettiller-standalone ─────────────────────────────────────┼─► pack  (needs every other job:
                       ├─► test-nettiller-workflow, -workflow-docker ─────────────────────┤          packages only from a green run)
                       ├─► test-nettiller-dtfx, -dtfx-docker ─────────────────────────────┤
                       ├─► test-live (one leg per lab) ───────────────────────────────────┤
                       ├─► aot-smoke ─────────────────────────────────────────────────────┤
                       ├─► test-clab (one leg per lab) ───────────────────────────────────┤
                       └─► test-clab-dtfx (one leg per lab) ──────────────────────────────┘
pack ─► publish   (a published release only)
```

| Job | What it does |
|---|---|
| `validate-format` | Runs `scripts/pwsh/Validate-FileFormat.ps1` once (encoding/BOM, line endings, indentation, final newline); every other job waits for it. |
| `release-version` | Waits for `validate-format`; `build` waits for it. For a release it reads the version from the tag and fails when the release does not fit it ([Releases and publishing](#releases-and-publishing)); otherwise its outputs are empty. |
| `build` | `ubuntu-x64` only. Runs the self-tests of the coverage gate script (`Test-CoverageGate.ps1 -SelfTest`), the release version script (`Get-ReleaseVersion.ps1 -SelfTest`), the package content check (`Test-PackageContent.ps1 -SelfTest`), the frozen script manifest script (`Update-FrozenScripts.ps1 -SelfTest`) the container image script (`Get-ContainerImage.ps1 -SelfTest`, [Container images](#container-images)) and the expected-skip check (`Test-ExpectedSkips.ps1 -SelfTest`, see [Berth tests and expected skips](#berth-tests-and-expected-skips)), checks the database scripts against the manifest (`Update-FrozenScripts.ps1 -Check`; on a pull request also against the manifest of the base branch, whose entries may not change or vanish), restores and builds `dotnet-projects.linux.slnf` once in **Release** with `ContinuousIntegrationBuild=true` (warnings are errors, see `Directory.Build.props`), lists what each build archive holds, with a guard (every test project of the filter must land in exactly one archive), then packs, uploads and deletes the archives one at a time (`upload-build`). Last, it publishes the workflow WebAssembly client and Server host and uploads them as `publish-workflow`. Its last step runs the SSH tests that need root (`Category=Root`) with `scripts/pwsh/Invoke-SshRootTests.ps1`, in a throwaway container, and fails on a skipped test ([tests that need root](development-process.md#tests-that-need-root)). 50-minute timeout, 20 for that step. |
| `build-other-os` | The other OS/arch legs: restore and build, to catch platform-specific breakage. The `windows-x64` leg builds `dotnet-projects.windows-ci.slnf`, the others `dotnet-projects.linux.slnf`. Only `windows-x64` also tests: it runs `WinNative.Tests`, the `LocalPathGuard` classes of `NetTiller.Core.Tests`, `NetTiller.Protocol.RestConf.Tests` and the SSH test projects with `dotnet-test` and uploads the reports. The other legs test and upload nothing. The `windows-x64` leg also publishes the SSH command-line tool native for `win-x64` and runs the same script, and publishes `Ssh.AotSmoke` native for `win-x64`, runs it and compares its output with its `expected-output.txt`. |
| `test-<product>*`, `test-browser*`, `test-nettiller-standalone`, `test-nettiller-workflow*`, `test-nettiller-dtfx*` | The test jobs ([which job runs which project](#which-job-runs-which-project)). Each checks out the same commit, fetches the archive it needs (`fetch-build`), and runs its projects with `dotnet-test`, one project and one trait category per step. A job whose tests start containers first requires `docker info` to succeed, so that they cannot all skip. |
| `test-clab` | Matrix over the lab families of the `ContainerLab/` folder of `NetTiller.Integration.Workflow.Tests`, one runner per leg: `Lab=VyOS`, `Lab=Mixed`, `Lab=SrLinux`, `Lab=MikroTik` (`mikrotik`, a real RouterOS 7 Cloud Hosted Router with no data link), and `other` (every other `Category=ContainerLab` class; it excludes the four named families and `Lab=Gated` by `--filter-not-trait`, and `CiTimeoutTests` fails when a leg and an exclusion do not pair up). Each leg has a `timeout-minutes` of its own ([Timeouts of the lab jobs](#timeouts-of-the-lab-jobs)). The VyOS and Mixed legs first pull the VyOS image and the `mikrotik` leg the RouterOS image, and say in the job summary when that fails, because those tests then skip. |
| `test-clab-dtfx` | The same lab-family matrix for the `ContainerLab/` folder of `NetTiller.Integration.DTFx.Tests`: `Lab=VyOS`, `Lab=Mixed`, `Lab=SrLinux`, `Lab=MikroTik` and `other`, one runner per leg. |
| `test-live` | Matrix over the lab families of the router classes of the live tier of `NetTiller.Integration.Standalone.Tests` (`Category=ContainerLab`), one runner per leg: `Lab=MikroTik` (`mikrotik`, a real RouterOS 7 Cloud Hosted Router) and `other` (every other `Category=ContainerLab` class, a real FRRouting, Nokia SR Linux and VyOS node; it excludes the RouterOS family and the Gated tier by `--filter-not-trait`). Each node is deployed by ContainerLab and driven through the public NetTiller API only. (The Linux sshd class of the tier carries `Category=Docker` alone and runs in `test-nettiller-standalone`.) The `other` leg checks that the VyOS image can be pulled and the `mikrotik` leg that the RouterOS image can, and each says so in the job summary when it cannot, because the class then skips and does not cover its platform. 25-minute timeout, one literal for both legs. |
| `aot-smoke` | Publishes `NetTiller.Integration.AotSmoke`, `Json.AotSmoke` and `Ssh.AotSmoke` native for `linux-x64` from source (trimming and AOT warnings are errors), runs each native binary and the same program as managed code, and compares both outputs of each with its `expected-output.txt`. It first checks for `clang` and the zlib headers and fails with the reason when the runner lacks them. The three projects are left out of the Linux solution filter because this job builds them. 30-minute timeout; details in [Native-AOT smoke host](#native-aot-smoke-host). It also publishes the SSH command-line tool (`Apps.Cli.Ssh`) native and runs each of its commands (`test/apps/Cli/Ssh/Invoke-PublishSmoke.ps1`). |
| `berth-runtimes` | Waits for `validate-format` only and builds for itself. Calls `berth-runtimes.yml`: the Berth tests on every runtime but the Docker of Ubuntu ([Berth tests](#berth-tests-and-expected-skips)). `pack` needs it. |
| `coverage-gate` | Runs after `test-foundation`, `test-nettiller`, `test-nettiller-drivers`, `test-nettiller-engines`, `test-workflow`, `test-workflow-api`, `test-workflow-brokers`, `test-workflow-storage`, `test-dtfx`, `test-opsrotaplus`, `test-logmgmt`, `test-servicenow` and `test-berth`; the legs listed in [Coverage gate](#coverage-gate) collect coverage, and it gates the Cobertura files they upload against `coverage-thresholds.json`, see [Coverage gate](#coverage-gate). |
| `pack` | Runs after every other job passes, the coverage gate included: `dotnet pack … -c Release --no-build` over the build output, checks the packages with `Test-PackageContent.ps1` (the files that `package-content.json` lists, such as the fonts, style sheets and scripts of the UI packages and the schema scripts of the store packages; a read-me and the icon `package-icon.png` in every package; the license expression `MIT`, the `LICENSE` file, and the tag `GoldBull` with at least one more tag) and that every `GoldBull.*.dll` under `lib/` and `analyzers/` of every package has a non-empty PDB beside it (third-party and satellite assemblies are not checked). For a build of `main`, a release branch or a release it then attests the build provenance of each package. It writes an SBOM and uploads the packages and the SBOM ([Releases and publishing](#releases-and-publishing)). They include the tool package of one application, `GoldBull.Apps.Cli.TextExtract` (command `textextract`; [architecture](architecture.md#package-management-rules)). |
| `publish` | For a release only, after `pack`: pushes the packages to GitHub Packages and nuget.org, in the GitHub environment `publish`. |

#### Which job runs which project

Test jobs are cut by product. A project belongs to a job of the product whose code it tests, and its folder tells
which: the folder below `test/` names the product, while an app or a sample belongs to the product it runs or
demonstrates. Hermetic and Docker tests share a job. Two kinds of test have jobs of their own, because their runners
differ: the browser tests, and the integration hosts of NetTiller with their ContainerLab labs.

**A job that runs longer than 30 minutes is cancelled** (`build` has 40; the `windows-x64` leg of `build-other-os`, which also
tests and publishes, has 60, and each of its test runs is ended after 10; the `macos-x64` leg, whose build alone
takes over 20 minutes, has 60 too). Work that does not fit with room to spare is split further, by
folder (or, for one integration project, by tier), and the new job gets a row here. `CiJobTests` (`test/architecture`)
fails when a step sits in another job than its folder's (the Windows steps of `build-other-os` excepted), when a test project of the Linux solution filter has no step, when an SSH test project has none in `build-other-os` (`Ssh.Interop.Tests` excepted), or when one that only the Windows CI filter holds has none in `build-other-os` (the tests of the two SAP GUI scripting packages excepted). The projects it may not run are listed in `CiJobRules` ([Berth tests](#berth-tests-and-expected-skips));
`CiJobRules` there holds the folder-to-job map, so a new top-level folder under `test/` needs an entry.

| Job | Test projects |
|---|---|
| `test-architecture` | `Architecture.Tests`: the rules of the repository itself, which no product owns. |
| `build-other-os` | `WinNative.Tests`, the `LocalPathGuard` classes of `NetTiller.Core.Tests`, `NetTiller.Protocol.RestConf.Tests` and the SSH test projects (`Apps.Cli.Ssh.Tests` included, `Ssh.Interop.Tests` excepted), on the `windows-x64` leg only. The SSH tests that need SYSTEM (`Category=WindowsSystem`) are filtered out of the ordinary step and run by `scripts/pwsh/Invoke-SshSystemTests.ps1` through a scheduled task; a skip fails that step. |
| `test-foundation` | `test/foundation` (`ContainerLab.Tests` included, `WinNative.Tests` excepted), the database deployment tool (`Apps.Cli.Database.Tests`, `Docker` classes included) and the TextExtract converter app (`Apps.Cli.TextExtract.Tests`, followed by the lint of the bundled templates). `PostgreSQL.Tests` and `ContainerLab.Tests` run hermetic first, then `Category=Docker`. Feeds the coverage gate. |
| `test-workflow` | `test/workflow` (the PostgreSQL and in-memory stores and the UI included; the projects of `test-workflow-api`, `test-workflow-brokers` and `test-workflow-storage` excepted), `Apps.Workflow.Server.Tests`, the agent samples (`test/samples/Agents`) and the workflow demo (`test/samples/Web`, hermetic then Docker). Feeds the coverage gate. |
| `test-workflow-api` | `Workflow.Store.Http.Tests` and `Workflow.Api.Tests`, the two longest suites of the workflow product. Feeds the coverage gate. |
| `test-workflow-brokers` | `Workflow.Steps.Kafka.Tests`, `Workflow.Steps.RabbitMq.Tests`, `Workflow.Steps.ServiceBus.Tests` and `Workflow.Steps.Sqs.Tests`, the step libraries of message brokers, whose containers would not fit in the time of `test-workflow`. Feeds the coverage gate. |
| `test-workflow-storage` | `Workflow.Steps.S3.Tests` and `Workflow.Steps.AzureBlob.Tests`, the step libraries of object stores, whose containers would not fit in the time of `test-workflow`. Feeds the coverage gate. |
| `test-dtfx` | `test/dtfx` and the DTFx agent samples (`test/samples/DTFx`). Feeds the coverage gate. |
| `test-opsrotaplus` | `test/opsrotaplus` and `Apps.OpsRotaPlus.Server.Tests`. Feeds the coverage gate. |
| `test-logmgmt` | `test/logmgmt`. Feeds the coverage gate. |
| `test-servicenow` | `test/servicenow`. Feeds the coverage gate. |
| `test-ssh` | `test/ssh`, without the pending cases (see below the table). `Ssh.Interop.Tests` starts an OpenSSH container, so the job first requires a Docker engine. |
| `test-berth` | `test/berth` on the Docker of Ubuntu, one leg per batch of modules ([Berth tests](#berth-tests-and-expected-skips)). |
| `berth-runtimes` | `Berth.Tests` and module tests again, on the other runtimes. |
| `test-nettiller-drivers` | `test/nettiller/Drivers`: the vendor driver packages. Feeds the coverage gate. |
| `test-nettiller-engines` | `test/nettiller/Workflow`, `DTFx` and `Samples`: NetTiller on the two orchestration engines, and the samples that use it. Feeds the coverage gate. |
| `test-nettiller` | The rest of `test/nettiller` except its integration hosts. `NetTiller.Core.Tests` and `NetTiller.Protocol.Ssh.Tests` run hermetic first (`--filter-not-trait Category=Docker`), then `Category=Docker`. Feeds the coverage gate. |
| `test-browser-wasm` | `Apps.Workflow.Wasm.Selenium.Tests`: the browser tests of the Workflow host in its WebAssembly render mode, the trimmed publish test among them, which runs the Server host that `build` published. |
| `test-browser` | The other browser tests: `Apps.Workflow.Server.Selenium.Tests`, `Ui.CustomHost.Selenium.Tests` and `Ui.ShellApp.Selenium.Tests`, which run the Workflow Server host, the sample that hosts the workflow screens without the shell and the UI shell sample from the build output that the job's archive carries. `Ui.ShellApp.Selenium.Tests` runs twice, hermetic first, then `Category=Docker`: the approval demo over the sample workflow API, the sample worker and PostgreSQL. |
| `test-nettiller-standalone` | `NetTiller.Integration.Standalone.Tests`, hermetic first, then `Category=Docker` without the `ContainerLab` classes (those run in `test-live`). |
| `test-nettiller-dtfx`, `test-nettiller-dtfx-docker` | `NetTiller.Integration.DTFx.Tests`: hermetic then `Slow` in the first job, `Docker` in the second, never `ContainerLab` (that tier is `test-clab-dtfx`). |
| `test-nettiller-workflow`, `test-nettiller-workflow-docker` | `NetTiller.Integration.Workflow.Tests`, split the same way, never `ContainerLab` (that tier is `test-clab`). Every test of the project starts the shared PostgreSQL container. |
| `test-clab` | `NetTiller.Integration.Workflow.Tests`, the `Category=ContainerLab` tier only, one lab family per leg. |
| `test-clab-dtfx` | `NetTiller.Integration.DTFx.Tests`, the `Category=ContainerLab` tier only, one lab family per leg. |
| `test-live` | `NetTiller.Integration.Standalone.Tests`, `Category=ContainerLab` only (the router classes of its `Live/` folder, the Gated tier excepted), one lab family per leg. |
| `aot-smoke` | `NetTiller.Integration.AotSmoke`, `Json.AotSmoke` and `Ssh.AotSmoke`, which are not test projects: executables that are published native, run, and compared with their `expected-output.txt`. |

An SSH test that is written before its code carries the trait `Category=Pending`. Every SSH test step, in `test-ssh`
and in `build-other-os`, passes `--filter-not-trait Category=Pending`, and `CiTestSelectionTests` (`test/architecture`)
fails when one does not. The runner fails a project in which no test is left to run, so each project keeps at least one
test without the trait.

The `build` job and the test jobs share three composite actions:

- `.github/actions/upload-build`: packs one archive (a zstd tarball of the `bin/Release` and `obj` directories of the
  projects that its list names, level 12), uploads it and deletes it before the next one is packed, so the runner's disk
  holds one archive at a time. It leaves out `IBM.Data.Db2.dll`, IBM's driver of the Db2 module tests, which may not be
  passed on. Level 12 gives output about a tenth smaller than the default level for a few more minutes
  of the `build` job. Level 19 is smaller again but several times slower, too slow for the 30-minute limit.

- `.github/actions/fetch-build`: restores the NuGet package cache, downloads the build-output artifacts whose name
  matches a pattern, and extracts them at the workspace root.
- `.github/actions/dotnet-test`: runs `dotnet restore <project> -p:ContinuousIntegrationBuild=true`, then
  `dotnet test --project <project> -c Release --no-build <filter>` with a TRX report under `artifacts/test-results`.
  With the input `coverage: true` it also writes a Cobertura file, `artifacts/coverage/<name>/<name>.cobertura.xml`
  (see [Coverage gate](#coverage-gate)).

`.github/actions/clean-storage` removes the preinstalled Java, Android and Swift SDKs through
`scripts/pwsh/Clear-RunnerStorage.ps1`, which refuses to run except on Linux under GitHub Actions, and reports the disk space before and
after, then gives the runner user back `/run/user/<uid>`, which the root run of the script can leave unreadable for
the first `dotnet` command (EACCES on the `NuGet-Migrations` mutex), and lists its owner. The `build` job and the C# leg of the CodeQL workflow use it, after their checkout.

`.github/actions/fetch-ntc-templates` clones ntc-templates at the tag in `NTC_TEMPLATES_VERSION` and sets
`NTC_TEMPLATES_TESTS_DIR`, so the conformance tests over the full upstream fixture tree run. `test-foundation` and
`test-nettiller` use it. The fixtures are not stored in the repository; a clone that fails fails the job.

Rules the workflow follows, and that a change to it must keep. It follows the CI rules of `dotnet:msbuild` (build once,
one project and one trait category per step, extract archives at the same workspace path, restore before each
`--no-build` test, a Docker-needing job checks the engine first, `|| true` on diagnostics only). The path matters here
because `TextExtract.Tests` and `Apps.Cli.TextExtract.Tests` bake absolute paths into their assembly at build time
(`[AssemblyMetadata]`). The repository specifics:

- **`aot-smoke` is the exception to "build once; never build in a test job".** It publishes the smoke hosts native, and
  builds their managed twins, itself, because the hosts are not in the Linux solution filter and a native publish is not the
  Release build output; nothing it builds is tested or packed.
- **CI publishes the workflow hosts for the trimmed publish test.** After its archives, the `build` job publishes the
  WebAssembly client and the Server host and uploads them as `publish-workflow`; `test-browser-wasm` downloads them and
  sets `WORKFLOW_TRIMMED_SERVER_PUBLISH`, so `WasmTrimmedPublishTests` (`Apps.Workflow.Wasm.Selenium.Tests`) runs
  against the published Server host. It is the one check that the routes built at start-up survive the trimmer
  ([how to run it locally](ui/workflow-screens.md#routes-are-built-when-the-application-starts)).
- **An archive also carries the static asset folders its web hosts open.** Run from its build output in `Development`, a
  host does not start when a folder that its `*.staticwebassets.runtime.json` names is missing. The list step therefore
  adds the apps, samples, test projects and UI libraries that hold those folders (`asset_hosts` and the `*_hosts` lists).
- **Every `Category=ContainerLab` class carries exactly one `Lab` trait.** `LabTraitCoverageTests` (hermetic) fails
  when one has none, so a new live class cannot fall outside every `test-clab` leg. The standalone project has a guard of
  its own (`LiveTraitCoverageTests`): a router class carries `Category=ContainerLab`, one `Lab` trait and `Category=Docker`,
  so that `test-live` selects it and the hermetic and Docker steps of `test-nettiller-standalone` never deploy a lab.
- **CI never selects `Lab=Gated`.** The tier's images come from a vendor account, so a hosted runner cannot have them.
  No leg has the family, every catch-all (`other`) leg of `test-clab`, `test-clab-dtfx` and `test-live` excludes it
  (`--filter-not-trait Lab=Gated`), and `NeverSelectedFamilies` in `test/architecture` is the one list both rules read:
  `CiTimeoutTests` (no leg selects the family, every catch-all excludes it) and `CiTestSelectionTests` (it evaluates the
  filter of every test step of the projects that hold lab classes against a class with `Category=Docker`,
  `Category=ContainerLab` and `Lab=Gated`, matrix legs expanded, and fails for each step that would run it; a step
  without a filter selects everything). A new test step of a lab project, or a new catch-all, must keep both green.
- **Only the legs that feed the coverage gate collect coverage.** The `dotnet-test` action takes a `coverage` input
  (default `false`); the legs listed in [Coverage gate](#coverage-gate) pass `coverage: true`, and no filter,
  exit-code handling or TRX report of a leg changes with it. Each job that runs such a leg uploads the Cobertura files as
  `coverage-<job suffix>`; the `coverage-gate` job waits for all of those jobs and `pack` waits for the gate.
  `CoverageGateConfigurationTests` (`test/architecture`) keeps this wiring in step with the thresholds file.
- **The workflow has two `|| true`, both on diagnostics:** the `diff` of the project-list guard, which is
  followed by `exit 1`, and the summary list of trimming diagnostics, in a step that runs only after a failure. This is
  a convention of the workflow file: nothing in `test/architecture` checks it (`CiTimeoutTests` reads timeouts and lab
  filters only), so a change to `build-and-publish.yml` is reviewed against it.

The VyOS lab's image (`ghcr.io/gold-bull/vyos-stream:latest`, unless `NETTILLER_IT_VYOS_IMAGE` names another) may not
be pullable with the workflow token; an image the registry denies or does not know makes the VyOS tests skip, not fail.
The RouterOS lab of the standalone live tier works the same way: its image
(`evilfreelancer/docker-routeros@sha256:f8a8fd412668f5e995d239621caa98b70ba178d2fb0f6eb938fe977e97b166d9`, unless
`NETTILLER_IT_MIKROTIK_IMAGE` names another) is anonymously pullable, and one the registry denies or does not know makes the
RouterOS class skip, not fail.

#### Container images

containerlab and Testcontainers pull an image once, so a registry that limits pulls (`toomanyrequests`) or does not
answer for a moment fails a lab or a test. A job whose tests start containers therefore first pulls their images with
`scripts/pwsh/Get-ContainerImage.ps1`: five attempts, the wait doubling from 15 seconds with jitter; a refusal that a
retry cannot change (denied, unknown image) is not retried. An image that is still missing fails the job, except the
VyOS and RouterOS images above, whose tests skip.

- A step names its images (`-Name Postgres, ClabHelper`); the lab matrices list them in the `images` key of each leg.
- The script holds no tag. Each name lists the source files that declare the image and reads the reference from them, and
  it fails when those files differ. The `build` job runs `-SelfTest`, which resolves every name.
- A test that starts a new image adds its source file to the script's table and its name to the jobs that run the test.
  No check finds a job that lacks a name: the image is then pulled by the test itself, without retries.
- The images are not cached between runs, and the Testcontainers resource reaper's image is not pulled ahead.

#### Timeouts of the lab jobs

Every job has a `timeout-minutes`, and no job may run longer than 30 minutes
([which job runs which project](#which-job-runs-which-project)). The lab values (the first six rows) are starting points, to be tuned from measured
runs ([the measured costs of the ContainerLab tier](containerlab/integration-tier.md#105-measured-costs)); `CiTimeoutTests` pins their shape (a positive whole
number, literal or taken from the matrix; it covers `test-live`, `test-clab` and `test-clab-dtfx` only) and not the
numbers. The last row, `aot-smoke`, is listed for completeness; no test pins it.

| Job | Leg | `timeout-minutes` |
|---|---|---|
| `test-clab`, `test-clab-dtfx` | `vyos` | 30 |
| `test-clab`, `test-clab-dtfx` | `mixed` | 30 |
| `test-clab`, `test-clab-dtfx` | `srlinux` | 30 |
| `test-clab`, `test-clab-dtfx` | `mikrotik` | 25 (the Workflow class took 7 min 14 s and 7 min 35 s and the Durable Task class 7 min 1 s and 6 min 55 s, the lab's boot included; the limit is double that plus the image pulls) |
| `test-clab`, `test-clab-dtfx` | `other` | 30 |
| `test-live` | `mikrotik`, `other` | 25, one literal for the job (the three router classes of the `other` leg took 6 min 6 s in one local run; the limit is double that plus the image pulls; the `mikrotik` leg runs one class) |
| `aot-smoke` | | 30 |

#### Berth tests and expected skips

The Berth tests start containers, and they run on every runtime of the library. On `main`, a release branch, a pull
request and a release, all of these jobs gate the packages:

- `test-berth` of `build-and-publish.yml` runs them on the Docker of Ubuntu. It has one leg per batch of modules
  (`core`, `databases`, `relational`, `oracle`, `analytics`, `search`, `search-2`, `ai`, `cloud`, `document`,
  `sidecar`, `tooling`, `messaging`, `messaging-2`, `privileged` and `google`), each with its own build archive
  `build-berth-<leg>`, time limit and test steps.
  `test/berth/Modules/MongoDbAtlasLocal` is built with the `document` leg and never run: the search process of its image
  is licensed only to holders of a bought MongoDB Atlas subscription. Its tests that start the image are explicit, so a
  run of the solution does not start it either. The same holds for `test/berth/Modules/Couchbase`: running the Couchbase
  Server image accepts the license agreement of Couchbase. It also holds for `test/berth/Modules/RavenDb`: using the
  RavenDB image accepts the license agreement of RavenDB.
  `test/berth/Modules/Db2` is built with the `privileged` leg and never run: downloading or using its image accepts IBM's
  license agreement.
  `test/berth/Modules/DynamoDb` and `test/berth/Modules/Kusto` are built with the `cloud` leg and never run: DynamoDB
  Local is licensed to holders of an AWS account only, and the terms of the Kusto emulator forbid use for commercial,
  non-profit or revenue-generating activities. Their container tests are explicit.
  `test/berth/Modules/Seq` is built with the `tooling` leg and never run: running its image accepts the Seq agreement.
  Its test that starts the image is explicit, so a run of the solution does not start it either.
- `berth-runtimes.yml` runs every other runtime. `build-and-publish.yml` calls it as the job `berth-runtimes`, and
  `.github/workflows/berth.yml` calls it on a push to a `feature/**` or `track/worktree/**` branch that touches Berth,
  and by hand.

`berth.yml` also has a `docker` job, which stands in for `test-berth` on those branches: it builds `Berth.Tests` itself
and runs it, without the module tests. It also takes the lines of tests that are always skipped on that runner out of a
copy of the list of expected skips and expects the check to fail.

| Job of `berth-runtimes.yml` | Runtime | What it runs |
|---|---|---|
| `nerdctl` | `nerdctl`, Ubuntu | `Berth.Tests` in one leg, the PostgreSql and Redis module tests in the other |
| `wslc` | `wslc` | `Berth.Tests`, the port-forwarding tests in a step of their own |
| `wsl` | `wsl` | `Berth.Tests` |
| `wslc-modules`, `wsl-modules` | `wslc`, `wsl` | the module tests, in legs that group several projects |
| `selection` | none set | the choice of runtime by the library, routing, and cleanup after a kill |
| `network` | `wslc` and `wsl` legs | Linux and Windows containers on one network and in one compose project |
| `windows` | `windows` | the tests of `Berth.Tests` with `DockerPlatform=Windows` |

All jobs but `nerdctl` run on `windows-2025`. `nerdctl`, `wslc` and `wsl` leave out the `Category=Docker` tests, which
drive a Docker engine themselves, and tests that need something a runtime lacks skip. Port forwarding moves later
containers from `wslc` to `wsl`, hence the step of its own. The `wslc` leg of `network` also connects `wslc` and `wsl`
containers. The test steps of the Windows runners have a deadline, at which they list the command lines of the processes
of a hung run and stop it.

A hosted Windows job that starts WSL2 can freeze its VM
([runner-images issue 14938](https://github.com/actions/runner-images/issues/14938)). Then no step ends, no log is kept,
and the job is cancelled after its time limit: run the failed jobs again.

No job of `berth-runtimes.yml` has an `if:` or continues on error, because a skipped job or a hidden failure would not
fail the call, and `pack` has no `if:` (`CiJobRules`). A failed job leaves `pack` skipped, which GitHub counts as passed
for a required check, so a branch rule has to require the checks `Runtimes / Berth (...)` and not `Pack` alone.

A new module test project gets a step in a leg of `test-berth` and a place in a leg of both `wslc-modules` and
`wsl-modules`; `CiJobTests` fails otherwise.

Every Berth job runs `scripts/pwsh/Test-ExpectedSkips.ps1` after the tests. It fails on a skipped test that
`test/berth/expected-skips.txt` does not name for the runtime of the run, one `test name | runtime | reason` line per
test. Add the line, with the host condition as the reason, in the change that adds the skip.
`ExpectedSkipListRuleTests` fails on a malformed or repeated line and on a test that no longer exists.

The Berth test projects turn `DeterministicSourcePaths` off: tests find repository folders from `[CallerFilePath]`, which
a CI build would otherwise map to `/_/`.

### Releases and publishing

Publishing a GitHub release runs the whole pipeline at the release's tag and then pushes the packages. A release that
fails a test publishes nothing.

**The version** is the tag: `major.minor.patch` with an optional pre-release suffix and an optional leading `v`
(`3.0.0`, `v3.0.0-alpha.1`). The `build` and `pack` jobs get it as the environment variables `MajorVersion`,
`MinorVersion`, `PatchVersion` and `VersionSuffix`, which override the defaults of `Directory.Build.props`.
`release-version` (`scripts/pwsh/Get-ReleaseVersion.ps1`) fails the run, before anything is built, when:

- the tag is not such a version;
- its `major.minor.patch` differs from `MajorVersion`, `MinorVersion` and `PatchVersion` of `Directory.Build.props` in the
  tagged commit, so only a commit that [declares the version](#version-numbers) can be released;
- it has a suffix other than `rc` or `rc.<something>` and the release is not marked as a pre-release (a release candidate
  may be marked either way);
- the release title names a version with a suffix that differs from the tag;
- the tag has no suffix (a stable release) and `database/postgresql/frozen-scripts.json` is not frozen
  ([release checklist](#release-checklist)). A tag with a suffix, `rc` included, is not checked.

**Publishing** is the `publish` job, in the GitHub environment `publish`. It pushes to GitHub Packages first, with the
workflow's own token, and then to nuget.org. A version that is on a feed already is skipped, so a failed job can be run
again.

**Provenance and SBOM** are made by the `pack` job, which creates the files that `publish` pushes:

- `actions/attest` records a build-provenance attestation for each `.nupkg` of `artifacts/nupkg`, only for a build of
  `main`, a release branch or a release: an attestation stays in a public log, and the token of a fork cannot write one.
  The job has `id-token: write` and `attestations: write` for it.
- `sbom-tool` (the local tool `Microsoft.Sbom.DotNetTool` of `.config/dotnet-tools.json`) writes an SPDX SBOM, uploaded
  as the workflow artifact `sbom`. It reads the dependencies from the restore output below `src/`, so test and benchmark
  packages are not listed.
- The packages have no author signature. nuget.org adds its repository signature, so the file downloaded from there may
  differ byte for byte from the attested one. This is unconfirmed: compare the `sha256sum` of both on the first published
  pre-release. How a consumer checks a package: [Verifying the packages](../guide/getting-started.md#verifying-the-packages).

**Actions are pinned** by the full commit of a release, followed by a version comment (`@<commit> # v7`), in the
workflows and the composite actions. Only local actions (`./...`) are exempt. `WorkflowActionPinRuleTests`
(`test/architecture`) fails on a tag, a branch, a short commit or a missing comment. Dependabot updates the commit and
the comment ([dependency updates](#code-scanning-and-dependency-updates)). It does not update the tool manifest, so
update `sbom-tool` by hand, and the version and SHA-256 of the nerdctl bundle in `berth-runtimes.yml`.

Set up once, in the repository and on nuget.org:

1. A GitHub environment named `publish`. If it restricts the branches and tags that may deploy to it, allow the release
   tags. A required reviewer makes every publish wait for an approval.
2. The variable `NUGET_USER` of that environment (or of the repository): the nuget.org profile name, not the email address.
3. A [trusted publishing](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing) policy on nuget.org with
   the repository owner, the repository name, the workflow file `build-and-publish.yml` and the environment `publish`. nuget.org gives
   the job a key that lives for an hour, so no API key is stored.

#### Release branches

A release is made from a branch `release/X.Y`, one per minor line, cut from `main`. It holds the pre-releases, the stable
release and the patches of that line.

- A fix lands on `main` first and is cherry-picked to the release branch.
- The commits that set the version and write the release notes and the changelog stay on the release branch: they are
  never merged or copied to `main`.
- The owner decides when a release branch is cut.

#### Version numbers

A version is `major.minor.patch`, with a pre-release suffix until it is released (`3.0.0-alpha.2`).

- `main` declares the major version only: `MajorVersion` in `Directory.Build.props`, with `MinorVersion` and
  `PatchVersion` at `0`. It changes only for a new major version.
- A release branch declares the exact version in `MajorVersion`, `MinorVersion` and `PatchVersion`. The pre-release suffix
  is in the release tag only; the tag overrides the declared values, as described above, and must agree with them.

How the next version is chosen:

- While `X.Y.Z` has only pre-releases, every change for that line belongs to `X.Y.Z` and only the suffix moves
  (`alpha.2`, `alpha.3`, `beta.1`, `rc.1`). The minor and patch versions do not change, not even for a breaking change.
- After `X.Y.Z` is released without a suffix, a fix on `release/X.Y` raises the patch version there, and new features go
  into the next minor line, on a new branch.
- A breaking change after a release needs a new major version.
- A change to docs, CI or tests alone needs no new version.

#### Release notes and the changelog

Release notes are written only when the owner asks for them, on the release branch, never on `main`. A release with notes
has one file, `release-notes/<version>.md`, and one line in `CHANGELOG.md` at the repository root (newest first) that
links to it. The file links to the guide pages in the repository with relative links. The published guide has no changelog
page. The file is also the body of the GitHub release, where a relative link does not resolve.

The content comes from the commit history of the release branch since the previous release tag; changes to agent
instructions (`CLAUDE.md` and `.claude/`) are left out. The notes cover, in this order: highlights (in the owner's own
words), breaking changes with what to do about each, upgrade steps (database included), then what was added, changed and
fixed. Both files are committed before the release is tagged.

The owner creates the release, which starts the package publish:
`gh release create v<version> --target release/X.Y`, with `--prerelease` for an alpha or a beta, and
`--notes-file release-notes/<version>.md` when notes were written or `--generate-notes` when not.

The packages set no `PackageReleaseNotes`. Its value would be free text or an address. Committed files must not hold the
repository's own GitHub address, and the published site has no release-notes page per version, so there is nothing to
point to. `PackageProjectUrl` falls back to the repository address on purpose.

#### Release checklist

Two guards of the repository protect what has been committed and published: the frozen database scripts and the API
baseline. Nothing arms them by itself. Do the steps in this order.

1. **Before tagging the first stable release**, the database script manifest must be frozen:
   `pwsh scripts/pwsh/Update-FrozenScripts.ps1 -Freeze`, once, committed on `main`. `release-version` refuses a stable tag
   while the manifest is not frozen.
2. **Before tagging any release**, check that `pwsh scripts/pwsh/Update-FrozenScripts.ps1 -Check` passes. Every commit
   that adds a script lists it ([Adding a Script](sql.md#adding-a-script)), so it has nothing to add.
3. **After the stable release is on nuget.org**, set `ApiBaselineVersion` in `Directory.Build.props` and commit. Leave it
   empty before that: the baseline has to be a published package, so it cannot be part of the commit that is released.
   `main` takes `X.0.0`, the first stable release of its major, because a baseline cannot be above the declared version. A
   release branch takes the newest stable release of its line. From then on the `build` job, which has `ContinuousIntegrationBuild=true` and packs in Release, validates
   every package against its published one, and a breaking change fails the build. A local build is not affected, so an
   offline Release build keeps working. The `Restore` steps of the `build` and `pack` jobs already run with
   `-p:ContinuousIntegrationBuild=true`, so the baseline package is downloaded before the build and the pack compare
   with it; the first CI run after the change still needs to be watched. After each later stable release, move
   `ApiBaselineVersion` of that release branch to it. A release with an intended breaking change does this in the
   release that is allowed to break, not before it.

A packable project that has no package at that version, because it was added after the baseline or because it is built but
never published, fails its restore with NU1101. Set `<DisablePackageBaselineValidation>true</DisablePackageBaselineValidation>`
in its project file until its first release, then remove it. The rest of its package validation keeps running.

### Native-AOT smoke host

`NetTiller.Integration.AotSmoke` (`test/nettiller/Integration/AotSmoke`) is a console program, not a test project: the exit
code of the published program is the verdict. It references `NetTiller.Core`, the umbrella driver package
`NetTiller.Drivers` (which brings every vendor driver package), the transport packages `NetTiller.Protocol.Ssh` and
`NetTiller.Protocol.Telnet`, the endpoint protocol package `NetTiller.Protocol.RestConf`, `NetTiller.Health`,
`NetTiller.Leasing.InMemory`, `NetTiller.Resilience` and the four `NetTiller.Governance.*` packages, wires them the way an
application does, and drives them against a scripted Telnet device that it serves on the loopback interface (no Docker, no
external process). The RESTCONF client runs over an in-memory HTTP handler instead of a socket. What it proves is that the
code paths that are risky under trimming and ahead-of-time compilation (dependency injection of the client and the verbs, options bound and
validated by source generators, the driver registry, regular expressions, health checks, the parser chain, telemetry,
JSON, the feature catalog, leases) behave in a native binary exactly as they do in managed code. The steps are listed in
[the NetTiller native-AOT smoke host](nettiller/integration-tiers.md#138-the-native-aot-smoke-host); the workflow engine, the Durable Task layer and the
template-parsing projects (`NetTiller.Templates.TextExtract` and `TextExtract`) are outside the host by design.
`NetTillerAotSmokeRuleTests` keeps them out, pins the exact set of NetTiller references and requires the vendor packages to
arrive through the umbrella only.

- **Output.** Deterministic text only, the same in every build mode: the lines of `expected-output.txt`, stored with CRLF
  line endings (the program writes LF, so a comparison ignores carriage returns).
- **Exit code.** `0` every check held; `1` a check failed or a step threw; `2` the 4-minute deadline ended the run; `3`
  the argument `expect-native` was given but the program runs with dynamic code support, so it is not native.
- **Build flags.** The project sets `PublishAot`, `IlcTreatWarningsAsErrors` and `TrimmerSingleWarn=false`.

How CI runs it (the `aot-smoke` job, after `build`):

1. It checks that `clang` and the zlib headers exist and fails with the reason when the runner image lacks them.
2. It publishes the host native for `linux-x64` with the flags of a CI build:
   `dotnet publish test/nettiller/Integration/AotSmoke -c Release -f net10.0 -r linux-x64 -p:ContinuousIntegrationBuild=true`.
3. It runs the binary with `expect-native` and keeps its output.
4. **JIT parity run.** It builds the same program as managed code (`-p:PublishAot=false`), runs it with `dotnet`, and keeps
   that output too. This step runs even when the native run failed.
5. It compares both outputs with the expected file and with each other, after both runs, so that the failure says which
   kind it is (the expected-output triage of `dotnet:msbuild`). A stale file (an intended change of a text, a count or a
   device type) is regenerated from the managed output, keeping its CRLF line endings.
6. On a failure it lists the trimming and AOT diagnostics (`IL2xxx`, `IL3xxx`) of the publish log in the job summary, and
   it always uploads the `aot-smoke` artifact (the publish log and both outputs).

To run it locally (it needs `clang` and the zlib headers for the native publish):

```bash
dotnet publish test/nettiller/Integration/AotSmoke -c Release -f net10.0 -r linux-x64 -o artifacts/aot-smoke
artifacts/aot-smoke/GoldBull.NetTiller.Integration.AotSmoke expect-native > actual.txt
diff --strip-trailing-cr test/nettiller/Integration/AotSmoke/expected-output.txt actual.txt
```

`Json.AotSmoke` (`test/foundation/JsonAotSmoke`) is the same kind of program for the `Json` project. It
references `Json` and `Microsoft.Extensions.DependencyInjection` and runs the JsonLogic engine (built-in and text operators with their regular expressions, and the
opt-in extension operators), the JMESPath engine (built-in expressions and functions, the added ones included, the expression cache and analysis), and for each of
the two a custom extension point, an operator and a function, used without dependency injection (an engine built by hand) and
registered through the container by type and as an instance. It also runs JSON Pointer, JSON Patch, JSON Merge Patch and the
typed result methods. It follows the same rules as the NetTiller host: the expected output is written before the program, the project
sets the same build flags, the output is the same in every build mode, and the exit code is the verdict (`0` every check
held, `1` a check failed, `3` `expect-native` without a native build). CI publishes, runs and compares it in the steps
that follow the NetTiller ones, with the same triage, one comparison per host. To run it locally (the native publish needs
`clang` and the zlib headers; without them the managed form, `-p:PublishAot=false`, runs the same program):

```bash
dotnet publish test/foundation/JsonAotSmoke -c Release -f net10.0 -r linux-x64 -o artifacts/json-aot-smoke
artifacts/json-aot-smoke/GoldBull.Json.AotSmoke expect-native > actual.txt
diff --strip-trailing-cr test/foundation/JsonAotSmoke/expected-output.txt actual.txt
```

`Ssh.AotSmoke` (`test/ssh/AotSmoke`) is the same kind of program for the SSH libraries: a server and a client over the
loopback interface, with commands, SFTP and forwarding. It follows the same rules (exit code `0` every check held, `1` a
check failed, `3` `expect-native` without a native build). The `aot-smoke` job publishes, runs and compares it like the
other two, and the `windows-x64` leg of `build-other-os` publishes it native for `win-x64`, runs it and compares the
native output only. To run it locally:

```bash
dotnet publish test/ssh/AotSmoke -c Release -f net10.0 -r linux-x64 -o artifacts/ssh-aot-smoke
artifacts/ssh-aot-smoke/GoldBull.Ssh.AotSmoke expect-native > actual.txt
diff --strip-trailing-cr test/ssh/AotSmoke/expected-output.txt actual.txt
```

### Coverage gate

The gate measures line and branch coverage of the packages that `coverage-thresholds.json` lists:

- every NetTiller package except the lab bridge `NetTiller.ContainerLab` and the two PostgreSQL stores
  `NetTiller.Leasing.PostgreSQL` and `NetTiller.Management.Archive.PostgreSQL` (the group `NetTiller*` of the file names
  them);
- the Workflow, DTFx, LogMgmt and ServiceNow packages, the LogMgmt and Workflow PostgreSQL stores excepted;
- the twelve `OpsRotaPlus.Notifications.<Vendor>` packages, `OpsRotaPlus.Alerts`, `OpsRotaPlus.Api`,
  `OpsRotaPlus.Api.Client`, `OpsRotaPlus.Workflow` and `OpsRotaPlus.Workflow.Abstractions`, the two API packages fed by
  the `opsrotaplus-api` leg and the last two by the `opsrotaplus-workflow` leg;
- the foundation libraries `GoldBull.CodeTools` (the log-message generator), `GoldBull.Compliance.Abstractions`,
  `GoldBull.Http`, `GoldBull.Json`, `GoldBull.Logging.Abstractions`, `GoldBull.PostgreSQL`, `GoldBull.TextExtract`,
  `GoldBull.Ui`, `GoldBull.Ui.Abstractions`, `GoldBull.Ui.Shell` and `GoldBull.Ui.Shell.Server`;
- the connection libraries `GoldBull.Connections`, `GoldBull.Connections.Abstractions` and
  `GoldBull.Connections.PostgreSQL`, the last fed by its hermetic and its Docker leg;
- the database deployment tool `GoldBull.Apps.Cli.Database` and the converter app `GoldBull.Apps.Cli.TextExtract`.

These are not gated:

| Not gated | Reason |
|---|---|
| `Workflow.Store.PostgreSQL`, `OpsRotaPlus.PostgreSQL`, `LogMgmt.PostgreSQL`, `NetTiller.Leasing.PostgreSQL`, `NetTiller.Management.Archive.PostgreSQL` | their tests need a database, in the Docker tier |
| `OpsRotaPlus.Abstractions` | only interfaces and data types |
| `Apps.OpsRotaPlus.Server`, `Apps.Workflow.Server`, `Apps.Workflow.Wasm`, the samples | apps and demos, not libraries |
| the test libraries and `Workflow.Store.ConformanceKit` | they serve tests |
| `Apps.Cli.MemoryCleaner` | no leg collects its coverage |
| `Cli`, `ContainerLab`, `Utils`, `WinNative` (foundation), `Sap.*`, `Berth` and its modules | no leg collects their coverage |

The assemblies of this table that appear in a report are named under `ignoredPackages`. The run fails when a minimum is
missed. The minimums outside NetTiller were first measured without the Docker tiers, except `GoldBull.PostgreSQL`, which
is mostly tested in its Docker tier and is fed by both of its legs. `GoldBull.Workflow.Steps.Data` is fed by both of its
legs too, since its transaction step is tested against PostgreSQL, and so is `GoldBull.Workflow.Steps.Mail.MailKit`,
whose mailbox steps are tested against an IMAP server, `GoldBull.Workflow.Steps.Ssh`, whose SFTP file steps are tested
against an OpenSSH server, `GoldBull.Workflow.Steps.Ftp`, whose steps are tested against two FTP servers,
`GoldBull.Workflow.Steps.Kafka`, whose produce step is tested against a broker,
`GoldBull.Workflow.Steps.RabbitMq`, whose publish step is tested against a broker, `GoldBull.Workflow.Steps.ServiceBus`,
whose send step is tested against the Service Bus emulator, `GoldBull.Workflow.Steps.Sqs`,
whose send step is tested against ElasticMQ, `GoldBull.Workflow.Steps.S3`,
whose steps are tested against an S3 compatible server, and `GoldBull.Workflow.Steps.AzureBlob`, whose steps are tested
against the Azure Storage emulator. The
`workflow-api` and `workflow-store-http` legs run their whole project in CI, `Docker` classes included, and so does
`apps-cli-database`, whose minimums were measured with them and leave a few points of room. The other legs, the
integration projects and the ContainerLab tiers do not add a Docker-backed figure to the gate.

| Leg (`name` of the step) | Job | Test project | Selection |
|---|---|---|---|
| `apps-cli-database` | `test-foundation` | `Apps.Cli.Database.Tests` | the whole project |
| `apps-cli-textextract` | `test-foundation` | `Apps.Cli.TextExtract.Tests` | the whole project |
| `codetools-generator` | `test-foundation` | `CodeTools.Tests` | the whole project |
| `compliance-abstractions` | `test-foundation` | `Compliance.Abstractions.Tests` | the whole project |
| `logging-abstractions` | `test-foundation` | `Logging.Abstractions.Tests` | the whole project |
| `connections` | `test-foundation` | `Connections.Tests` | the whole project |
| `connections-postgresql-hermetic` | `test-foundation` | `Connections.PostgreSQL.Tests` | `--filter-not-trait Category=Docker` |
| `connections-postgresql-docker` | `test-foundation` | `Connections.PostgreSQL.Tests` | `--filter-trait Category=Docker` |
| `textextract-engine` | `test-foundation` | `TextExtract.Tests` | the whole project |
| `nettiller-acme` | `test-nettiller` | `NetTiller.Acme.Tests` | the whole project |
| `nettiller-dtfx` | `test-nettiller-engines` | `NetTiller.DTFx.Tests` | the whole project |
| `nettiller-dtfx-activities` | `test-nettiller-engines` | `NetTiller.DTFx.Activities.Tests` | the whole project |
| `nettiller-drivers-mikrotik` | `test-nettiller-drivers` | `NetTiller.Drivers.MikroTik.Tests` | the whole project |
| `nettiller-drivers-nokia` | `test-nettiller-drivers` | `NetTiller.Drivers.Nokia.Tests` | the whole project |
| `nettiller-drivers-paloalto` | `test-nettiller-drivers` | `NetTiller.Drivers.PaloAlto.Tests` | the whole project |
| `nettiller-drivers-juniper` | `test-nettiller-drivers` | `NetTiller.Drivers.Juniper.Tests` | the whole project |
| `nettiller-drivers-fortinet` | `test-nettiller-drivers` | `NetTiller.Drivers.Fortinet.Tests` | the whole project |
| `nettiller-drivers-huawei` | `test-nettiller-drivers` | `NetTiller.Drivers.Huawei.Tests` | the whole project |
| `nettiller-drivers-linux` | `test-nettiller-drivers` | `NetTiller.Drivers.Linux.Tests` | the whole project |
| `nettiller-drivers-frr` | `test-nettiller-drivers` | `NetTiller.Drivers.Frr.Tests` | the whole project |
| `nettiller-drivers-vyos` | `test-nettiller-drivers` | `NetTiller.Drivers.Vyos.Tests` | the whole project |
| `nettiller-drivers-arista` | `test-nettiller-drivers` | `NetTiller.Drivers.Arista.Tests` | the whole project |
| `nettiller-drivers-cisco` | `test-nettiller-drivers` | `NetTiller.Drivers.Cisco.Tests` | the whole project |
| `nettiller-drivers` | `test-nettiller-drivers` | `NetTiller.Drivers.Tests` | the whole project |
| `nettiller-governance-approval` | `test-nettiller` | `NetTiller.Governance.Approval.Tests` | the whole project |
| `nettiller-governance-auditchain` | `test-nettiller` | `NetTiller.Governance.AuditChain.Tests` | the whole project |
| `nettiller-governance-denylists` | `test-nettiller` | `NetTiller.Governance.DenyLists.Tests` | the whole project |
| `nettiller-governance-policyengine` | `test-nettiller` | `NetTiller.Governance.PolicyEngine.Tests` | the whole project |
| `nettiller-health` | `test-nettiller` | `NetTiller.Health.Tests` | the whole project |
| `nettiller-inventory` | `test-nettiller` | `NetTiller.Inventory.Tests` | the whole project |
| `nettiller-inventory-nautobot` | `test-nettiller` | `NetTiller.Inventory.Nautobot.Tests` | the whole project |
| `nettiller-inventory-netbox` | `test-nettiller` | `NetTiller.Inventory.NetBox.Tests` | the whole project |
| `nettiller-leasing-inmemory` | `test-nettiller` | `NetTiller.Leasing.InMemory.Tests` | the whole project |
| `nettiller-management-archive` | `test-nettiller` | `NetTiller.Management.Archive.Tests` | the whole project |
| `nettiller-management-compliance` | `test-nettiller` | `NetTiller.Management.Compliance.Tests` | the whole project |
| `nettiller-management-compliance-baselines` | `test-nettiller` | `NetTiller.Management.Compliance.Baselines.Tests` | the whole project |
| `nettiller-management-compliance-workflow-steps` | `test-nettiller` | `NetTiller.Management.Compliance.Workflow.Steps.Tests` | the whole project |
| `nettiller-management-compliance-dtfx-activities` | `test-nettiller` | `NetTiller.Management.Compliance.DTFx.Activities.Tests` | the whole project |
| `nettiller-profiles` | `test-nettiller` | `NetTiller.Profiles.Tests` | the whole project |
| `nettiller-telnet` | `test-nettiller` | `NetTiller.Protocol.Telnet.Tests` | the whole project |
| `nettiller-netconf` | `test-nettiller` | `NetTiller.Protocol.NetConf.Tests` | the whole project |
| `nettiller-netconf-workflow-steps` | `test-nettiller` | `NetTiller.Protocol.NetConf.Workflow.Steps.Tests` | the whole project |
| `nettiller-netconf-dtfx-activities` | `test-nettiller` | `NetTiller.Protocol.NetConf.DTFx.Activities.Tests` | the whole project |
| `nettiller-restconf` | `test-nettiller` | `NetTiller.Protocol.RestConf.Tests` | the whole project |
| `nettiller-restconf-workflow-steps` | `test-nettiller` | `NetTiller.Protocol.RestConf.Workflow.Steps.Tests` | the whole project |
| `nettiller-restconf-dtfx-activities` | `test-nettiller` | `NetTiller.Protocol.RestConf.DTFx.Activities.Tests` | the whole project |
| `nettiller-resilience` | `test-nettiller` | `NetTiller.Resilience.Tests` | the whole project |
| `nettiller-templates-textextract` | `test-nettiller` | `NetTiller.Templates.TextExtract.Tests` | the whole project |
| `nettiller-testing` | `test-nettiller` | `NetTiller.Testing.Tests` | the whole project |
| `nettiller-workflow` | `test-nettiller-engines` | `NetTiller.Workflow.Tests` | the whole project |
| `nettiller-workflow-steps` | `test-nettiller-engines` | `NetTiller.Workflow.Steps.Tests` | the whole project |
| `nettiller-core-hermetic` | `test-nettiller` | `NetTiller.Core.Tests` | `--filter-not-trait Category=Docker` |
| `nettiller-ssh-hermetic` | `test-nettiller` | `NetTiller.Protocol.Ssh.Tests` | `--filter-not-trait Category=Docker` |
| `http` | `test-foundation` | `Http.Tests` | the whole project |
| `json` | `test-foundation` | `Json.Tests` | the whole project |
| `postgresql-hermetic` | `test-foundation` | `PostgreSQL.Tests` | `--filter-not-trait Category=Docker` |
| `postgresql-docker` | `test-foundation` | `PostgreSQL.Tests` | `--filter-trait Category=Docker` |
| `ui` | `test-foundation` | `Ui.Tests` | the whole project |
| `ui-abstractions` | `test-foundation` | `Ui.Abstractions.Tests` | the whole project |
| `ui-shell` | `test-foundation` | `Ui.Shell.Tests` | the whole project |
| `ui-shell-server` | `test-foundation` | `Ui.Shell.Server.Tests` | the whole project |
| `workflow` | `test-workflow` | `Workflow.Tests` | the whole project |
| `workflow-steps-azureblob-hermetic` | `test-workflow-storage` | `Workflow.Steps.AzureBlob.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-azureblob-docker` | `test-workflow-storage` | `Workflow.Steps.AzureBlob.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-azuredevops` | `test-workflow` | `Workflow.Steps.AzureDevOps.Tests` | the whole project |
| `workflow-steps-connections` | `test-workflow` | `Workflow.Steps.Connections.Tests` | the whole project |
| `workflow-steps-crypto` | `test-workflow` | `Workflow.Steps.Crypto.Tests` | the whole project |
| `workflow-steps-data-hermetic` | `test-workflow` | `Workflow.Steps.Data.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-data-docker` | `test-workflow` | `Workflow.Steps.Data.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-files` | `test-workflow` | `Workflow.Steps.Files.Tests` | the whole project |
| `workflow-steps-ftp-hermetic` | `test-workflow` | `Workflow.Steps.Ftp.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-ftp-docker` | `test-workflow` | `Workflow.Steps.Ftp.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-github` | `test-workflow` | `Workflow.Steps.GitHub.Tests` | the whole project |
| `workflow-steps-gitlab` | `test-workflow` | `Workflow.Steps.GitLab.Tests` | the whole project |
| `workflow-steps-http` | `test-workflow` | `Workflow.Steps.Http.Tests` | the whole project |
| `workflow-steps-jira` | `test-workflow` | `Workflow.Steps.Jira.Tests` | the whole project |
| `workflow-steps-kafka-hermetic` | `test-workflow-brokers` | `Workflow.Steps.Kafka.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-kafka-docker` | `test-workflow-brokers` | `Workflow.Steps.Kafka.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-mail` | `test-workflow` | `Workflow.Steps.Mail.Tests` | the whole project |
| `workflow-steps-mail-mailkit-hermetic` | `test-workflow` | `Workflow.Steps.Mail.MailKit.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-mail-mailkit-docker` | `test-workflow` | `Workflow.Steps.Mail.MailKit.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-rabbitmq-hermetic` | `test-workflow-brokers` | `Workflow.Steps.RabbitMq.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-rabbitmq-docker` | `test-workflow-brokers` | `Workflow.Steps.RabbitMq.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-s3-hermetic` | `test-workflow-storage` | `Workflow.Steps.S3.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-s3-docker` | `test-workflow-storage` | `Workflow.Steps.S3.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-script` | `test-workflow` | `Workflow.Steps.Script.Tests` | the whole project |
| `workflow-steps-servicebus-hermetic` | `test-workflow-brokers` | `Workflow.Steps.ServiceBus.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-servicebus-docker` | `test-workflow-brokers` | `Workflow.Steps.ServiceBus.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-slack` | `test-workflow` | `Workflow.Steps.Slack.Tests` | the whole project |
| `workflow-steps-sqs-hermetic` | `test-workflow-brokers` | `Workflow.Steps.Sqs.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-sqs-docker` | `test-workflow-brokers` | `Workflow.Steps.Sqs.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-ssh-hermetic` | `test-workflow` | `Workflow.Steps.Ssh.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-ssh-docker` | `test-workflow` | `Workflow.Steps.Ssh.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-teams` | `test-workflow` | `Workflow.Steps.Teams.Tests` | the whole project |
| `workflow-steps-transform` | `test-workflow` | `Workflow.Steps.Transform.Tests` | the whole project |
| `workflow-steps-webhook` | `test-workflow` | `Workflow.Steps.Webhook.Tests` | the whole project |
| `workflow-ui` | `test-workflow` | `Workflow.Ui.Tests` | the whole project |
| `workflow-ui-approvals` | `test-workflow` | `Workflow.Ui.Approvals.Tests` | the whole project |
| `workflow-store-http` | `test-workflow-api` | `Workflow.Store.Http.Tests` | the whole project |
| `workflow-store-inmemory` | `test-workflow` | `Workflow.Store.InMemory.Tests` | the whole project |
| `workflow-triggers` | `test-workflow` | `Workflow.Triggers.Tests` | the whole project |
| `workflow-api` | `test-workflow-api` | `Workflow.Api.Tests` | the whole project |
| `workflow-analyzers` | `test-workflow` | `Workflow.Analyzers.Tests` | the whole project |
| `dtfx-core` | `test-dtfx` | `DTFx.Core.Tests` | the whole project |
| `dtfx-activities-data` | `test-dtfx` | `DTFx.Activities.Data.Tests` | the whole project |
| `dtfx-activities-http` | `test-dtfx` | `DTFx.Activities.Http.Tests` | the whole project |
| `dtfx-activities-mail` | `test-dtfx` | `DTFx.Activities.Mail.Tests` | the whole project |
| `dtfx-activities-ssh` | `test-dtfx` | `DTFx.Activities.Ssh.Tests` | the whole project |
| `opsrotaplus-notifications-azurenotificationhubs` | `test-opsrotaplus` | `OpsRotaPlus.Notifications.AzureNotificationHubs.Tests` | the whole project |
| `opsrotaplus-notifications-gmail` | `test-opsrotaplus` | `OpsRotaPlus.Notifications.Gmail.Tests` | the whole project |
| `opsrotaplus-notifications-outlook` | `test-opsrotaplus` | `OpsRotaPlus.Notifications.Outlook.Tests` | the whole project |
| `opsrotaplus-notifications-plivo` | `test-opsrotaplus` | `OpsRotaPlus.Notifications.Plivo.Tests` | the whole project |
| `opsrotaplus-notifications-sinch` | `test-opsrotaplus` | `OpsRotaPlus.Notifications.Sinch.Tests` | the whole project |
| `opsrotaplus-notifications-slack` | `test-opsrotaplus` | `OpsRotaPlus.Notifications.Slack.Tests` | the whole project |
| `opsrotaplus-notifications-smtp` | `test-opsrotaplus` | `OpsRotaPlus.Notifications.Smtp.Tests` | the whole project |
| `opsrotaplus-notifications-teams` | `test-opsrotaplus` | `OpsRotaPlus.Notifications.Teams.Tests` | the whole project |
| `opsrotaplus-notifications-telnyx` | `test-opsrotaplus` | `OpsRotaPlus.Notifications.Telnyx.Tests` | the whole project |
| `opsrotaplus-notifications-twilio` | `test-opsrotaplus` | `OpsRotaPlus.Notifications.Twilio.Tests` | the whole project |
| `opsrotaplus-notifications-vonage` | `test-opsrotaplus` | `OpsRotaPlus.Notifications.Vonage.Tests` | the whole project |
| `opsrotaplus-notifications-webhook` | `test-opsrotaplus` | `OpsRotaPlus.Notifications.Webhook.Tests` | the whole project |
| `opsrotaplus-alerts` | `test-opsrotaplus` | `OpsRotaPlus.Alerts.Tests` | the whole project |
| `opsrotaplus-api` | `test-opsrotaplus` | `OpsRotaPlus.Api.Tests` | the whole project |
| `opsrotaplus-workflow` | `test-opsrotaplus` | `OpsRotaPlus.Workflow.Tests` | the whole project |
| `logmgmt-grpc` | `test-logmgmt` | `LogMgmt.Grpc.Tests` | the whole project |
| `logmgmt-serilog` | `test-logmgmt` | `LogMgmt.Serilog.Tests` | the whole project |
| `servicenow-api-client` | `test-servicenow` | `ServiceNow.Api.Client.Tests` | the whole project |
| `servicenow-dtfx` | `test-servicenow` | `ServiceNow.DTFx.Tests` | the whole project |
| `servicenow-workflow` | `test-servicenow` | `ServiceNow.Workflow.Tests` | the whole project |

The `feeds` of each package in the thresholds file say which legs count for it, and several packages have more than one:
`GoldBull.NetTiller.Core` is fed by its hermetic leg, `nettiller-acme` and the leg of every vendor driver package; a vendor
driver package by its own leg and `nettiller-core-hermetic`; `GoldBull.NetTiller.Testing`, whose `Contracts` folder is
exercised by the contract suite runs of other test projects, by `nettiller-testing`, `nettiller-core-hermetic`,
`nettiller-ssh-hermetic`, `nettiller-telnet`, `nettiller-leasing-inmemory`, `nettiller-templates-textextract` and
`nettiller-acme`. Outside NetTiller, `GoldBull.Workflow.Api` is fed by `workflow-api` and `workflow-store-http`,
`GoldBull.Workflow` and `GoldBull.Workflow.Abstractions` by `workflow`, `GoldBull.LogMgmt.Abstractions` by
`logmgmt-grpc`, and each ServiceNow `Abstractions` package by the leg of its implementation. The umbrella `GoldBull.NetTiller.Drivers` is fed by `nettiller-drivers`. It and the Frr driver package
have no branch point, so their `branch` minimum is `null`, as is that of
`GoldBull.LogMgmt.Abstractions`.

- **Collection.** A leg passes `coverage: true` to the `dotnet-test` action, which adds
  `--coverage --coverage-output-format cobertura --coverage-output <workspace>/artifacts/coverage/<name>/<name>.cobertura.xml`
  (the coverage extension of Microsoft.Testing.Platform, referenced by every `.Tests` project through
  `test/Directory.Build.targets`). `<name>` is the `name` input of the step, is unique across the workflow, and is the leg's
  name in the thresholds file: lower-case words joined by hyphens.
- **Gate.** The `coverage-gate` job downloads `coverage-*` and runs `scripts/pwsh/Test-CoverageGate.ps1` (PowerShell 7, no
  module or tool). It prints one row per package, per top-level folder of a package and per group, and writes the same
  table to the job summary. The exit code is `0` or `1`. The `build` job runs the self-test of the script
  (`-SelfTest`: generated Cobertura fixtures, no test project).
- **`coverage-thresholds.json`** (repository root, schema 1) holds `tolerance` (percentage points), `excludePaths`
  (`*/obj/*` and generated files), `ignoredPackages`, per package `root`, `feeds` (the legs that feed it), `line`,
  `branch` and `folders` (each with `line` and `branch`), and `groups` of packages. The folder of a file is the first
  folder below the package `root`, or `(root)` for a file directly in it. A `null` or missing `branch` means the branches of
  that scope are not gated. A test report also holds the assemblies the tests reference (the other NetTiller packages, the
  workflow engine, `GoldBull.NetTiller.TestKit`, `GoldBull.ContainerLab.Testing`, foundation libraries), so each package
  lists the legs that feed it, and every assembly that is not gated is named under `ignoredPackages`. The script ignores keys
  it does not know (for example a `note`) and drops them when it rewrites the file.
- **Measuring rule.** Generated code and files below `obj` do not count. Lines are de-duplicated per file and line number
  and keep the highest hit count; a line keeps the branch figures of the single entry that covers the most branches. Legs
  that feed one package are merged by the same rule, so branches are not a union: when two legs each take a different
  branch of one line, the result is the better of the two entries, and a line counts as fully covered only if one entry
  takes all its branches.
- **Errors, each exit `1`:** a minimum missed; a package in a report that is neither listed nor ignored; a folder with
  files in the reports and no entry, or an entry whose folder has no file; a missing leg, or a feeding leg without the
  package; a file outside the package root; a branch minimum on a scope without branches.
- **Ratchet.** `-Update` raises every minimum to the measured value minus `tolerance` (percentage points, rounded down to
  one decimal; with the file's tolerance of 1.0 it raises a minimum to 99.0 at most) and never lowers one. A `null` branch
  minimum becomes a number once the scope has branches. It also adds the folders of a listed package that the reports have
  and the file lacks (a new package is listed by hand, with its `root` and `feeds`). It writes nothing when the reports and
  the file disagree in another way, for example a feeding leg has no report or a folder entry has no file.
  `-RatchetBaseline <file>` names the thresholds file of the base branch. On a pull request the `coverage-gate` job fetches
  that file (`git fetch --depth=1` of the base branch) and passes it: a minimum below the baseline's fails, and so does a
  baseline entry that is gone while its package or folder is still measured, so a lowered minimum fails on its own pull
  request and loosening the gate takes a deliberate step outside the normal flow. A push has no baseline (and neither has a
  pull request whose base branch lacks the file); the absolute minimums still hold. A failing gate blocks `pack`.
- **Keeping the file in step.** A new folder in a gated package fails the gate until the file has an entry. Run the
  coverage legs locally (below), then
  `pwsh scripts/pwsh/Test-CoverageGate.ps1 -CoverageDirectory artifacts/coverage -Update` and commit the file. Do the same
  after a change that raises coverage, so the gain is locked in. `CoverageGateConfigurationTests` (`test/architecture`)
  fails when a package root or folder in the file is gone, a minimum is not a percentage, a package is both gated and
  ignored, a feeding leg is not a step of `build-and-publish.yml` with `coverage: true` (or such a leg feeds no package), a leg name is
  duplicated or not lower-case words joined by hyphens, the `build` job lacks the self-test, the `coverage-gate` job lacks
  the gate step or does not wait for every job that runs a leg, a job that runs a leg does not upload `artifacts/coverage`,
  `pack` does not wait for the gate, or git would ignore the thresholds file.
- **Local run.** Build the test projects in Release, collect the way a leg does, then gate. A gate run with only some of
  the legs reports the missing ones as errors. `apps-cli-database`, `workflow-api` and `workflow-store-http` run as in
  CI and need a Docker engine for their `Docker` classes; without one, add `--filter-not-trait Category=Docker` to those
  lines (`GoldBull.Apps.Cli.Database` then misses its minimum).
  `postgresql-docker` needs the engine too, and without it `GoldBull.PostgreSQL` misses its minimum.
  `workflow-steps-azureblob-docker`, `workflow-steps-data-docker`, `workflow-steps-ftp-docker`, `workflow-steps-kafka-docker`,
  `workflow-steps-mail-mailkit-docker`, `workflow-steps-rabbitmq-docker`, `workflow-steps-s3-docker`,
  `workflow-steps-servicebus-docker`, `workflow-steps-sqs-docker` and `workflow-steps-ssh-docker` need it as well.

  ```bash
  dotnet build dotnet-projects.linux.slnf -c Release
  leg() { # leg <name> <test project> [extra dotnet test options]
    name="$1"; project="$2"; shift 2
    dotnet test --project "$project" -c Release --no-build "$@" \
      --coverage --coverage-output-format cobertura --coverage-output "$PWD/artifacts/coverage/$name/$name.cobertura.xml"
  }
  leg apps-cli-database test/apps/Cli/Database/Apps.Cli.Database.Tests.csproj
  leg apps-cli-textextract test/apps/Cli/TextExtract/Apps.Cli.TextExtract.Tests.csproj
  leg codetools-generator test/foundation/CodeTools/CodeTools.Tests.csproj
  leg compliance-abstractions test/foundation/Compliance/Abstractions/Compliance.Abstractions.Tests.csproj
  leg logging-abstractions test/foundation/Logging/Abstractions/Logging.Abstractions.Tests.csproj
  leg textextract-engine test/foundation/TextExtract/TextExtract.Tests.csproj
  leg nettiller-acme test/nettiller/Acme/NetTiller.Acme.Tests.csproj
  leg nettiller-dtfx test/nettiller/DTFx/NetTiller.DTFx.Tests.csproj
  leg nettiller-dtfx-activities test/nettiller/DTFx/Activities/NetTiller.DTFx.Activities.Tests.csproj
  leg nettiller-drivers-mikrotik test/nettiller/Drivers/MikroTik/NetTiller.Drivers.MikroTik.Tests.csproj
  leg nettiller-drivers-nokia test/nettiller/Drivers/Nokia/NetTiller.Drivers.Nokia.Tests.csproj
  leg nettiller-drivers-paloalto test/nettiller/Drivers/PaloAlto/NetTiller.Drivers.PaloAlto.Tests.csproj
  leg nettiller-drivers-juniper test/nettiller/Drivers/Juniper/NetTiller.Drivers.Juniper.Tests.csproj
  leg nettiller-drivers-fortinet test/nettiller/Drivers/Fortinet/NetTiller.Drivers.Fortinet.Tests.csproj
  leg nettiller-drivers-huawei test/nettiller/Drivers/Huawei/NetTiller.Drivers.Huawei.Tests.csproj
  leg nettiller-drivers-linux test/nettiller/Drivers/Linux/NetTiller.Drivers.Linux.Tests.csproj
  leg nettiller-drivers-frr test/nettiller/Drivers/Frr/NetTiller.Drivers.Frr.Tests.csproj
  leg nettiller-drivers-vyos test/nettiller/Drivers/Vyos/NetTiller.Drivers.Vyos.Tests.csproj
  leg nettiller-drivers-arista test/nettiller/Drivers/Arista/NetTiller.Drivers.Arista.Tests.csproj
  leg nettiller-drivers-cisco test/nettiller/Drivers/Cisco/NetTiller.Drivers.Cisco.Tests.csproj
  leg nettiller-drivers test/nettiller/Drivers/NetTiller.Drivers.Tests.csproj
  leg nettiller-governance-approval test/nettiller/Governance/Approval/NetTiller.Governance.Approval.Tests.csproj
  leg nettiller-governance-auditchain test/nettiller/Governance/AuditChain/NetTiller.Governance.AuditChain.Tests.csproj
  leg nettiller-governance-denylists test/nettiller/Governance/DenyLists/NetTiller.Governance.DenyLists.Tests.csproj
  leg nettiller-governance-policyengine test/nettiller/Governance/PolicyEngine/NetTiller.Governance.PolicyEngine.Tests.csproj
  leg nettiller-health test/nettiller/Health/NetTiller.Health.Tests.csproj
  leg nettiller-inventory test/nettiller/Inventory/NetTiller.Inventory.Tests.csproj
  leg nettiller-inventory-nautobot test/nettiller/Inventory/Nautobot/NetTiller.Inventory.Nautobot.Tests.csproj
  leg nettiller-inventory-netbox test/nettiller/Inventory/NetBox/NetTiller.Inventory.NetBox.Tests.csproj
  leg nettiller-leasing-inmemory test/nettiller/Leasing/InMemory/NetTiller.Leasing.InMemory.Tests.csproj
  leg nettiller-management-archive test/nettiller/Management/Archive/NetTiller.Management.Archive.Tests.csproj
  leg nettiller-management-compliance test/nettiller/Management/Compliance/NetTiller.Management.Compliance.Tests.csproj
  leg nettiller-management-compliance-baselines test/nettiller/Management/Compliance/Baselines/NetTiller.Management.Compliance.Baselines.Tests.csproj
  leg nettiller-management-compliance-workflow-steps test/nettiller/Management/Compliance/Workflow/Steps/NetTiller.Management.Compliance.Workflow.Steps.Tests.csproj
  leg nettiller-management-compliance-dtfx-activities test/nettiller/Management/Compliance/DTFx/Activities/NetTiller.Management.Compliance.DTFx.Activities.Tests.csproj
  leg nettiller-profiles test/nettiller/Profiles/NetTiller.Profiles.Tests.csproj
  leg nettiller-telnet test/nettiller/Protocol/Telnet/NetTiller.Protocol.Telnet.Tests.csproj
  leg nettiller-netconf test/nettiller/Protocol/NetConf/NetTiller.Protocol.NetConf.Tests.csproj
  leg nettiller-netconf-workflow-steps test/nettiller/Protocol/NetConf/Workflow/Steps/NetTiller.Protocol.NetConf.Workflow.Steps.Tests.csproj
  leg nettiller-netconf-dtfx-activities test/nettiller/Protocol/NetConf/DTFx/Activities/NetTiller.Protocol.NetConf.DTFx.Activities.Tests.csproj
  leg nettiller-restconf test/nettiller/Protocol/RestConf/NetTiller.Protocol.RestConf.Tests.csproj
  leg nettiller-restconf-workflow-steps test/nettiller/Protocol/RestConf/Workflow/Steps/NetTiller.Protocol.RestConf.Workflow.Steps.Tests.csproj
  leg nettiller-restconf-dtfx-activities test/nettiller/Protocol/RestConf/DTFx/Activities/NetTiller.Protocol.RestConf.DTFx.Activities.Tests.csproj
  leg nettiller-resilience test/nettiller/Resilience/NetTiller.Resilience.Tests.csproj
  leg nettiller-templates-textextract test/nettiller/Templates/TextExtract/NetTiller.Templates.TextExtract.Tests.csproj
  leg nettiller-testing test/nettiller/Testing/NetTiller.Testing.Tests.csproj
  leg nettiller-workflow test/nettiller/Workflow/NetTiller.Workflow.Tests.csproj
  leg nettiller-workflow-steps test/nettiller/Workflow/Steps/NetTiller.Workflow.Steps.Tests.csproj
  leg nettiller-core-hermetic test/nettiller/Core/NetTiller.Core.Tests.csproj --filter-not-trait Category=Docker
  leg nettiller-ssh-hermetic test/nettiller/Protocol/Ssh/NetTiller.Protocol.Ssh.Tests.csproj --filter-not-trait Category=Docker
  leg http test/foundation/Http/Http.Tests.csproj
  leg json test/foundation/Json/Json.Tests.csproj
  leg postgresql-hermetic test/foundation/PostgreSQL/PostgreSQL.Tests.csproj --filter-not-trait Category=Docker
  leg postgresql-docker test/foundation/PostgreSQL/PostgreSQL.Tests.csproj --filter-trait Category=Docker
  leg ui test/foundation/Ui/Ui.Tests.csproj
  leg ui-abstractions test/foundation/Ui/Abstractions/Ui.Abstractions.Tests.csproj
  leg ui-shell test/foundation/Ui/Shell/Ui.Shell.Tests.csproj
  leg ui-shell-server test/foundation/Ui/Shell/Server/Ui.Shell.Server.Tests.csproj
  leg workflow test/workflow/Workflow.Tests.csproj
  leg workflow-steps-azureblob-hermetic test/workflow/Steps/AzureBlob/Workflow.Steps.AzureBlob.Tests.csproj --filter-not-trait Category=Docker
  leg workflow-steps-azureblob-docker test/workflow/Steps/AzureBlob/Workflow.Steps.AzureBlob.Tests.csproj --filter-trait Category=Docker
  leg workflow-steps-azuredevops test/workflow/Steps/AzureDevOps/Workflow.Steps.AzureDevOps.Tests.csproj
  leg workflow-steps-connections test/workflow/Steps/Connections/Workflow.Steps.Connections.Tests.csproj
  leg workflow-steps-crypto test/workflow/Steps/Crypto/Workflow.Steps.Crypto.Tests.csproj
  leg workflow-steps-data-hermetic test/workflow/Steps/Data/Workflow.Steps.Data.Tests.csproj --filter-not-trait Category=Docker
  leg workflow-steps-data-docker test/workflow/Steps/Data/Workflow.Steps.Data.Tests.csproj --filter-trait Category=Docker
  leg workflow-steps-files test/workflow/Steps/Files/Workflow.Steps.Files.Tests.csproj
  leg workflow-steps-ftp-hermetic test/workflow/Steps/Ftp/Workflow.Steps.Ftp.Tests.csproj --filter-not-trait Category=Docker
  leg workflow-steps-ftp-docker test/workflow/Steps/Ftp/Workflow.Steps.Ftp.Tests.csproj --filter-trait Category=Docker
  leg workflow-steps-github test/workflow/Steps/GitHub/Workflow.Steps.GitHub.Tests.csproj
  leg workflow-steps-gitlab test/workflow/Steps/GitLab/Workflow.Steps.GitLab.Tests.csproj
  leg workflow-steps-http test/workflow/Steps/Http/Workflow.Steps.Http.Tests.csproj
  leg workflow-steps-jira test/workflow/Steps/Jira/Workflow.Steps.Jira.Tests.csproj
  leg workflow-steps-kafka-hermetic test/workflow/Steps/Kafka/Workflow.Steps.Kafka.Tests.csproj --filter-not-trait Category=Docker
  leg workflow-steps-kafka-docker test/workflow/Steps/Kafka/Workflow.Steps.Kafka.Tests.csproj --filter-trait Category=Docker
  leg workflow-steps-mail test/workflow/Steps/Mail/Workflow.Steps.Mail.Tests.csproj
  leg workflow-steps-mail-mailkit-hermetic test/workflow/Steps/Mail/MailKit/Workflow.Steps.Mail.MailKit.Tests.csproj --filter-not-trait Category=Docker
  leg workflow-steps-mail-mailkit-docker test/workflow/Steps/Mail/MailKit/Workflow.Steps.Mail.MailKit.Tests.csproj --filter-trait Category=Docker
  leg workflow-steps-rabbitmq-hermetic test/workflow/Steps/RabbitMq/Workflow.Steps.RabbitMq.Tests.csproj --filter-not-trait Category=Docker
  leg workflow-steps-rabbitmq-docker test/workflow/Steps/RabbitMq/Workflow.Steps.RabbitMq.Tests.csproj --filter-trait Category=Docker
  leg workflow-steps-s3-hermetic test/workflow/Steps/S3/Workflow.Steps.S3.Tests.csproj --filter-not-trait Category=Docker
  leg workflow-steps-s3-docker test/workflow/Steps/S3/Workflow.Steps.S3.Tests.csproj --filter-trait Category=Docker
  leg workflow-steps-script test/workflow/Steps/Script/Workflow.Steps.Script.Tests.csproj
  leg workflow-steps-servicebus-hermetic test/workflow/Steps/ServiceBus/Workflow.Steps.ServiceBus.Tests.csproj --filter-not-trait Category=Docker
  leg workflow-steps-servicebus-docker test/workflow/Steps/ServiceBus/Workflow.Steps.ServiceBus.Tests.csproj --filter-trait Category=Docker
  leg workflow-steps-slack test/workflow/Steps/Slack/Workflow.Steps.Slack.Tests.csproj
  leg workflow-steps-sqs-hermetic test/workflow/Steps/Sqs/Workflow.Steps.Sqs.Tests.csproj --filter-not-trait Category=Docker
  leg workflow-steps-sqs-docker test/workflow/Steps/Sqs/Workflow.Steps.Sqs.Tests.csproj --filter-trait Category=Docker
  leg workflow-steps-ssh-hermetic test/workflow/Steps/Ssh/Workflow.Steps.Ssh.Tests.csproj --filter-not-trait Category=Docker
  leg workflow-steps-ssh-docker test/workflow/Steps/Ssh/Workflow.Steps.Ssh.Tests.csproj --filter-trait Category=Docker
  leg workflow-steps-teams test/workflow/Steps/Teams/Workflow.Steps.Teams.Tests.csproj
  leg workflow-steps-transform test/workflow/Steps/Transform/Workflow.Steps.Transform.Tests.csproj
  leg workflow-steps-webhook test/workflow/Steps/Webhook/Workflow.Steps.Webhook.Tests.csproj
  leg workflow-ui test/workflow/Ui/Workflow.Ui.Tests.csproj
  leg workflow-ui-approvals test/workflow/Ui/Approvals/Workflow.Ui.Approvals.Tests.csproj
  leg workflow-store-http test/workflow/Store/Http/Workflow.Store.Http.Tests.csproj
  leg workflow-store-inmemory test/workflow/Store/InMemory/Workflow.Store.InMemory.Tests.csproj
  leg workflow-triggers test/workflow/Triggers/Workflow.Triggers.Tests.csproj
  leg workflow-api test/workflow/Api/Workflow.Api.Tests.csproj
  leg workflow-analyzers test/workflow/Analyzers/Workflow.Analyzers.Tests.csproj
  leg dtfx-core test/dtfx/Core/DTFx.Core.Tests.csproj
  leg dtfx-activities-data test/dtfx/Activities/Data/DTFx.Activities.Data.Tests.csproj
  leg dtfx-activities-http test/dtfx/Activities/Http/DTFx.Activities.Http.Tests.csproj
  leg dtfx-activities-mail test/dtfx/Activities/Mail/DTFx.Activities.Mail.Tests.csproj
  leg dtfx-activities-ssh test/dtfx/Activities/Ssh/DTFx.Activities.Ssh.Tests.csproj
  leg opsrotaplus-notifications-azurenotificationhubs test/opsrotaplus/Notifications/AzureNotificationHubs/OpsRotaPlus.Notifications.AzureNotificationHubs.Tests.csproj
  leg opsrotaplus-notifications-gmail test/opsrotaplus/Notifications/Gmail/OpsRotaPlus.Notifications.Gmail.Tests.csproj
  leg opsrotaplus-notifications-outlook test/opsrotaplus/Notifications/Outlook/OpsRotaPlus.Notifications.Outlook.Tests.csproj
  leg opsrotaplus-notifications-plivo test/opsrotaplus/Notifications/Plivo/OpsRotaPlus.Notifications.Plivo.Tests.csproj
  leg opsrotaplus-notifications-sinch test/opsrotaplus/Notifications/Sinch/OpsRotaPlus.Notifications.Sinch.Tests.csproj
  leg opsrotaplus-notifications-slack test/opsrotaplus/Notifications/Slack/OpsRotaPlus.Notifications.Slack.Tests.csproj
  leg opsrotaplus-notifications-smtp test/opsrotaplus/Notifications/Smtp/OpsRotaPlus.Notifications.Smtp.Tests.csproj
  leg opsrotaplus-notifications-teams test/opsrotaplus/Notifications/Teams/OpsRotaPlus.Notifications.Teams.Tests.csproj
  leg opsrotaplus-notifications-telnyx test/opsrotaplus/Notifications/Telnyx/OpsRotaPlus.Notifications.Telnyx.Tests.csproj
  leg opsrotaplus-notifications-twilio test/opsrotaplus/Notifications/Twilio/OpsRotaPlus.Notifications.Twilio.Tests.csproj
  leg opsrotaplus-notifications-vonage test/opsrotaplus/Notifications/Vonage/OpsRotaPlus.Notifications.Vonage.Tests.csproj
  leg opsrotaplus-notifications-webhook test/opsrotaplus/Notifications/Webhook/OpsRotaPlus.Notifications.Webhook.Tests.csproj
  leg opsrotaplus-alerts test/opsrotaplus/Alerts/OpsRotaPlus.Alerts.Tests.csproj
  leg opsrotaplus-api test/opsrotaplus/Api/OpsRotaPlus.Api.Tests.csproj
  leg opsrotaplus-workflow test/opsrotaplus/Workflow/OpsRotaPlus.Workflow.Tests.csproj
  leg logmgmt-grpc test/logmgmt/Grpc/LogMgmt.Grpc.Tests.csproj
  leg logmgmt-serilog test/logmgmt/Serilog/LogMgmt.Serilog.Tests.csproj
  leg servicenow-api-client test/servicenow/Api/Client/ServiceNow.Api.Client.Tests.csproj
  leg servicenow-dtfx test/servicenow/DTFx/ServiceNow.DTFx.Tests.csproj
  leg servicenow-workflow test/servicenow/Workflow/ServiceNow.Workflow.Tests.csproj
  pwsh scripts/pwsh/Test-CoverageGate.ps1 -CoverageDirectory artifacts/coverage
  pwsh scripts/pwsh/Test-CoverageGate.ps1 -SelfTest
  ```

- **`.gitignore`** ignores `coverage*.json` (Coverlet output) except `coverage-thresholds.json`.

### Code scanning and dependency updates

**CodeQL** (`.github/workflows/codeql.yml`) scans C#, JavaScript and the workflows on a push or pull request to `main`,
once a week and on demand. C# uses `build-mode: manual` over `dotnet-projects.linux.slnf`, because a database made without a
build does not see generated code. The build is `Debug` without `ContinuousIntegrationBuild`, so a new analyzer warning
fails the build workflow and not the scan. The vendored browser libraries (`wwwroot/vendor`) are not scanned. Keep the
repository setting "CodeQL default setup" off: GitHub does not run both.

**Dependabot** (`.github/dependabot.yml`) proposes weekly updates of the NuGet packages, the .NET SDK of `global.json` and
the GitHub Actions, composite actions included. The groups and ignore rules of that file restate the constraints that the
comments of `Directory.Packages.props` explain; change both together. A new major of the .NET runtime band is not
proposed: it comes with a framework move.

The NuGet updates read [`DependabotDiscovery.csproj`](../../build/dependabot/DependabotDiscovery.csproj), not the solution.
Dependabot evaluates every project it finds again before each group, and GitHub stops a job after 55 minutes, a limit that
cannot be raised. The one project there references every package of `Directory.Packages.props` and is never built.
A new package goes into both files; `DependabotDiscoveryRuleTests` fails when they differ.

#### NuGet audit advisories

NuGet audit checks direct and transitive packages at restore and reports every advisory from low severity up
(`NU1901` to `NU1904`, settings in `build/AfterMicrosoftNetSdkProps.props`). A release is built by the same workflow at
the tag, so an advisory published after the last green run fails the release on purpose.

The failure comes from the `Restore` step of the `build` job and of the `build-other-os` legs: every `dotnet restore` of
the build workflow passes `ContinuousIntegrationBuild=true`, so the advisory is an error there.

The fix is to update the package. Where that is not possible, or the advisory does not apply, suppress that one advisory
in `Directory.Packages.props`, with a comment directly above the item that names the package, the reason, and the date or
condition for removing it:

```xml
<!-- Contoso.Parser 2.1.0: the advisory concerns its XML reader, which nothing calls. Remove with 2.2.0. -->
<NuGetAuditSuppress Include="https://github.com/advisories/GHSA-xxxx-xxxx-xxxx" />
```

`AuditSuppressionRuleTests` fails for a suppression without a comment. Remove the item when the package is updated. Do
not lower `NuGetAuditLevel` or turn the audit off instead.

[The security policy](../../SECURITY.md) accepts a vulnerability report privately or as a public issue. The private route works
only with private vulnerability reporting enabled in the repository settings.
