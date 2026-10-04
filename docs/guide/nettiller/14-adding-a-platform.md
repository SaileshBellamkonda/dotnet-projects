# NetTiller — Adding a platform

## 14. Adding a driver

A platform is data. Adding one means writing a `PlatformDescriptor`, a `DeviceDriver` subclass that passes it to the
base class, and a verb that registers the two. The driver overrides something only for the behaviour that data cannot
express. Everything else (session setup, modes, rejection detection, commit, save, configuration retrieval, detection,
the login dialog) is run by the engine from the descriptor. `NetTiller.Core` ships the generic platform only; every other
platform that NetTiller ships comes from a vendor package ([Vendor packages](07-driver-catalogue.md#vendor-packages)).

### 14.1 What a descriptor expresses and what needs a hook

| Need | Where it goes | Example |
|---|---|---|
| Names and aliases; the template platforms and the file-transfer platform name; whether the device accepts further channels | `Name`, `Aliases`, `TemplatePlatform`, `TemplateFallbackPlatforms`, `FileTransferPlatform`, `SupportsMultipleChannels` | `huawei` (`TemplatePlatform`), `cisco_ios` (`FileTransferPlatform`), `linux` (both, and `SupportsMultipleChannels`) |
| Which kinds of login the platform accepts, so which session protocols reach it | `AcceptedLogins` (`TransportLoginStyle` values; `[TransportAuthenticated]` by default) | `cisco_ios` (both styles), `vyos` (the default) |
| The login dialog of a protocol that logs in inside the session | `DialogLogin` (a `DialogLoginSpec`), with `InBandDialog` in `AcceptedLogins` | `cisco_ios`, `huawei` |
| The family of configuration rules (the volatile lines) the platform belongs to | `ConfigFamily` ([section 5](05-configuration-utilities.md#5-configuration-utilities)) | `cisco_ios`, `mikrotik_routeros` |
| The device commands of a file transfer (file system, existence, size, hash, free space, staging) | A `FileTransferCommandSet` registered with `AddFileTransferCommandSet`; the descriptor names it with `FileTransferPlatform` | `linux` (staged uploads, `sha256sum`), `cisco_ios` (`dir`, `verify /md5`) |
| Terminal type, width, Enter sequence, escape-sequence stripping, logout command, options that travel in the login name | `TerminalSpec` (`LoginNameSuffix`, `PreStripPattern`) | `generic` (no logout command), `mikrotik_routeros` (`LoginNameSuffix`) |
| Prompt terminators and pattern, base-prompt shortening, context lines, mode rules, questions at the first prompt, the text of a device that is still starting (`StartingUpPattern`, which fails the open with a retriable failure), the mode taken from the prompt that ends the reply to a mode command (`TrustsReplyPrompt`: a prompt that is drawn whole and settles in the reply, so no Enter is needed to read it again), a command that changes what the prompt shows (`ContextSwitchPattern`), a device that stops and waits for input in the middle of a reply (`ArgumentQuestionPattern`, `ArgumentQuestionAsksConfirmation`, `PagerPattern`, `PagerQuitKey`), log messages the device prints into the session on its own, after a prompt or inside an echo (`LogMessagePattern`) | `PromptSpec`, `ModeRule`, `StartupQuestion` | `paloalto_panos` (`StartingUpPattern`), `nokia_srl` (two-line prompt), `cisco_ios` (20 characters, initial dialog, `TrustsReplyPrompt`, `LogMessagePattern`), `frr` (`TrustsReplyPrompt`), `cisco_asa` and `mikrotik_routeros` (`ContextSwitchPattern`), `mikrotik_routeros` (question and pager), `fortinet` (question that asks for a confirmation) |
| Setup commands, each with an expected reply, a role (paging, width) and its own waits | `SetupStep` | every platform with paging |
| A privileged mode with a secret prompt | `EnableSpec` | `cisco_ios` (`enable`), `linux` (`sudo -s`) |
| A configuration mode: enter, exit, refusal handling | `ConfigSpec` | `cisco_ios`, `vyos`, `nokia_srl` |
| Rejection texts, each with its scope and the evidence behind it | `ErrorPattern` | `vyos`, `nokia_srl`, `frr`, `mikrotik_routeros` (captured) |
| Commit model, candidate lifetime and discard rules, commit line, comment, trial commit, check, questions, success markers | `CommitSpec`, `CommitQuestion` | `vyos`, `cisco_xr`, `juniper_junos` |
| Save, with or without a confirmation question | `SaveSpec` | `cisco_ios`, `huawei` |
| The commands that read the configuration, and the lines of the reply that are no part of it | `ConfigRetrievalSpec` | `cisco_ios`, `mikrotik_routeros` |
| Waiting times | `TimingSpec` | no vendor platform changes the default waits for configuration retrieval, save, preparation and commit |
| Typed data of a use case built on NetTiller, which Core carries, validates and merges but does not read: what the port-down flow needs of a platform (the commands that read and change the state of an interface, the patterns that read their output, the aliases the profile does not apply to) | `Extensions` (`IPlatformExtension` values under their keys; `WithExtension`, `TryGetExtension<T>`); the port-state profile is a `PortStateProfile` of `NetTiller.Profiles` under `port-state` ([The profiles package](02-projects-and-packages.md#the-profiles-package)) | each of the 15 vendor platforms carries a profile (`huawei_vrpv8` the one of `huawei`); `generic` carries none, and the profile of `cisco_ios` does not apply to `cisco_ioswlc` (`ExceptDeviceTypes`) |
| Detection probes | `DetectionSignature` | every platform except `generic` |

`PlatformDescriptor.Validate()` reports every problem with a fixed text under the member path. The members that
`mikrotik_routeros` relies on follow these rules:

| Member | Rule |
|---|---|
| `TerminalSpec.LoginNameSuffix` | `null` (the default) sends the account name as configured. Otherwise the text starts with a plus sign and holds no white space or control character (`+ct512w1000h`). The session factory appends it to the account name of a connection that opens a shell, unless the name already holds a plus sign, and never to a connection that opens no shell (a file transfer). RouterOS is the only shipped platform that sets it, and it accepts the transport-authenticated login only |
| `TerminalSpec.EnterSequence` | The platform's Enter key: `\n` by default, which only `mikrotik_routeros` changes (to `\r`). One or two characters, each a carriage return or a line feed, and the characters themselves: the names `CR`, `LF` and `CRLF` belong to the settings of a host. The descriptor is the lowest of five layers: a host or domain can set another one for a device type with `UpdateEnterSequence`, the vendor options, `NetTillerOptions` or the target ([Enter sequence](03-options.md#enter-sequence)), so a driver sets it only for what the platform itself needs |
| `PromptSpec.ArgumentQuestionPattern`, `PagerPattern` | `null` (the default) for a platform that has no such stop. Otherwise a non-empty .NET regular expression that compiles and cannot match the empty string, matched against the end of the text a command printed, with its own `...PatternOptions` (`RegexOptions.None` by default) |
| `PromptSpec.ArgumentQuestionAsksConfirmation` | `false` (the default) when the question asks for a missing argument, so the command applied nothing. `true` when it asks for a confirmation (a password, `y` or `n`): the failure then quotes the question and reports `DeviceStateImpact.Unknown` ([section 4.2](04a-client-and-sessions.md#42-command-options-and-results)) |
| `PromptSpec.PagerQuitKey` | A non-empty string of printable characters without a line break; `q` by default. Written as it is, with no Enter |
| `PromptSpec.ContextSwitchPattern` | Matched against a command line and a configuration line (see below) |

`ContextSwitchPattern` is for a device whose prompt a command changes: a firewall with several security contexts that
draws the name of the context in its prompt (`cisco_asa`: `changeto`) and a router that shows its identity in the
prompt (`mikrotik_routeros`: `/system identity set`). A command that matches is sent without the Enter that learns the
current prompt (that prompt is about to change), and its reply ends at any prompt of the platform unless the caller names
a reply end pattern. A configuration line that matches is read the same way by `SendConfigAsync`: its reply ends at any
prompt of the platform (not at the base prompt and not at the `PromptSuffix` of the options), and the session then finds
the base prompt again before the next line. In both cases the base prompt is found again, so that the lines that follow
end at the prompt as it is now.

What needs a hook is behaviour that depends on what the device prints at run time (a branch, a loop, a question whose
answer depends on its text) or on the host. A driver overrides the matching `protected internal virtual` hook
(`protected override` in a driver outside `NetTiller.Core`), or the matching virtual member where the table names one;
the descriptor still supplies everything else, and the override can run the base flow with `base.<Hook>(...)`. The
shipped drivers show where the line is:

| Behaviour | Hook or member | Overridden by the driver of |
|---|---|---|
| Waiting for the first prompt after an SSH login before anything is written | `LoginAsync` | `huawei`, `huawei_vrpv8` |
| Preparation that branches on the first output (leave a login shell, wait for readiness, accept a banner, detect virtual domains and the OS release, reach the privileged mode during preparation) | `PrepareAsync` | `juniper_junos`, `fortinet`, `cisco_asa`, and `generic` (no wait for a prompt; the terminal-server driver derives from it) |
| A privileged-mode exchange that has another shape than "command, secret prompt, secret" | `EnterEnableAsync` | `cisco_asa` |
| Block-structured configuration that must be aborted, the count of lines the device keeps after a rejection, and settings that outlive the session | `EnterConfigAsync`, `ExitConfigAsync`, `LeaveConfigAfterFailureAsync`, `RetainedLineCountAfterRejection`, `CleanupAsync`, `CleanupRestoresDeviceSettings`, `DefaultErrorPattern` | `fortinet` (`mikrotik_routeros` overrides `DefaultErrorPattern` as well) |
| A command that the device takes only in another scope of its command line, typed around each send of it | `EnterCommandScopeAsync`, `LeaveCommandScopeAsync` | `fortinet` (the global scope of a unit with virtual domains) |
| A value that belongs to the host, or the text of a failure | `GetConfigCommand`, `EnableFailureMessage` | `linux` (both; `RunningConfigCommand`), `cisco_asa` (`EnableFailureMessage`) |
| Also overridable, used by no shipped driver | `DialogLoginAsync`, `ExitEnableAsync`, `SaveAsync`, `SaveWithAnswerAsync`, `CommitAsync`, `IsCandidateCleanAsync`, `DiscardAsync` | none |

`CleanupRestoresDeviceSettings`, `DefaultErrorPattern` and `GetConfigCommand` are public virtual members and
`EnableFailureMessage` is a protected one; the other entries are the hooks.

A hook receives a `DriverContext`: `WriteLineAsync`, `WriteAsync`, `WriteSecretAsync` (with a `DriverSecret`, either
`Password` or `PrivilegedModeSecret`), `ReadUntilAsync` (with a `DriverRead`; `DriverRead.ToPrompt` and `DriverRead.ToPattern`
build the common requests), `ReadUntilPromptAsync`, `ProbePromptAsync`, `RebasePromptAsync`, and the state
`CurrentPrompt`, `PromptBlock`, `Mode`, `BasePrompt`, `InitialMode`, `Descriptor`, `TimeProvider`, `Logger`,
`Username`, `HasPrivilegedModeSecret`, `VerifiesEcho` and `ShellStateKnown` (`false` once an operation may have left a command
half-typed, a block open or a question unanswered). A hook never handles the text of a secret: it names the secret and
the engine types it, scrubs it and keeps it out of logs. A `DriverRead` and a `ReadPattern` may carry a settle of
their own (`DriverRead.Settle`, `ReadPattern.Settle`): how long the channel must stay silent after that pattern
matched; `ReadPattern.Settle` is `null` for the settle of the read, and zero ends the read at the match, which suits a
question that waits for its answer and cannot be drawn again.

**What a driver outside `NetTiller.Core` can use.** The vendor packages see no internals of `NetTiller.Core`, so what they
use is open to a host and to a third-party package too; `DriverSpiSurfaceTests` pins it.

| Kind | Members |
|---|---|
| Hooks (`protected internal virtual` on `DeviceDriver`) | `LoginAsync`, `DialogLoginAsync`, `PrepareAsync`, `EnterEnableAsync`, `ExitEnableAsync`, `EnterConfigAsync`, `ExitConfigAsync`, `LeaveConfigAfterFailureAsync`, `EnterCommandScopeAsync`, `LeaveCommandScopeAsync`, `SaveAsync`, `SaveWithAnswerAsync`, `CommitAsync`, `IsCandidateCleanAsync`, `DiscardAsync`, `CleanupAsync`, `RetainedLineCountAfterRejection` |
| `protected` instance members | `Descriptor`, `EnableFailureMessage`, `CommitPlanAsync` (not virtual) |
| `protected static` building blocks | `RequireComplete`, `ReadBudget`, `EchoOf`, `SendLineAsync`, `QuestionMap<T>`, `RunSetupAsync`, `RunStepsAsync`, `EnterEnableAsync` (the form that takes a failure message), `IsPrivileged`, `PlanOf` |
| `protected static` wrappers that run a driver operation on a `DeviceSession` | `RunDriverAsync<T>`, `CommitWithAsync` |
| Public types | `CommitPlan`, `CommitVariant`, `RejectedSend`, `RejectionCleanup`, `DriverDefinition`, `DriverOperations` (`AddExtension`, `UpdateExtension` and `RemoveExtension` under an owner), `DescriptorChecks` (`Add`, `Command`, `Pattern`, `Copy`) |
| Public members | `DeviceSession.IsEnabledAsync`, `CommitSpec.CommentProblem`, `DriverContext.ShellStateKnown`, `DetectionSignature.SPECIFIC_PRIORITY` (90) and `SHARED_PRIORITY` (75) |

The static building blocks and wrappers that take a `CancellationToken` take it last, with `= default`
(`SendLineAsync(context, line, stops, timeout, forceEcho = false, cancellationToken = default)`).
`CommitWithAsync` asks the [session write gate](04c-sessions-and-governance.md#411-the-session-write-gate) about the commit, with its comment and the
`CommitDetail` the driver passes; `RunDriverAsync<T>` asks no gate, and with `NetTillerOptions.RedactCommandOutput` on it
refuses an operation whose result is not a `string`. From the first write of such an operation that holds more than white
space, no failure of it is retriable, because the session cannot tell which write changes the device.

**Commit forms of your own.** A driver describes the commit as a `CommitPlan` (the line, the variant, the timeout, the
success patterns and the questions; `PlanOf` fills in the rest from the `CommitSpec`) and runs it with
`CommitPlanAsync`, which also maps a failure after the commit line to `DeviceCommitOutcomeUnknownException` (not for a
check). Build `CommitPlan.Timeout` with `ReadBudget`, which turns zero or less into no practical limit: a timeout that
is not positive throws an `ArgumentOutOfRangeException` where it is assigned (also by `PlanOf` and `with`), so it is
refused before anything is sent when the driver builds the plan first. `Line` is checked the same way: a `null` line
throws an `ArgumentNullException`, and a blank line (it would type the Enter key alone) or one that is not one line of
printable text an `ArgumentException`. `SuccessPatterns` and `Questions` are checked
the same way and throw an `ArgumentException`: a `null` list or entry, a success pattern that is not a valid regular
expression, a question pattern that is empty, invalid or matches the empty string, and an answer that is not one line (a
trailing line break is allowed). An empty success pattern is accepted and makes every reply with text a success. A
pattern that takes too long on the text of the device can only be found after the line; the outcome is then unknown
([section 8.3](08-commit-model-safety.md#83-commitoutcomeunknown)), and a check fails with a `DeviceReadException`. A plan also needs a way to
report success, at least one success pattern or `EmptyReplyIsSuccess`: `CommitPlanAsync` refuses a plan with neither
with an `ArgumentException` before it writes anything, because the commit would take effect and then be reported as
failed. In a send with `CommitAfter` the configuration lines were sent before the refusal, and they stay on the device
uncommitted. **A commit line that is written in any
other way does not get the mapping** ([section 8.3](08-commit-model-safety.md#83-commitoutcomeunknown)): the override throws the exception
itself (`CommitConfirmed = false`) when the device stops answering after the line or a pattern runs out of match time on its reply, or it calls `base.CommitAsync`. A
failure of a step that follows a completed commit is still reported with `CommitConfirmed = true` by the session. The
IOS XR, Junos and PAN-OS packages build their own commit forms (labels and `commit replace`, `and-quit`, forced and
partial commits) this way; the option records are internal to those packages, so a caller of the client gets what
`CommitRequest` carries (`Comment`, `Timeout`, `ConfirmDelay`, `Check`).

### 14.2 Steps in the library

Contributor material, moved to [docs/dev/nettiller/adding-a-driver.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/adding-a-driver.md#142-steps-in-the-library).

### 14.3 Adding a platform from a host application

A host adds or replaces a platform without changing the library: write a descriptor, subclass `DeviceDriver`, and
register it with `ConfigureDrivers`. The descriptor types and the protected constructor are public. This example
registers a placeholder platform with one illustrative hook:

```csharp
using System.Text.RegularExpressions;
using GoldBull.NetTiller.Core;
using GoldBull.NetTiller.Core.Drivers;

/// <summary>The driver of a placeholder platform.</summary>
public sealed class AcmeOsDriver() : DeviceDriver(AcmeOsPlatform.Descriptor)
{
    // Illustrative hook: run the base preparation, then one more command.
    protected override async ValueTask PrepareAsync(DriverContext context, CancellationToken cancellationToken)
    {
        await base.PrepareAsync(context, cancellationToken).ConfigureAwait(false);
        await context.WriteLineAsync("set cli confirm off", cancellationToken).ConfigureAwait(false);
        _ = await context.ReadUntilPromptAsync(cancellationToken).ConfigureAwait(false);
    }
}

internal static class AcmeOsPlatform
{
    internal static PlatformDescriptor Descriptor { get; } = new()
    {
        Name = "acme_os",
        Prompt = new PromptSpec
        {
            Pattern = @"[#>][ \t]*\z",
            Modes = [new ModeRule { Mode = PlatformMode.Config, Pattern = @"\(config\)#[ \t]*\z" }],
        },
        Setup = [new SetupStep { Command = "terminal length 0", Role = SetupStepRole.Paging }],
        Config = new ConfigSpec { EnterCommand = "configure", ExitCommand = "end" },
        Commit = new CommitSpec { Model = CommitModel.Immediate },
        Save = new SaveSpec { Command = "write" },
        Retrieval = new ConfigRetrievalSpec { RunningCommand = "show running-config" },
        ErrorPatterns =
        [
            new ErrorPattern
            {
                Pattern = @"^% Invalid",
                Options = RegexOptions.Multiline,
                Origin = PatternOrigin.Transcript,
                Source = "vendor transcript (placeholder)",
            },
        ],
    };
}
```

The registration goes in the host's startup code and registers the key `acme_os`. The descriptor names no login style,
so it has the default, `[TransportAuthenticated]`, and SSH reaches it. `AddDefaultDrivers` is optional here; it is the
verb of the [umbrella package](02-projects-and-packages.md#the-umbrella-package) that adds the shipped vendor drivers, the
experimental ones excepted:

```csharp
using GoldBull.NetTiller.Core;
using GoldBull.NetTiller.Core.Features;
using GoldBull.NetTiller.Drivers;
using GoldBull.NetTiller.Protocol.Ssh;

// "services" is the host's IServiceCollection.
services.AddNetTiller("NetTiller")
    .UseSshProtocol("NetTiller:Ssh")
    .ConfigureDrivers(static drivers => drivers
        .AddDefaultDrivers()
        .Add("Contoso.Hosting", new DriverDefinition("Contoso", AcmeOsPlatform.Descriptor, static _ => new AcmeOsDriver())));
```

A hook that a driver outside `NetTiller.Core` overrides is `protected override`. Without any hook the driver is just the
constructor call (the minimal descriptor that the driver of `NetTillerParsePlatformTests` in
`NetTiller.Workflow.Steps.Tests` passes has only a `Name`). What applies to a host platform:

- **The registry is shared.** The verbs of every `ConfigureDrivers` call, keyed or not, run at once in call order (a
  keyed call records an Information finding that it applies to every credential domain), and the container applies what
  they recorded to a copy of the generic set, once per service provider. `Add` of a key that another owner holds is a
  problem of the feature log and changes nothing (the same owner adding it again changes nothing), `Update` changes the
  driver in place for every credential domain, and `Remove` removes one with everything attached to its key. A
  `DeviceDriverRegistry` the host registers itself before `AddNetTiller` wins and the operations are not applied to it
  (the validation of the options reports them), command sets included. The builder of the registry is internal, so such
  a registry is in practice `DeviceDriverRegistry.Default`, which holds the generic platform only.
- **Workers.** `AddNetTillerSteps` and `AddNetTillerActivities` do not return the NetTiller builder, so a worker host also
  calls `AddNetTiller(...).ConfigureDrivers(...)` ([section 11](11-workflow-steps.md#11-workflow-steps)). Both make the host fail at start
  when only the generic drivers are registered; a platform of the host counts as a driver beyond them.
- **Telnet.** Add `InBandDialog` to `AcceptedLogins` (`[TransportLoginStyle.TransportAuthenticated,
  TransportLoginStyle.InBandDialog]` keeps SSH) and describe the login in `DialogLogin`; without a `DialogLogin` the
  platform is reached raw. There is no second key: a credential domain that selected `UseTelnetProtocol` reaches the
  platform as `acme_os` over Telnet, and the Telnet gate of [section 7](07-driver-catalogue.md#7-driver-catalogue) applies.
- **A transport of a package.** The platform keeps its one key and accepts the transport when `AcceptedLogins` holds the
  login style of its `TransportDescriptor`. The package selects its transport with
  `UseCustomProtocol(owner, descriptor, factory)`, which is all it takes to use it; the port is given by the caller
  unless a default is declared, and no Telnet gate applies ([the seams](02-projects-and-packages.md#the-seams),
  [A host, end to end](02-projects-and-packages.md#a-host-end-to-end)).
- **File transfer** names a command set by `FileTransferPlatform`: `linux` or `cisco_ios`, which the Linux and Cisco IOS
  add verbs register, or one the host registers in the same callback as the driver with
  `drivers.AddFileTransferCommandSet(new AcmeOsFileTransferCommandSet())` ([section 6](06-file-transfer.md#6-file-transfer), **A command set
  for another platform**).
- **Templates.** `TemplatePlatform` names the platform whose templates the driver uses and `TemplateFallbackPlatforms`
  the platforms tried after it; a driver that wants other fallbacks overrides `DeviceDriver.GetTemplatePlatforms`
  ([section 4.4](04b-parsing.md#44-parsing-structured-output)). The shipped packs cover the shipped platforms only, so a host that
  registers a driver for another one (`hp_procurve`, `dell_force10`, ...) brings its own templates to
  `UseTextExtractTemplates`: a [template pack](04b-parsing.md#template-packs), or `TemplateDirectory` or `Providers`
  ([template engines and template sources](04b-parsing.md#template-engines-and-template-sources) says which platforms each source
  serves). A converted collection is made with `convert <source> <bundle> --platforms <file>`
  ([`textextract/converter-spec.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#4-the-converter-application-and-the-bundle)).
- **Port state.** The profile of Port/Down is not a member of the descriptor: it is a `PortStateProfile` of
  `NetTiller.Profiles` (command templates with the placeholder `{interface}`, and patterns, as text) that the descriptor
  holds as an extension (`descriptor.WithExtension(profile)`) or that the host attaches to the platform with
  `AddPortStateProfile` ([The profiles package](02-projects-and-packages.md#the-profiles-package)), and it is readable through
  `registry.GetPortStateProfile`. A shipped vendor platform already carries one, so a host replaces it with
  `UpdatePortStateProfile` after the driver verb; `AddPortStateProfile` with a different profile, called after the driver
  verb, is a start-up problem. The Port/Down workflow
  and orchestration read the profile through the `Port/Profile` step and activity, from the registry of the worker that
  runs the steps, so a host platform takes part in Port/Down once the worker registers its driver
  ([section 12.7](12-workflows.md#127-port-down-diagnosis-and-remediation-portdown)). Keep the descriptor in a static, as the example
  above does: the patterns of a profile are compiled to check them, about a millisecond for each, once for each
  `PortStateProfile` instance, so a driver that builds a new descriptor with a new profile for every session pays that
  every time.
- **Detection** works for a host platform as soon as its descriptor lists signatures.
- **Constraints.** `drivers.Add` validates the descriptor of the definition and throws an `ArgumentException` that lists
  the problems; the driver constructor validates the descriptor it is given when the first driver is created, so resolve
  the new key once in a startup check. The vendor commit options are not available to a host, which builds forms of its
  own as [section 14.1](#141-what-a-descriptor-expresses-and-what-needs-a-hook) describes.
