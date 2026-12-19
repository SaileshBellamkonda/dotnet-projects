# NetTiller — adding a driver

### 14.2 Steps in the library

These steps add a platform to this repository as a vendor package. `NetTiller.Core` keeps the generic platform only
(`src/nettiller/Core/Drivers/Platforms/`: `Generic.cs` and `TerminalServer.cs`) and holds no vendor driver.

1. **Find a sibling and copy its shape.** Pick the platform whose behaviour is closest, read its description under
   `src/nettiller/Drivers/` and its tests, and match them:

   | The device is | Start from |
   |---|---|
   | a Cisco-like CLI with an enable mode | `Cisco/CiscoPlatform.cs` (`CiscoPlatform.Common with { ... }`), `Cisco/CiscoIosPlatform.cs`, `Cisco/CiscoNxosPlatform.cs`; `Arista/AristaPlatform.cs` for a package other than Cisco, which keeps its own copy of the building block (`ClassicCliPieces`, held to the Cisco one by `AristaCiscoDriftTests`) |
   | a Cisco-like CLI without an enable mode | `Frr/FrrPlatform.cs` (no commit model: lines apply at once), `Cisco/CiscoXrPlatform.cs` (session candidate) |
   | a session-private candidate | `Vyos/VyosPlatform.cs`, `Cisco/CiscoXrPlatform.cs`, `Huawei/HuaweiVrpv8Platform.cs` |
   | an account-owned (persistent) candidate | `Nokia/NokiaSrlPlatform.cs` |
   | a shared candidate | `Juniper/JunosPlatform.cs`, `PaloAlto/PanOsPlatform.cs` |
   | a shell with `sudo` | `Linux/LinuxPlatform.cs` |
   | a console with no known platform | `Generic.cs` in `NetTiller.Core` |
   | block-structured configuration | `Fortinet/FortinetPlatform.cs` |

2. **Create the project** `src/nettiller/Drivers/<Vendor>/NetTiller.Drivers.<Vendor>.csproj`. It references
   `NetTiller.Core` and, for a port-state profile, `NetTiller.Profiles`, and nothing else, declares no package and grants
   `InternalsVisibleTo` to its own test project only (`VendorDriverRuleTests` pins these three rules). Like its
   siblings it has its own `Description` and is marked AOT-compatible. Add the folder to the `Remove` globs of
   `src/nettiller/Drivers/NetTiller.Drivers.csproj` (`VendorFolderExcludesTests`), and the project to
   `dotnet-projects.slnx` and the `linux`, `windows` and `windows-ci` solution filters.
3. **Write the descriptor.** An `internal static class <Vendor>Platform` with an
   `internal static PlatformDescriptor Descriptor { get; }`, the detection signatures and, where the platform takes part
   in Port/Down, a profile attached with `WithExtension`. Document in the class remarks the prompt shapes, the setup,
   the commit dialog and the evidence of the rejection texts, as the sibling files do. A descriptor is immutable; derive
   one from another with a `with` expression. Leave `Terminal.EnterSequence` at its default (a line feed) unless the device
   needs another Enter key in every session, as `MikroTikPlatform` does (a carriage return, pinned by `MikroTikEnterTests`):
   it takes the characters only, one or two of them, and it is the lowest of the layers that a host can override
   ([Enter sequence](../../guide/nettiller/03-options.md#enter-sequence)). A vendor package whose devices often need a
   host setting may give its options class an `EnterSequence` that forwards to `UpdateEnterSequence`, as the Linux, Juniper
   and PaloAlto packages do.
4. **Add a driver class:** `internal sealed class <Vendor>Driver : DeviceDriver` with a constructor that calls
   `base(<Vendor>Platform.Descriptor)` (`FrrDriver` is nothing more). Override a hook only where
   [section 14.1](../../guide/nettiller/14-adding-a-platform.md#141-what-a-descriptor-expresses-and-what-needs-a-hook) says data cannot do it.
5. **Add the verbs.** A `public static class <Vendor>DriverExtensions` with the constants `OWNER` (the assembly name)
   and `GROUP`, one static `DriverDefinition(GROUP, <Vendor>Platform.Descriptor, static _ => new <Vendor>Driver())`, and
   the verb pair `Add<Vendor>Driver` and `Remove<Vendor>Driver` on `IDriversBuilder`, which call
   `drivers.Add(OWNER, definition)` and `drivers.Remove(OWNER, <Vendor>Platform.Descriptor.Name)`. Adding the same
   definition again changes nothing. The factory must create a new driver for every call. What else the platform brings
   goes into the same verbs: a command set with `drivers.AddFileTransferCommandSet(...)`, and configuration data with
   `drivers.ConfigureConfigRules(...)`. The remove verb takes its volatile-line and secret-line rules out again
   (`AristaDriverExtensions`); family name and prefix switches stay, because no verb removes one.
   `test/nettiller/Acme/AcmeConfigData.cs` contributes such data from an assembly that `NetTiller.Core` grants nothing.
   Then reference the project from the umbrella package and add the verbs to
   `AddDefaultDrivers` and `RemoveDefaultDrivers` ([the umbrella package](../../guide/nettiller/02a-layering-and-feature-model.md#the-umbrella-package)), unless the package is
   [experimental](../../guide/nettiller/07b-platform-notes-and-experimental-drivers.md#74-experimental-drivers): then the default verbs leave it out. Templates, when the
   platform has them, are a folder `templates` of the project with verbs of their own on `ITemplatesBuilder`
   ([template packs](../../guide/nettiller/04b-parsing-templates.md#template-packs)).

   The device type keys are **derived** from the descriptor: the name and every alias are registered, and nothing else.
   A key names a platform and no protocol; the protocols that reach it are those whose login style its `AcceptedLogins`
   holds.
6. **Keep the descriptor valid.** `Validate()` reports every problem at once, and both `drivers.Add` and the driver
   constructor throw an `ArgumentException` that lists them. `DescriptorChecks` is a public static class with the four
   checks that a descriptor part or an extension of a package needs (`Add`, `Command`, `Pattern`, `Copy`); its other
   members are internal. The rules, by part:

   | Part | Rule |
   |---|---|
   | Names | `Name` and each alias: lower case, letters, digits and underscores, starting with a letter; no duplicate. A name carries no protocol, and nothing cuts a suffix from it. `TemplatePlatform`, each `TemplateFallbackPlatforms` entry (no duplicate) and `FileTransferPlatform` follow the same grammar |
   | Login styles | `AcceptedLogins` holds at least one style ("At least one login style is required."), each `TransportAuthenticated` or `InBandDialog` ("A login style must be TransportAuthenticated or InBandDialog.", which also refuses `Unspecified`), listed once ("A login style is listed twice."); the order given is kept. `DialogLogin` needs `InBandDialog` ("A login dialog needs the in-band dialog login style.") |
   | Patterns | every pattern is present, compiles, does not match the empty string and evaluates within 1 s on the empty input; the enable secret pattern, every startup question pattern and the user name, password and prompt patterns of the login dialog are anchored to the end (`$`, `\z` or `\Z`) |
   | Setup | at most one paging step and one width step; a step that does not verify the echo needs an expected text; a platform that finds its base prompt after setup has no step that finds it again |
   | Modes | an enable step needs a mode rule for the enable prompt, and a platform without one has no enable rule; a configuration mode needs a rule for its prompt (unless it is the privileged mode, which has no commands of its own and needs an enable step); a candidate target mode needs the candidate commit model |
   | Commit | a configuration mode needs a commit model other than `None`; `None` and `Immediate` carry no candidate settings; a candidate platform declares a lifetime, a commit command and a positive success marker (a pattern, or an empty reply that means success); the comment, trial and check features are declared exactly when their templates (or check markers) are set; `DiscardsAll` needs a session-private candidate or a discard on exit; a discard on entry or exit needs a discard command unless the candidate is session-private; the block-aware reject model does not belong to a candidate platform |
   | Error patterns | `Origin` and `Source` are mandatory; the scope must exist on the platform (`ConfigLine` needs a configuration mode, `Commit` a candidate model, `Save` a save) |
   | Save | a save that runs in a configuration mode needs one; a confirmation needs its question pattern |
   | Extensions | a key follows the grammar of [the feature model](../../guide/nettiller/02a-layering-and-feature-model.md#the-feature-model), no value is `null`, each value reports the key it is held under and validates itself under `Extensions[<key>]`. The port-state profile (`PortStateProfile`, [the profiles package](../../guide/nettiller/02c-third-party-package-and-standalone-guarantee.md#the-profiles-package)) checks that the status command and every diagnostic command are one line and contain the placeholder `{interface}`, and the first diagnostic command is the status command; every shutdown and no-shutdown line is one line and at least one of each list contains the placeholder; a profile that supports remediation lists both; every pattern compiles with the options of the linear-time engine (non-backtracking, anchors at every line, invariant culture; so no lookaround or backreference) and does not match the empty string; the name pattern has a group called `name`; each device type in `ExceptDeviceTypes` is non-blank, carries no `_ssh` or `_telnet` suffix (ignoring case) and is listed once. That the diagnostics are read-only is a check of the tests of the profiles package |
   | Timing, detection | waiting times are positive and settle times lie between zero and 10 s; a detection priority is 1 to 99 |

7. **Write the detection signatures and the error patterns.** A `DetectionSignature` is a `Command` and a `Pattern`
   (or the login text, `DetectionSource.LoginText`), with a `Priority` from 1 to 99 (default 50): `SPECIFIC_PRIORITY`
   for a fingerprint that only this platform prints, `SHARED_PRIORITY` for one that a family of platforms or every
   system of the same host kind prints. The highest priority that matched scores the platform, and a score at or above
   `DeviceTypeDetectionOptions.EarlyStopAccuracy` (90 by default, `SPECIFIC_PRIORITY`) ends detection. The pattern must not be fooled by the
   prompt that ends the reply. The detector reads the signatures of every registered platform
   ([section 4.5](../../guide/nettiller/04d-structured-chain-and-detection.md#45-device-type-detection)), so a platform without signatures is never detected. An `ErrorPattern` is
   evaluated case-exactly against the reply of the command its scope names, with the echo and the prompt taken away:
   anchor it to the start of a line (`^`, `RegexOptions.Multiline`) and name the rejection, not the word "error". Name
   the evidence in `Source` and its quality in `Origin`: `Capture` (taken from a real device or lab image),
   `Transcript`, `Documentation` or `Inherited` (the last three are unverified). **A platform that has devices to test
   against allows only `Capture` patterns.** Nothing enforces this for every platform, so it is a review item.
8. **Write the tests** in `test/nettiller/Drivers/<Vendor>/NetTiller.Drivers.<Vendor>.Tests`
   ([section 13.15](testing.md#1315-vendor-test-projects-and-the-aggregate-checks)) and add the project to a step of the
   `test-nettiller-drivers` job of `.github/workflows/build-and-publish.yml`. Mirror a sibling:
   - the description: it validates clean, and the facts the engine relies on (prompts, setup, commands, commit model,
     save, retrieval) are what the device does;
   - the driver and the verbs: the keys resolve to a new driver instance each time, the verbs add and remove what they
     say, and scripted transcripts cover login, setup, entering and leaving modes, a rejected line, commit, save and the
     unhappy paths. The scripted devices, the fake clock and the recording doubles are described in
     [section 13.2](testing.md#132-test-doubles-nettillertestkit-and-testnettillercoretestdoubles); a transcript that is taken
     from a real device or container goes into a `*Captures` class that records the provenance in its XML
     documentation, and the rejection patterns cite it. A test that needs the internals of `NetTiller.Core` belongs in
     `NetTiller.Core.Tests`;
   - a live test, if a lab image exists: the Docker tier
     ([section 13.5](testing.md#135-integration-tests-against-a-real-ssh-server)) for a shell or SSH server, the ContainerLab
     tier for a network operating system. The ContainerLab tier has a `Live/` folder in
     `NetTiller.Integration.Standalone.Tests` (one `RouterLab` family per platform, driven through the client) and a
     `ContainerLab/` folder in `NetTiller.Integration.Workflow.Tests` (the workflows on real nodes); every such class
     carries `Category=ContainerLab` and exactly one `Lab` trait, and a class of the `Live/` folder carries
     `Category=Docker` as well
     ([the NetTiller integration tier](../containerlab/integration-tier.md#10-the-nettiller-integration-tier),
     [the ContainerLab tiers](../development-process.md#containerlab-tiers)).
9. **Update the guards that list every platform.** Most of them read `AllDrivers.Registry`, the registry of
   `AddEveryDriver` of the TestKit (the default drivers and the experimental ones), and fail loudly when a platform of it is missing from their data:
   - `BuiltInDriverContractTests` (and its harness, `BuiltInDriverHarness`): the driver contract suite
     ([section 13.2](testing.md#132-test-doubles-nettillertestkit-and-testnettillercoretestdoubles)) runs every scenario for every
     platform, so a new one needs a harness entry: prompt samples of each mode (`_promptSamples`), whether it has file
     transfer, templates and a port-state profile, a scripted device and its budget (`SetupLatencyDevices` and the table
     of `SetupWindowBudgetTests`). The suite is public in `NetTiller.Testing`, so the author of a package runs it to check
     a driver of their own;
   - `PortStateGoldenTests` (`test/nettiller/Profiles/Port/BuiltIn`): the profile that `GetPortStateProfile` answers for
     every key that has one, and the keys that must have none, compared with the frozen vectors in `PortStateGolden.txt`
     (the rendered commands for five interface names, the text of every pattern list, the name pattern and the flags).
     The keys of the golden must equal the device types of the registry. The file is the artefact; rewrite it only on
     purpose, by running that test class with `NETTILLER_UPDATE_PORT_GOLDEN=1`, review the diff, and rebuild (the file
     is embedded);
   - `VendorPortStateProfileTests` (same folder): which keys have a profile, which share one, the derived flags and the
     diagnostics that the Port/Down flow relies on; and `PortPlatformCatalogTests` (`test/nettiller/Workflow/Planning`
     and `test/nettiller/DTFx/Planning`): the profiles as the workflow and the orchestration receive them;
   - `DefaultDriverKeysTests`: the exact count of keys, the name and the aliases of each descriptor and no other key;
     `TelnetPlatformsTests`: the platforms that accept the in-band dialog login are the listed ones, and `generic` is
     the only one of them without a `DialogLogin`;
   - `DeviceDriverCommitSafetyTests` (`FamilyOf` and the expected-rule table): the commit-safety rule of
     [section 8.1](../../guide/nettiller/08-commit-model-safety.md#81-the-guard-rule) for the new driver; `DefaultErrorPatternTests`: the default pattern of every
     registered type matches the rejection texts of the scripted transcripts and none of the ordinary texts the test
     lists as negatives;
   - the umbrella tests in `test/nettiller/Drivers` (`UmbrellaVerbsTests`, detection across vendors), and the
     [aggregate template checks](testing.md#1315-vendor-test-projects-and-the-aggregate-checks): the platform files of all vendor
     folders and the shared one together equal the template platforms of the registry, each vendor file equals the
     drivers of its vendor, platforms, template names and catalog rows do not overlap between vendors, the folders carry
     the same release and licence, the catalog patterns and the counts are pinned, and `AddDefaultTemplates` serves every
     platform that has templates, the experimental ones excepted;
   - `BundlePlatformReachabilityTests` and `PlatformFileGrammarTests` (`test/nettiller/Templates/TextExtract/Bundle`):
     the shared file `src/nettiller/Templates/TextExtract/bundle-platforms.txt` lists, each once and marked
     `no-templates`, the template platforms of the drivers whose package has no `templates` folder, and its grammar is
     pinned. A driver without templates adds its platforms there;
   - the AOT smoke host, whose `expected-output.txt` records the device-type counts
     ([section 13.8](integration-tiers.md#138-the-native-aot-smoke-host));
   - for a new vendor project, the pins of `test/architecture`: the number of vendor projects in
     `NetTillerAotSmokeRuleTests` and in `BannedApiScanTests`, and the list of driver project names in
     `NetTillerStandaloneRuleTests.NetTillerProjects_ShouldHoldTheUmbrellaAndEveryVendorDriverProject`.
10. **Source rules and notices.** `BannedApiScanTests` covers `src/nettiller/Drivers` (as it does the drivers and the
    engine of `NetTiller.Core`): no `Task.Delay`, `Thread.Sleep`, clock read (`DateTime.Now`, `Environment.TickCount`,
    `Stopwatch`) or timer outside the injected `TimeProvider` (`DriverContext.TimeProvider` inside a hook).
    `ReflectionScanTests` forbids reflection, run-time code generation and direct reads of manifest resources there (a
    package reads its embedded templates through `EmbeddedTemplateSource`). Every public member needs its XML
    documentation. Text, patterns or data that come from third-party work need the licence notice of that work in
    `THIRD-PARTY-NOTICES.md`; a platform written from the observed behaviour of its devices needs none. A package with
    a `templates` folder that holds `NTC_TEMPLATES_VERSION` packs the ntc-templates notice automatically; list the folder
    in `ThirdPartyNoticeRules.VendoredTemplateFolders` and add the vendor to the table of
    `scripts/pwsh/Sync-NtcTemplates.ps1`.

    **Locally changed templates.** A converted template may be changed by hand, where the device prints what the upstream
    template does not read. Keep the three notice lines and replace "otherwise unmodified" in the second one by
    `modified for <release> (<what>)`, list the file in `templates/LOCAL_TEMPLATES` with the reason after `#` (the list is
    not embedded: exclude it in the project file), and update what pins the folder: the recorded content hash in
    `ProductNameAllowList` and, in a package that has one, the digest of its templates. A re-sync writes the converted
    files over the changed ones; `LocalTemplateRuleTests` of the MikroTik tests then names each listed template, whose
    change is applied again from the git history. A folder of another vendor that gets a list needs the same test.
11. **Update the documentation.** Add the platform to the catalogue and the [vendor packages](../../guide/nettiller/07a-driver-catalogue.md#vendor-packages) table of
    [section 7](../../guide/nettiller/07a-driver-catalogue.md#7-driver-catalogue) (with the counts), its quirks to
    [section 7.1](../../guide/nettiller/07b-platform-notes-and-experimental-drivers.md#71-platform-notes-and-quirks), its commit rows to [section 8](../../guide/nettiller/08-commit-model-safety.md#8-commit-model-safety) for a
    candidate platform, and its pack to [template packs](../../guide/nettiller/04b-parsing-templates.md#template-packs). For Port/Down the profile on the descriptor is
    all that is needed: the workflow and the orchestration read it through the `Port/Profile` step and activity from the
    driver registry of the worker ([section 12.7](../../guide/nettiller/12b-commit-model-fleet-port-down-and-planners.md#127-port-down-diagnosis-and-remediation-portdown)).
