# CI build, pipeline and coverage

### CI Build Scope

CI builds/tests/packs solution filters, not `dotnet-projects.slnx` directly. There are three:

- `dotnet-projects.linux.slnf` holds the projects for Linux. The `build-linux` job, whose output the tests and the
  packages come from, and the CodeQL scan use it.
- `dotnet-projects.windows-ci.slnf` holds the projects for Windows that CI can build: every project of the solution
  except `Sap.NCo` and `Sap.NCo.Tests`. The `build-windows` job builds it.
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
  `WinNative`; its privilege lookup round trip runs on Windows only. The `winnative` test group runs it. `WinNative` itself
  is in both filters.
- `NetTiller.Integration.AotSmoke` (`test/nettiller/Integration/AotSmoke`), `Json.AotSmoke` (`test/foundation/JsonAotSmoke`),
  `Lode.AotSmoke` (`test/foundation/LodeAotSmoke`), `Lode.AspNetCore.AotSmoke` (`test/foundation/LodeAspNetCoreAotSmoke`)
  and `Ssh.AotSmoke` (`test/ssh/AotSmoke`) are executables, not test projects, and are not packable. The Linux filter
  leaves them out, and the native-AOT jobs publish each native for Linux and Windows and run it.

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

A new test project also gets a run in a group of `.github/ci/test-groups.json` ([test groups](#test-groups)); the build
fails otherwise. A run that feeds the coverage gate sets `coverage`, and the package it measures gets an entry in
`coverage-thresholds.json` ([Coverage gate](#coverage-gate)).

### CI pipeline

`.github/workflows/build-and-publish.yml` (push and pull request on `main` and the [release branches](#release-branches),
`workflow_dispatch`, and a published release) checks what needs no build, builds once for Linux, tests that output on
Linux and Windows, and for a release publishes ([Releases and publishing](#releases-and-publishing)). The work is in
reusable workflows that it calls:

```
prepare ─┬─► build-linux   (build, packages, archives, SBOM) ─┬─► test-linux ─► coverage-gate ─┐
         │                                                    ├─► test-linux-runtimes          │
         │                                                    ├─► test-windows                 ├─► publish
         │                                                    ├─► verify-packages              │   (a release only)
         ├─► build-windows ───────────────────────────────────┼─► test-windows-native          │
         │                                                    └─► test-windows-runtimes        │
         └─► aot (linux-x64, win-x64) ─────────────────────────────────────────────────────────┘
```

| Job | Workflow | What it does |
|---|---|---|
| `prepare` | caller | Checks the file format, reads the version of a release, runs the self-tests of the CI scripts, checks the database scripts against the manifest, self-tests the expected-skip check, checks that the bundled actions are what their sources build, and computes the test matrices. |
| `build-linux`, `build-windows` | `ci-build.yml` | Restores and builds the solution filter in **Release** with `ContinuousIntegrationBuild=true` (warnings are errors) and uploads the build archives (`.github/actions/build-archives`). On Linux it also uploads the packages that `Release` packs on build, publishes the Workflow hosts (`publish-workflow`) and writes the SBOM. No test runs here. |
| `test-linux`, `test-windows`, `test-windows-native` | `ci-test.yml` | One job per [test group](#test-groups). |
| `aot` | `ci-aot.yml` | Publishes the smoke hosts and the SSH command-line tool native for `linux-x64` and `win-x64` and runs them ([Native-AOT smoke host](#native-aot-smoke-host)). |
| `test-linux-runtimes`, `test-windows-runtimes` | `ci-test.yml` | One job per group and Berth runtime, every runtime but the Docker of Ubuntu ([Berth tests](#berth-tests-and-expected-skips)). |
| `verify-packages` | `ci-verify.yml` | Checks the content of the uploaded packages and, for a build of `main`, a release branch or a release, attests their build provenance. It builds and packs nothing. |
| `coverage-gate` | caller | Gates the Cobertura files of the Linux test jobs ([Coverage gate](#coverage-gate)). |
| `publish` | caller | For a release only, after every other job: pushes the packages ([Releases and publishing](#releases-and-publishing)). It stays in `build-and-publish.yml`, which the trusted publishing policy of nuget.org names. |

`.github/workflows/tests-on-demand.yml` stands apart from this pipeline: it starts by hand only (`workflow_dispatch`),
takes test project files and operating systems (`linux`, the default, `windows`, `macos`), each list separated by
semicolons, and runs `dotnet test` in one parallel job per pair. It uploads no artifact and gates nothing.

#### Test groups

`.github/ci/test-groups.json` is the one list of what CI tests. `scripts/pwsh/Get-CiMatrix.ps1` turns its groups into the
job matrices, `scripts/pwsh/Invoke-CiTestGroup.ps1` runs one group, and `build-archives` reads it to pack the build
output.

| Field of a group | Meaning |
|---|---|
| `id` | Name of the group and of its jobs. |
| `os` | `linux`, `windows` or both. |
| `windowsBuild` | The Windows jobs of the group take the output of the Windows build, not of the Linux one. |
| `archive` | The build archive the group fetches; `archives` names the shared lists of projects (test libraries, hosts) that each archive also carries. |
| `timeout`, `windowsJobTimeout` | Minutes of the Linux and of the Windows job ([job timeouts](#job-timeouts)). |
| `docker`, `images` | The group needs a Docker engine; the images to pull first ([Container images](#container-images)). |
| `checkImages`, `freeDisk`, `ntcTemplates`, `publishedHosts` | Lab image checks, disk clean-up, the ntc-templates fixtures, the published Workflow hosts. |
| `windowsRuntime` | The Berth runtime on which the Windows job runs the Linux containers of the group ([Windows runs](#windows-runs)). |
| `watchdogCheck` | After the runs, fail on anything a Berth test session left on the engine. |
| `runtimes` | The Berth runtimes of the group, one job each ([Berth tests](#berth-tests-and-expected-skips)). |
| `runs` | The steps of the group. |

A run is a test project (`project`, `name`, `title`, and optionally `filter`, `windowsFilter`, `coverage`, `os`, `env`),
a program of a project's output (`assembly`, `arguments`) or a script (`script`, `arguments`); `pruneImages` removes the Docker images after a run. A test run restores its project and runs
the test assembly with `dotnet <assembly>` and the Microsoft.Testing.Platform options: the assembly may have been built on
another operating system, which `dotnet test --no-build` cannot use. A failed run does not stop the later ones, and a run
in which no test is left to run fails.

| Group | Test projects |
|---|---|
| `architecture` | `Architecture.Tests`: the rules of the repository itself. |
| `foundation`, `foundation-containers` | `test/foundation` (`WinNative.Tests` excepted), the database deployment tool, the TextExtract converter app with the lint of the bundled templates, and the SSH command-line tool; `foundation-containers` holds the projects that wait for containers. |
| `workflow`, `workflow-store`, `workflow-steps-infrastructure`, `workflow-api`, `workflow-store-http` | `test/workflow` (the projects of the two groups below excepted), the Workflow Server app, the agent samples and the workflow demo: `workflow-store` holds the stores, FTP and mail, the last two one long suite each. `workflow-steps-infrastructure` holds the steps for hosts, clusters and directories, on Linux only. |
| `workflow-brokers`, `workflow-cloud` | The step libraries whose containers would not fit in the time of `workflow`, Linux only: Kafka, RabbitMQ and Service Bus; SQS, S3 and Azure Blob. |
| `dtfx-logmgmt-servicenow`, `opsrotaplus` | The tests of the products, their apps and samples; four small products share a job. |
| `ssh`, `ssh-system`, `ssh-server`, `ssh-interop`, `ssh-root` | `test/ssh` without the `Category=Pending` cases: the tests that need SYSTEM on Windows run in `ssh-system`, `ssh-server` holds the server side, `ssh-interop` those against OpenSSH, `ssh-root` those that need root in a throwaway container. |
| `nettiller`, `nettiller-protocols`, `nettiller-management`, `nettiller-drivers`, `nettiller-engines` | `test/nettiller` except its integration hosts: the core and SSH, the other protocols, management and governance, the drivers, and NetTiller on the two engines. |
| `browser`, `browser-screens`, `browser-wasm`, `browser-wasm-screens`, `browser-wasm-accessibility` | The browser tests; a project that is too long for one job is divided by test class. |
| `nettiller-standalone`, `nettiller-workflow`, `nettiller-workflow-docker`, `nettiller-dtfx`, `nettiller-dtfx-docker` | The integration hosts of NetTiller, without their ContainerLab tiers. |
| `clab-<lab>`, `clab-dtfx-<lab>`, `live-<lab>` | The ContainerLab tiers, one lab family per group; the mixed family has a second group, `-linkfault`, for some of its link-fault tests. |
| `berth-core`, `berth-data`, `berth-search`, `berth-cloud`, `berth-messaging` | `test/berth` on the Docker of Ubuntu, Linux only ([Berth tests](#berth-tests-and-expected-skips)). |
| `berth-nerdctl-*`, `berth-core-*`, `berth-modules-<leg>`, `berth-selection`, `berth-network-*`, `berth-windows-engine` | `test/berth` on the other runtimes. |
| `winnative` | `WinNative.Tests`, on Windows from the Windows build. |

#### Windows runs

A hosted Windows runner cannot run Linux containers, so `Invoke-CiTestGroup.ps1` excludes `Category=Docker` and
`Category=ContainerLab` from every Windows run and ends a run after ten minutes, unless the run sets `windowsTimeout`. A group or run with nothing left is
limited to `linux` by its `os`. A group with `runtimes` selects its tests itself, so neither applies to it.

A group with `windowsRuntime` runs its `Category=Docker` tests on Windows too: Berth starts their containers in WSL
(`GB_BERTH_RUNTIME`), and each run is a process of its own with a deadline, as in the runtime groups. `ContainerLab` uses
the same WSL engine, so its tests and the kernel-backed `Port/Down` lab run there. The ContainerLab tiers (`clab-*`,
`live-*`) stay on Linux, because their tests manage images with `Docker.DotNet` from the host. On a hosted runner, large
transfers over a published port stall in the relay that serves it on the loopback of Windows, so the SSH interoperability
job sets `GB_BERTH_WSL_DIRECT_ADDRESS` ([the `wsl` runtime](../guide/berth/runtimes.md#wsl)). Mirrored networking of WSL leaves such a runner
without any network.

The Windows jobs run the assemblies of the **Linux** build. A group takes the Windows build (`windowsBuild`) only when it
needs files of that build: a `net10.0-windows` project (`winnative`), a test that starts a sibling program by its
executable (`ssh`), or a web host run from its build output, whose static asset manifest holds paths of the build machine
(the `workflow*`, `browser*`, `opsrotaplus` and `dtfx-logmgmt-servicenow` groups), or Berth tests, which find
repository folders from compile-time paths (every Windows group with `runtimes`). The Windows build runs on the image
of those jobs, `windows-2025`. A test that reads the sources moves a baked path onto its own checkout with
`RepositoryPaths.Rebase` (`test/shared`).

#### Bundled actions

`.github/actions/build-archives` is TypeScript bundled by `ncc` into `dist`, which is committed, because a runner runs the
committed file. After a change to its sources or dependencies run `npm ci && npm run build` in its folder and commit
`dist`; `prepare` fails when they differ. `dist/licenses.txt` holds the licences of the bundled packages (`notices.js`).
A Dependabot update of these packages needs the same rebuild on its branch.

`build-archives` leaves out `IBM.Data.Db2.dll`, IBM's driver of the Db2 module tests, which may not be passed on.

`.github/actions/fetch-build` restores the NuGet package cache, downloads the named build archive and extracts it at the
workspace root. On Windows, both it and `build-archives` run `tar` and `zstd` one after the other, because a pipe between
them can hang. `.github/actions/clean-storage` removes preinstalled SDKs on Linux, Windows and macOS runners through
`scripts/pwsh/Clear-RunnerStorage.ps1`; the build jobs, the test groups with `freeDisk` and the C# leg of the CodeQL workflow use it.
`.github/actions/fetch-ntc-templates` clones ntc-templates at the tag in `NTC_TEMPLATES_VERSION` and sets
`NTC_TEMPLATES_TESTS_DIR`; a clone that fails fails the job.

Rules a change to the workflows must keep: build once and never build in a test job (the native-AOT jobs excepted, which
publish from source); a job that needs Docker checks the engine first; `|| true` on diagnostics only. `test/architecture` checks the groups against the folders, the filters, the timeouts
and the coverage wiring.

- **Every `Category=ContainerLab` class carries exactly one `Lab` trait.** `LabTraitCoverageTests` (hermetic) fails
  when one has none, so a new live class cannot fall outside every lab group. The standalone project has a guard of
  its own (`LiveTraitCoverageTests`).
- **CI never selects `Lab=Gated`.** The tier's images come from a vendor account. No group has the family, and every
  catch-all (`other`) lab group excludes it (`--filter-not-trait Lab=Gated`).

The VyOS lab's image (`ghcr.io/gold-bull/vyos-stream:latest`, unless `NETTILLER_IT_VYOS_IMAGE` names another) may not
be pullable with the workflow token; an image the registry denies or does not know makes the VyOS tests skip, not fail.
The RouterOS lab of the standalone live tier works the same way: its image
(`evilfreelancer/docker-routeros@sha256:f8a8fd412668f5e995d239621caa98b70ba178d2fb0f6eb938fe977e97b166d9`, unless
`NETTILLER_IT_MIKROTIK_IMAGE` names another) is anonymously pullable, and one the registry denies or does not know makes the
RouterOS class skip, not fail.

#### Container images

containerlab, `ContainerLab` and Berth pull an image once, so a registry that limits pulls (`toomanyrequests`) or does not
answer for a moment fails a lab or a test. A job whose tests start containers therefore first pulls their images with
`scripts/pwsh/Get-ContainerImage.ps1`: five attempts, the wait doubling from 15 seconds with jitter; a refusal that a
retry cannot change (denied, unknown image) is not retried. An image that is still missing fails the job, except the
VyOS and RouterOS images above, whose tests skip.

- A step names its images (`-Name Postgres, ClabHelper`); the lab matrices list them in the `images` key of each leg.
- The script holds no tag. Each name lists the source files that declare the image and reads the reference from them, and
  it fails when those files differ. The `build` job runs `-SelfTest`, which resolves every name.
- A test that starts a new image adds its source file to the script's table and its name to the jobs that run the test.
  No check finds a job that lacks a name: the image is then pulled by the test itself, without retries.
- The images are not cached between runs.

#### Job timeouts

A job that hangs holds one of the runners that the account may use at once, so every job ends soon after the time it
normally takes: its latest measured run, rounded up to a whole minute, plus twenty.

- A group sets `timeout` for its Linux job and `windowsJobTimeout` for its Windows job; a runtime of `runtimes` sets its
  own `timeout`. `Get-CiMatrix.ps1` fails when one is missing. The workflows set the limits of the other jobs.
- A test job that takes more than 15 minutes is divided: by test project, or for a single long project by test class or
  method, with one group that excludes exactly what the others include, so that a new test still runs.
- A new or divided group starts with an estimate from the durations in the logs and test results; set it from its first
  runs. `ssh-interop` has more room on Windows, where its tests have not yet passed on a hosted runner.
- Raise a limit when a job grows, not to cover a hang.

#### Berth tests and expected skips

The Berth tests start containers, and they run on every runtime of the library. On `main`, a release branch, a pull
request and a release, all of these jobs gate the packages:

- The Linux [test groups](#test-groups) `berth-core`, `berth-data`, `berth-search`, `berth-cloud` and `berth-messaging`
  run them on the Docker of Ubuntu: `berth-core` the library, each other one several modules, whose images are removed
  after each project. A test project that CI may not run is
  built, and `notRunOnCi` of the config names it.
  `test/berth/Modules/MongoDbAtlasLocal` is built and never run: the search process of its image
  is licensed only to holders of a bought MongoDB Atlas subscription. Its tests that start the image are explicit, so a
  run of the solution does not start it either. The same holds for `test/berth/Modules/Couchbase`: running the Couchbase
  Server image accepts the license agreement of Couchbase. It also holds for `test/berth/Modules/RavenDb`: using the
  RavenDB image accepts the license agreement of RavenDB.
  `test/berth/Modules/Db2` is built and never run: downloading or using its image accepts IBM's
  license agreement.
  `test/berth/Modules/DynamoDb` and `test/berth/Modules/Kusto` are built and never run: DynamoDB
  Local is licensed to holders of an AWS account only, and the terms of the Kusto emulator forbid use for commercial,
  non-profit or revenue-generating activities. Their container tests are explicit.
  `test/berth/Modules/Seq` is built and never run: running its image accepts the Seq agreement.
  Its test that starts the image is explicit, so a run of the solution does not start it either.
- The groups with `runtimes` run every other runtime. `build-and-publish.yml` runs them as `test-linux-runtimes` and
  `test-windows-runtimes`, and `.github/workflows/berth.yml` does so on a push to a `feature/**` or `track/worktree/**`
  branch that touches Berth, and by hand.

`berth.yml` builds `dotnet-projects.berth.slnf` only. Its `docker` job stands in for the Linux `berth-*` groups on those
branches: it runs the `berth-core` group, without the module tests. It also takes the lines of tests that are always
skipped on that runner out of a copy of the list of expected skips and expects the check to fail. A project added to
`src/berth` or `test/berth` belongs in that filter too.

A key of `runtimes` names the runtime of one job of the group. Its settings:

| Setting | Meaning |
|---|---|
| `require` | What `scripts/pwsh/Initialize-BerthRuntime.ps1` installs or checks first; `Show-BerthRuntime.ps1` shows the state of the same engines after the runs. For `wslc` it pulls the first image with a limit of two minutes and up to two retries. |
| `timeout` | Minutes of the job ([job timeouts](#job-timeouts)). |
| `select` | `false` leaves `GB_BERTH_RUNTIME` unset, so that the library chooses the runtime. |
| `deadline`, `total` | On Windows, the minutes of one run and of all runs of the group; a run may set its own `deadline`. |
| `prune` | Remove the containers and images of the runtime after each run. |
| `checkCleanup` | Fail a run whose watchdog left something on the Docker of the library's distribution. |
| `watchdogEngine` | The engine that the watchdog check of the job looks at. |

A run with `afterSuccess` is left out after a failed one.

| Group | Runtime | What it runs |
|---|---|---|
| `berth-nerdctl-core`, `berth-nerdctl-modules` | `nerdctl`, Ubuntu | `Berth.Tests`; the PostgreSql and Redis module tests |
| `berth-core-wslc` | `wslc` | `Berth.Tests`, the port-forwarding tests in a run of their own |
| `berth-core-wsl` | `wsl` | `Berth.Tests` |
| `berth-modules-<leg>` | `wslc` and `wsl` | the module tests |
| `berth-selection` | none set | the choice of runtime by the library, routing, and cleanup after a kill |
| `berth-network-wslc`, `berth-network-wsl` | none set | Linux and Windows containers on one network and in one compose project |
| `berth-windows-engine` | `windows` | the tests of `Berth.Tests` with `DockerPlatform=Windows` |

All but the `nerdctl` jobs run on `windows-2025`. `nerdctl`, `wslc` and `wsl` leave out the `Category=Docker` tests, which
drive a Docker engine themselves, and tests that need something a runtime lacks skip. Port forwarding moves later
containers from `wslc` to `wsl`, hence the run of its own. `berth-network-wslc` also connects `wslc` and `wsl`
containers. A run on Windows is a process of its own with a deadline (`Invoke-DetachedTest.ps1`), at which it lists the
command lines of the processes of a hung run and stops it.

A hosted Windows job that starts WSL2 can freeze its VM
([runner-images issue 14938](https://github.com/actions/runner-images/issues/14938)). Then no step ends, no log is kept,
and the job is cancelled after its time limit: run the failed jobs again, within the day that the build archives are
kept.

No job of `ci-test.yml` has an `if:` or continues on error, because a skipped job or a hidden failure would not fail the
call, and `publish` needs the calls (`CiJobRules`). A failed job leaves `publish` skipped, which GitHub counts as passed
for a required check, so a branch rule has to require the test checks and not `Publish packages` alone.

A new module test project gets a run in a Linux `berth-*` group and one in a `berth-modules-<leg>` group, which covers
`wslc` and `wsl`; `CiJobTests` fails otherwise.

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
(`3.0.0`, `v3.0.0-alpha.1`). The build jobs get it as the environment variables `MajorVersion`,
`MinorVersion`, `PatchVersion` and `VersionSuffix`, which override the defaults of `Directory.Build.props`.
`prepare` (`scripts/pwsh/Get-ReleaseVersion.ps1`) fails the run, before anything is built, when:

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

**Provenance and SBOM** are made for the files that `publish` pushes, the attestation by `verify-packages` and the SBOM by
`build-linux`:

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
update `sbom-tool` by hand, and the version and SHA-256 of the nerdctl bundle in `scripts/pwsh/Initialize-BerthRuntime.ps1`.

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
   `pwsh scripts/pwsh/Update-FrozenScripts.ps1 -Freeze`, once, committed on `main`. `prepare` refuses a stable tag
   while the manifest is not frozen.
2. **Before tagging any release**, check that `pwsh scripts/pwsh/Update-FrozenScripts.ps1 -Check` passes. Every commit
   that adds a script lists it ([Adding a Script](sql.md#adding-a-script)), so it has nothing to add.
3. **After the stable release is on nuget.org**, set `ApiBaselineVersion` in `Directory.Build.props` and commit. Leave it
   empty before that: the baseline has to be a published package, so it cannot be part of the commit that is released.
   `main` takes `X.0.0`, the first stable release of its major, because a baseline cannot be above the declared version. A
   release branch takes the newest stable release of its line. From then on the `build-linux` job, which has `ContinuousIntegrationBuild=true` and packs in Release, validates
   every package against its published one, and a breaking change fails the build. A local build is not affected, so an
   offline Release build keeps working. The `Restore` steps of the build jobs already run with
   `-p:ContinuousIntegrationBuild=true`, so the baseline package is downloaded before the build and its pack compare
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

How CI runs it (the `aot` jobs, one for `linux-x64` and one for `win-x64`; the steps below name the Linux one):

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
   it always uploads the `aot-smoke-<rid>` artifact (the publish log and both outputs).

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

`Lode.AotSmoke` (`test/foundation/LodeAotSmoke`) is the same kind of program for `Lode`, `Lode.Expressions` and
`Lode.Schema`, with serializers that `Lode.Generators` writes. `Lode.AspNetCore.AotSmoke`
(`test/foundation/LodeAspNetCoreAotSmoke`) does the same for `Lode.AspNetCore` and `Lode.Http`: it listens on a loopback
port and calls its own endpoints. Both take `expect-native`, and the `aot` jobs publish, run and compare them with the
same triage. To run them locally:

```bash
dotnet publish test/foundation/LodeAotSmoke -c Release -f net10.0 -r linux-x64 -o artifacts/lode-aot-smoke
artifacts/lode-aot-smoke/GoldBull.Lode.AotSmoke expect-native > actual.txt
diff --strip-trailing-cr test/foundation/LodeAotSmoke/expected-output.txt actual.txt
dotnet publish test/foundation/LodeAspNetCoreAotSmoke -c Release -f net10.0 -r linux-x64 -o artifacts/lode-aspnetcore-aot-smoke
artifacts/lode-aspnetcore-aot-smoke/GoldBull.Lode.AspNetCore.AotSmoke expect-native > actual.txt
diff --strip-trailing-cr test/foundation/LodeAspNetCoreAotSmoke/expected-output.txt actual.txt
```

`Ssh.AotSmoke` (`test/ssh/AotSmoke`) is the same kind of program for the SSH libraries: a server and a client over the
loopback interface, with commands, SFTP and forwarding. It follows the same rules (exit code `0` every check held, `1` a
check failed, `3` `expect-native` without a native build). The `aot` jobs publish, run and compare it like the
others. To run it locally:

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
  `OpsRotaPlus.Api.Client`, `OpsRotaPlus.Ui`, `OpsRotaPlus.Workflow` and `OpsRotaPlus.Workflow.Abstractions`, the two API packages fed by
  the `opsrotaplus-api` leg and the last two by the `opsrotaplus-workflow` leg;
- the foundation libraries `GoldBull.CodeTools` (the log-message generator), `GoldBull.Compliance.Abstractions`,
  `GoldBull.Http`, `GoldBull.Json`, `GoldBull.Logging.Abstractions`, `GoldBull.PostgreSQL`, `GoldBull.TextExtract`,
  `GoldBull.Ui`, `GoldBull.Ui.Abstractions`, `GoldBull.Ui.Shell` and `GoldBull.Ui.Shell.Server`;
- the Lode packages `GoldBull.Lode`, `GoldBull.Lode.AspNetCore`, `GoldBull.Lode.Expressions`, `GoldBull.Lode.Generators`,
  `GoldBull.Lode.Http` and `GoldBull.Lode.Schema`;
- the connection libraries `GoldBull.Connections`, `GoldBull.Connections.Abstractions` and
  `GoldBull.Connections.PostgreSQL`, the last fed by its hermetic and its Docker leg, and the sign-in libraries
  `GoldBull.Connections.Aws` and `GoldBull.Connections.Azure`;
- the dashboard packages `GoldBull.Dashboards`, `GoldBull.Dashboards.Abstractions`, `GoldBull.Dashboards.Ui`,
  `GoldBull.Dashboards.Ui.Server` and `GoldBull.Workflow.Ui.Dashboards`, and `GoldBull.DataSources.Abstractions`;
- the database deployment tool `GoldBull.Apps.Cli.Database` and the converter app `GoldBull.Apps.Cli.TextExtract`.

These are not gated:

| Not gated | Reason |
|---|---|
| `Workflow.Store.PostgreSQL`, `OpsRotaPlus.PostgreSQL`, `LogMgmt.PostgreSQL`, `NetTiller.Leasing.PostgreSQL`, `NetTiller.Management.Archive.PostgreSQL`, `Dashboards.PostgreSQL` | their tests need a database, in the Docker tier |
| `OpsRotaPlus.Abstractions` | only interfaces and data types |
| `Apps.OpsRotaPlus.Server`, `Apps.Workflow.Server`, `Apps.Workflow.Wasm`, the samples | apps and demos, not libraries |
| the test libraries and `Workflow.Store.ConformanceKit` | they serve tests |
| `Apps.Cli.MemoryCleaner` | no leg collects its coverage |
| the `Ssh.*` libraries | no leg collects the coverage of their tests; they reach a report only as references of NetTiller tests |
| `Cli`, `ContainerLab`, `Utils`, `WinNative` (foundation), `Sap.*`, `Berth` and its modules | no leg collects their coverage |

`DataSources.Abstractions` is fed by the legs of its consumers: coverage instrumentation adds an assembly reference
that its own test of the references refuses.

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
against the Azure Storage emulator.
`GoldBull.Workflow.Steps.Container`, `.Kubernetes`, `.Ldap` and `.PowerShell` are fed by both of their legs as well. The
`workflow-api` and `workflow-store-http` legs run their whole project in CI, `Docker` classes included, and so does
`apps-cli-database`, whose minimums were measured with them and leave a few points of room. The other legs, the
integration projects and the ContainerLab tiers do not add a Docker-backed figure to the gate.

| Leg (`name` of the run) | Group | Test project | Selection |
|---|---|---|---|
| `apps-cli-database` | `foundation-containers` | `Apps.Cli.Database.Tests` | the whole project |
| `apps-cli-textextract` | `foundation` | `Apps.Cli.TextExtract.Tests` | the whole project |
| `codetools-generator` | `foundation` | `CodeTools.Tests` | the whole project |
| `compliance-abstractions` | `foundation` | `Compliance.Abstractions.Tests` | the whole project |
| `logging-abstractions` | `foundation` | `Logging.Abstractions.Tests` | the whole project |
| `connections` | `foundation` | `Connections.Tests` | the whole project |
| `connections-aws` | `foundation` | `Connections.Aws.Tests` | the whole project |
| `connections-azure` | `foundation` | `Connections.Azure.Tests` | the whole project |
| `connections-postgresql-hermetic` | `foundation-containers` | `Connections.PostgreSQL.Tests` | `--filter-not-trait Category=Docker` |
| `connections-postgresql-docker` | `foundation-containers` | `Connections.PostgreSQL.Tests` | `--filter-trait Category=Docker` |
| `textextract-engine` | `foundation` | `TextExtract.Tests` | the whole project |
| `nettiller-acme` | `nettiller-management` | `NetTiller.Acme.Tests` | the whole project |
| `nettiller-dtfx` | `nettiller-engines` | `NetTiller.DTFx.Tests` | the whole project |
| `nettiller-dtfx-activities` | `nettiller-engines` | `NetTiller.DTFx.Activities.Tests` | the whole project |
| `nettiller-drivers-mikrotik` | `nettiller-drivers` | `NetTiller.Drivers.MikroTik.Tests` | the whole project |
| `nettiller-drivers-nokia` | `nettiller-drivers` | `NetTiller.Drivers.Nokia.Tests` | the whole project |
| `nettiller-drivers-paloalto` | `nettiller-drivers` | `NetTiller.Drivers.PaloAlto.Tests` | the whole project |
| `nettiller-drivers-juniper` | `nettiller-drivers` | `NetTiller.Drivers.Juniper.Tests` | the whole project |
| `nettiller-drivers-fortinet` | `nettiller-drivers` | `NetTiller.Drivers.Fortinet.Tests` | the whole project |
| `nettiller-drivers-huawei` | `nettiller-drivers` | `NetTiller.Drivers.Huawei.Tests` | the whole project |
| `nettiller-drivers-linux` | `nettiller-drivers` | `NetTiller.Drivers.Linux.Tests` | the whole project |
| `nettiller-drivers-frr` | `nettiller-drivers` | `NetTiller.Drivers.Frr.Tests` | the whole project |
| `nettiller-drivers-vyos` | `nettiller-drivers` | `NetTiller.Drivers.Vyos.Tests` | the whole project |
| `nettiller-drivers-arista` | `nettiller-drivers` | `NetTiller.Drivers.Arista.Tests` | the whole project |
| `nettiller-drivers-cisco` | `nettiller-drivers` | `NetTiller.Drivers.Cisco.Tests` | the whole project |
| `nettiller-drivers` | `nettiller-drivers` | `NetTiller.Drivers.Tests` | the whole project |
| `nettiller-governance-approval` | `nettiller-management` | `NetTiller.Governance.Approval.Tests` | the whole project |
| `nettiller-governance-auditchain` | `nettiller-management` | `NetTiller.Governance.AuditChain.Tests` | the whole project |
| `nettiller-governance-denylists` | `nettiller-management` | `NetTiller.Governance.DenyLists.Tests` | the whole project |
| `nettiller-governance-policyengine` | `nettiller-management` | `NetTiller.Governance.PolicyEngine.Tests` | the whole project |
| `nettiller-health` | `nettiller-management` | `NetTiller.Health.Tests` | the whole project |
| `nettiller-inventory` | `nettiller-management` | `NetTiller.Inventory.Tests` | the whole project |
| `nettiller-inventory-nautobot` | `nettiller-management` | `NetTiller.Inventory.Nautobot.Tests` | the whole project |
| `nettiller-inventory-netbox` | `nettiller-management` | `NetTiller.Inventory.NetBox.Tests` | the whole project |
| `nettiller-leasing-inmemory` | `nettiller-management` | `NetTiller.Leasing.InMemory.Tests` | the whole project |
| `nettiller-management-archive` | `nettiller-management` | `NetTiller.Management.Archive.Tests` | the whole project |
| `nettiller-management-compliance` | `nettiller-management` | `NetTiller.Management.Compliance.Tests` | the whole project |
| `nettiller-management-compliance-baselines` | `nettiller-management` | `NetTiller.Management.Compliance.Baselines.Tests` | the whole project |
| `nettiller-management-compliance-workflow-steps` | `nettiller-management` | `NetTiller.Management.Compliance.Workflow.Steps.Tests` | the whole project |
| `nettiller-management-compliance-dtfx-activities` | `nettiller-management` | `NetTiller.Management.Compliance.DTFx.Activities.Tests` | the whole project |
| `nettiller-profiles` | `nettiller-management` | `NetTiller.Profiles.Tests` | the whole project |
| `nettiller-telnet` | `nettiller-protocols` | `NetTiller.Protocol.Telnet.Tests` | the whole project |
| `nettiller-netconf` | `nettiller-protocols` | `NetTiller.Protocol.NetConf.Tests` | the whole project |
| `nettiller-netconf-workflow-steps` | `nettiller-protocols` | `NetTiller.Protocol.NetConf.Workflow.Steps.Tests` | the whole project |
| `nettiller-netconf-dtfx-activities` | `nettiller-protocols` | `NetTiller.Protocol.NetConf.DTFx.Activities.Tests` | the whole project |
| `nettiller-restconf` | `nettiller-protocols` | `NetTiller.Protocol.RestConf.Tests` | the whole project |
| `nettiller-restconf-workflow-steps` | `nettiller-protocols` | `NetTiller.Protocol.RestConf.Workflow.Steps.Tests` | the whole project |
| `nettiller-restconf-dtfx-activities` | `nettiller-protocols` | `NetTiller.Protocol.RestConf.DTFx.Activities.Tests` | the whole project |
| `nettiller-resilience` | `nettiller-management` | `NetTiller.Resilience.Tests` | the whole project |
| `nettiller-templates-textextract` | `nettiller-protocols` | `NetTiller.Templates.TextExtract.Tests` | the whole project |
| `nettiller-testing` | `nettiller-protocols` | `NetTiller.Testing.Tests` | the whole project |
| `nettiller-workflow` | `nettiller-engines` | `NetTiller.Workflow.Tests` | the whole project |
| `nettiller-workflow-steps` | `nettiller-engines` | `NetTiller.Workflow.Steps.Tests` | the whole project |
| `nettiller-core-hermetic` | `nettiller` | `NetTiller.Core.Tests` | `--filter-not-trait Category=Docker` |
| `nettiller-ssh-hermetic` | `nettiller` | `NetTiller.Protocol.Ssh.Tests` | `--filter-not-trait Category=Docker` |
| `http` | `foundation` | `Http.Tests` | the whole project |
| `json` | `foundation` | `Json.Tests` | the whole project |
| `lode` | `foundation` | `Lode.Tests` | the whole project |
| `lode-expressions` | `foundation` | `Lode.Expressions.Tests` | the whole project |
| `lode-schema` | `foundation` | `Lode.Schema.Tests` | the whole project |
| `lode-aspnetcore` | `foundation` | `Lode.AspNetCore.Tests` | the whole project |
| `lode-http` | `foundation` | `Lode.Http.Tests` | the whole project |
| `lode-generators` | `foundation` | `Lode.Generators.Tests` | the whole project |
| `postgresql-hermetic` | `foundation-containers` | `PostgreSQL.Tests` | `--filter-not-trait Category=Docker` |
| `postgresql-docker` | `foundation-containers` | `PostgreSQL.Tests` | `--filter-trait Category=Docker` |
| `ui` | `foundation` | `Ui.Tests` | the whole project |
| `ui-abstractions` | `foundation` | `Ui.Abstractions.Tests` | the whole project |
| `ui-shell` | `foundation` | `Ui.Shell.Tests` | the whole project |
| `ui-shell-server` | `foundation` | `Ui.Shell.Server.Tests` | the whole project |
| `workflow` | `workflow` | `Workflow.Tests` | the whole project |
| `workflow-steps-azureblob-hermetic` | `workflow-cloud` | `Workflow.Steps.AzureBlob.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-azureblob-docker` | `workflow-cloud` | `Workflow.Steps.AzureBlob.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-azuredevops` | `workflow` | `Workflow.Steps.AzureDevOps.Tests` | the whole project |
| `workflow-steps-connections` | `workflow` | `Workflow.Steps.Connections.Tests` | the whole project |
| `workflow-steps-crypto` | `workflow` | `Workflow.Steps.Crypto.Tests` | the whole project |
| `workflow-steps-data-hermetic` | `workflow` | `Workflow.Steps.Data.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-data-docker` | `workflow` | `Workflow.Steps.Data.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-files` | `workflow` | `Workflow.Steps.Files.Tests` | the whole project |
| `workflow-steps-ftp-hermetic` | `workflow-store` | `Workflow.Steps.Ftp.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-ftp-docker` | `workflow-store` | `Workflow.Steps.Ftp.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-github` | `workflow` | `Workflow.Steps.GitHub.Tests` | the whole project |
| `workflow-steps-gitlab` | `workflow` | `Workflow.Steps.GitLab.Tests` | the whole project |
| `workflow-steps-http` | `workflow` | `Workflow.Steps.Http.Tests` | the whole project |
| `workflow-steps-jira` | `workflow` | `Workflow.Steps.Jira.Tests` | the whole project |
| `workflow-steps-kafka-hermetic` | `workflow-brokers` | `Workflow.Steps.Kafka.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-kafka-docker` | `workflow-brokers` | `Workflow.Steps.Kafka.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-mail` | `workflow-store` | `Workflow.Steps.Mail.Tests` | the whole project |
| `workflow-steps-mail-mailkit-hermetic` | `workflow-store` | `Workflow.Steps.Mail.MailKit.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-mail-mailkit-docker` | `workflow-store` | `Workflow.Steps.Mail.MailKit.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-rabbitmq-hermetic` | `workflow-brokers` | `Workflow.Steps.RabbitMq.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-rabbitmq-docker` | `workflow-brokers` | `Workflow.Steps.RabbitMq.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-rest` | `workflow` | `Workflow.Steps.Rest.Tests` | the whole project |
| `workflow-steps-s3-hermetic` | `workflow-cloud` | `Workflow.Steps.S3.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-s3-docker` | `workflow-cloud` | `Workflow.Steps.S3.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-script` | `workflow` | `Workflow.Steps.Script.Tests` | the whole project |
| `workflow-steps-servicebus-hermetic` | `workflow-brokers` | `Workflow.Steps.ServiceBus.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-servicebus-docker` | `workflow-brokers` | `Workflow.Steps.ServiceBus.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-slack` | `workflow` | `Workflow.Steps.Slack.Tests` | the whole project |
| `workflow-steps-sqs-hermetic` | `workflow-cloud` | `Workflow.Steps.Sqs.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-sqs-docker` | `workflow-cloud` | `Workflow.Steps.Sqs.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-ssh-hermetic` | `workflow` | `Workflow.Steps.Ssh.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-ssh-docker` | `workflow` | `Workflow.Steps.Ssh.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-teams` | `workflow` | `Workflow.Steps.Teams.Tests` | the whole project |
| `workflow-steps-transform` | `workflow` | `Workflow.Steps.Transform.Tests` | the whole project |
| `workflow-steps-webhook` | `workflow` | `Workflow.Steps.Webhook.Tests` | the whole project |
| `workflow-steps-ansible` | `workflow-steps-infrastructure` | `Workflow.Steps.Ansible.Tests` | the whole project |
| `workflow-steps-container-hermetic` | `workflow-steps-infrastructure` | `Workflow.Steps.Container.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-container-docker` | `workflow-steps-infrastructure` | `Workflow.Steps.Container.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-entra` | `workflow-steps-infrastructure` | `Workflow.Steps.Entra.Tests` | the whole project |
| `workflow-steps-kubernetes-hermetic` | `workflow-steps-infrastructure` | `Workflow.Steps.Kubernetes.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-kubernetes-docker` | `workflow-steps-infrastructure` | `Workflow.Steps.Kubernetes.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-ldap-hermetic` | `workflow-steps-infrastructure` | `Workflow.Steps.Ldap.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-ldap-docker` | `workflow-steps-infrastructure` | `Workflow.Steps.Ldap.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-powershell-hermetic` | `workflow-steps-infrastructure` | `Workflow.Steps.PowerShell.Tests` | `--filter-not-trait Category=Docker` |
| `workflow-steps-powershell-docker` | `workflow-steps-infrastructure` | `Workflow.Steps.PowerShell.Tests` | `--filter-trait Category=Docker` |
| `workflow-steps-terraform` | `workflow-steps-infrastructure` | `Workflow.Steps.Terraform.Tests` | the whole project |
| `workflow-ui` | `workflow` | `Workflow.Ui.Tests` | the whole project |
| `workflow-ui-approvals` | `workflow` | `Workflow.Ui.Approvals.Tests` | the whole project |
| `workflow-ui-dashboards` | `workflow` | `Workflow.Ui.Dashboards.Tests` | the whole project |
| `workflow-store-http` | `workflow-store-http` | `Workflow.Store.Http.Tests` | the whole project |
| `workflow-store-inmemory` | `workflow-store` | `Workflow.Store.InMemory.Tests` | the whole project |
| `workflow-triggers` | `workflow` | `Workflow.Triggers.Tests` | the whole project |
| `workflow-api` | `workflow-api` | `Workflow.Api.Tests` | the whole project |
| `workflow-analyzers` | `workflow` | `Workflow.Analyzers.Tests` | the whole project |
| `dashboards-abstractions` | `dtfx-logmgmt-servicenow` | `Dashboards.Abstractions.Tests` | the whole project |
| `dashboards` | `dtfx-logmgmt-servicenow` | `Dashboards.Tests` | the whole project |
| `dashboards` | `dtfx-logmgmt-servicenow` | `Dashboards.Ui.Tests` | the whole project |
| `dashboards` | `dtfx-logmgmt-servicenow` | `Dashboards.Ui.Server.Tests` | the whole project |
| `dashboards-postgresql` | `dtfx-logmgmt-servicenow` | `Dashboards.PostgreSQL.Tests` | the whole project |
| `dtfx-core` | `dtfx-logmgmt-servicenow` | `DTFx.Core.Tests` | the whole project |
| `dtfx-activities-data` | `dtfx-logmgmt-servicenow` | `DTFx.Activities.Data.Tests` | the whole project |
| `dtfx-activities-http` | `dtfx-logmgmt-servicenow` | `DTFx.Activities.Http.Tests` | the whole project |
| `dtfx-activities-mail` | `dtfx-logmgmt-servicenow` | `DTFx.Activities.Mail.Tests` | the whole project |
| `dtfx-activities-ssh` | `dtfx-logmgmt-servicenow` | `DTFx.Activities.Ssh.Tests` | the whole project |
| `opsrotaplus-notifications-azurenotificationhubs` | `opsrotaplus` | `OpsRotaPlus.Notifications.AzureNotificationHubs.Tests` | the whole project |
| `opsrotaplus-notifications-gmail` | `opsrotaplus` | `OpsRotaPlus.Notifications.Gmail.Tests` | the whole project |
| `opsrotaplus-notifications-outlook` | `opsrotaplus` | `OpsRotaPlus.Notifications.Outlook.Tests` | the whole project |
| `opsrotaplus-notifications-plivo` | `opsrotaplus` | `OpsRotaPlus.Notifications.Plivo.Tests` | the whole project |
| `opsrotaplus-notifications-sinch` | `opsrotaplus` | `OpsRotaPlus.Notifications.Sinch.Tests` | the whole project |
| `opsrotaplus-notifications-slack` | `opsrotaplus` | `OpsRotaPlus.Notifications.Slack.Tests` | the whole project |
| `opsrotaplus-notifications-smtp` | `opsrotaplus` | `OpsRotaPlus.Notifications.Smtp.Tests` | the whole project |
| `opsrotaplus-notifications-teams` | `opsrotaplus` | `OpsRotaPlus.Notifications.Teams.Tests` | the whole project |
| `opsrotaplus-notifications-telnyx` | `opsrotaplus` | `OpsRotaPlus.Notifications.Telnyx.Tests` | the whole project |
| `opsrotaplus-notifications-twilio` | `opsrotaplus` | `OpsRotaPlus.Notifications.Twilio.Tests` | the whole project |
| `opsrotaplus-notifications-vonage` | `opsrotaplus` | `OpsRotaPlus.Notifications.Vonage.Tests` | the whole project |
| `opsrotaplus-notifications-webhook` | `opsrotaplus` | `OpsRotaPlus.Notifications.Webhook.Tests` | the whole project |
| `opsrotaplus-alerts` | `opsrotaplus` | `OpsRotaPlus.Alerts.Tests` | the whole project |
| `opsrotaplus-api` | `opsrotaplus` | `OpsRotaPlus.Api.Tests` | the whole project |
| `opsrotaplus-workflow` | `opsrotaplus` | `OpsRotaPlus.Workflow.Tests` | the whole project |
| `opsrotaplus-ui` | `opsrotaplus` | `OpsRotaPlus.Ui.Tests` | the whole project |
| `logmgmt-grpc` | `dtfx-logmgmt-servicenow` | `LogMgmt.Grpc.Tests` | the whole project |
| `logmgmt-serilog` | `dtfx-logmgmt-servicenow` | `LogMgmt.Serilog.Tests` | the whole project |
| `servicenow-api-client` | `dtfx-logmgmt-servicenow` | `ServiceNow.Api.Client.Tests` | the whole project |
| `servicenow-dtfx` | `dtfx-logmgmt-servicenow` | `ServiceNow.DTFx.Tests` | the whole project |
| `servicenow-workflow` | `dtfx-logmgmt-servicenow` | `ServiceNow.Workflow.Tests` | the whole project |
| `dashboards-abstractions` | `dtfx-logmgmt-servicenow` | `Dashboards.Abstractions.Tests` | the whole project |
| `dashboards-engine` | `dtfx-logmgmt-servicenow` | `Dashboards.Tests` | the whole project |
| `dashboards-ui` | `dtfx-logmgmt-servicenow` | `Dashboards.Ui.Tests` | the whole project |
| `dashboards-ui-server` | `dtfx-logmgmt-servicenow` | `Dashboards.Ui.Server.Tests` | the whole project |
| `workflow-ui-dashboards` | `workflow` | `Workflow.Ui.Dashboards.Tests` | the whole project |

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

- **Collection.** A leg is a run with `coverage` set, for which `Invoke-CiTestGroup.ps1` adds
  `--coverage --coverage-output-format cobertura --coverage-output <workspace>/artifacts/coverage/<name>/<name>.cobertura.xml`
  (the coverage extension of Microsoft.Testing.Platform, referenced by every `.Tests` project through
  `test/Directory.Build.targets`). `<name>` is the `name` input of the step, is unique across the workflow, and is the leg's
  name in the thresholds file: lower-case words joined by hyphens.
- **Gate.** The `coverage-gate` job downloads `coverage-*` and runs `scripts/pwsh/Test-CoverageGate.ps1` (PowerShell 7, no
  module or tool). It prints one row per package, per top-level folder of a package and per group, and writes the same
  table to the job summary. The exit code is `0` or `1`. The `prepare` job runs the self-test of the script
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
  pull request whose base branch lacks the file); the absolute minimums still hold. A failing gate blocks `publish`.
- **Keeping the file in step.** A new folder in a gated package fails the gate until the file has an entry. Run the
  coverage legs locally (below), then
  `pwsh scripts/pwsh/Test-CoverageGate.ps1 -CoverageDirectory artifacts/coverage -Update` and commit the file. Do the same
  after a change that raises coverage, so the gain is locked in. `CoverageGateConfigurationTests` (`test/architecture`)
  fails when a package root or folder in the file is gone, a minimum is not a percentage, a package is both gated and
  ignored, a feeding leg is not a run of `test-groups.json` with `coverage` (or such a leg feeds no package), a leg name is
  duplicated or not lower-case words joined by hyphens, the `prepare` job lacks the self-test, the `coverage-gate` job lacks
  the gate step or does not wait for every job that runs a leg, a job that runs a leg does not upload `artifacts/coverage`,
  `publish` does not wait for the gate, or git would ignore the thresholds file.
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
  leg lode test/foundation/Lode/Lode.Tests.csproj
  leg lode-expressions test/foundation/Lode/Expressions/Lode.Expressions.Tests.csproj
  leg lode-schema test/foundation/Lode/Schema/Lode.Schema.Tests.csproj
  leg lode-aspnetcore test/foundation/Lode/AspNetCore/Lode.AspNetCore.Tests.csproj
  leg lode-http test/foundation/Lode/Http/Lode.Http.Tests.csproj
  leg lode-generators test/foundation/Lode/Generators/Lode.Generators.Tests.csproj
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
  leg workflow-steps-rest test/workflow/Steps/Rest/Workflow.Steps.Rest.Tests.csproj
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
  leg opsrotaplus-ui test/opsrotaplus/Ui/OpsRotaPlus.Ui.Tests.csproj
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

The failure comes from the `Restore` step of the build jobs: every `dotnet restore` of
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
