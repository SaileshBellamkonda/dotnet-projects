# NetTiller — Driver catalogue: platform notes, secrets, Linux and experimental drivers

### 7.1 Platform notes and quirks

Prompts, paging commands and rejection texts below come from the descriptors; "verified live" marks behaviour captured
from a real node or container, and everything not marked comes from scripted transcripts of the platform.

- **Terminal server / generic (`generic`, `generic_termserver`, `terminal_server`).** A raw
  channel for a device whose platform is not known. No setup, no logout command (the session just closes the
  connection), no modes, no save, commit or configuration command, and the session does not even wait for a first
  prompt, so a console that shows a banner and waits is usable at once. The prompt is any line ending in `#`, `>`, `$`
  or `%`; a device with another prompt needs `CommandOptions.ReplyEndPattern`. Prompt stripping removes the last line of
  an output. A configuration send has **no configuration mode**: its lines are written as ordinary commands and
  nothing is entered or left, so the lines select the mode themselves; `SaveAfter` and `CommitAfter` are refused
  before connecting. Over Telnet the platform is reached raw (no login dialog).
- **Device without a shell (`endpoint_only`).** A device with no command line, reached only through an API such as
  RESTCONF, has this built-in type, so that policies, audit entries and telemetry name a registered one. It accepts no
  login style: every call over a session protocol (a command, a configuration send, a configuration read) fails with a
  `DeviceUnsupportedException` before anything connects, while the client of a protocol with a connection of its own
  opens its endpoint as on any other type. A host can remove it, and it does not count as the driver beyond `generic`
  that the workflow steps and Durable Task activities ask for. A package that knows such a device registers a platform
  of its own with `PlatformDescriptor.HasNoShell` set and `AcceptedLogins` empty;
  `Validate()` reports every member that only a command line has. The driver contract suite of `NetTiller.Testing` is
  about command lines and does not apply to such a platform, and a protocol that borrows its channel from a session
  protocol needs a platform with a shell.
- **Cisco IOS family (`cisco_ios`, `cisco_xe`, `cisco_ioswlc`).** One description for the three types; they differ
  only in the parsing templates chosen from the device type. Setup is `terminal width 511`, `terminal length 0`, and
  then the base prompt is found; the base prompt is cut to 20 characters because IOS abbreviates the host name in the
  configuration modes. A router without a configuration asks
  `Would you like to enter the initial configuration dialog? [yes/no]:` and then `Press RETURN to get started`; the
  session answers `no` and Enter on the first prompt read (wording unverified against a device). Every `(config...)#`
  prompt is the one configuration mode, left with `end`. Save is `write memory` in the privileged mode; a
  `Destination filename [...]?` question, which the copy form of the save asks, is answered with Enter. The save is
  judged by its error text only (the family has no success marker). Besides the percent-sign rejections of the family,
  a configuration line answered with `% Type "... ?" for a list of subcommands` is rejected. All three types accept the
  in-band dialog login, and so Telnet. The dialog login of the IOS family, NX-OS and IOS XR fails at once on
  `Password required, but none set`. **Log messages:** a console session prints messages
  (`%FACILITY-SEVERITY-MNEMONIC: text`, with or without a sequence number and a time stamp) after the prompt it just
  drew and inside the echo of a command. The reads of a prompt and of an echo look past them
  (`PromptSpec.LogMessagePattern`). No logging setting of the device is changed, and a message that arrives within a
  reply stays in the output. Other waits (the `enable` password question, a confirmation) do not look past them.
- **NX-OS.** Same shape as the IOS family with the whole host name in the prompt. Escape sequences are stripped and
  a line feed with one or two carriage returns before it and at most one behind it is one line end (a virtual NX-OS
  7.3(0)D1(1) on a console server ended lines with `CR CR LF CR` and `CR LF CR`). An unconfigured switch asks
  `Would you like to enter the basic configuration dialog (yes/no):`; the session answers `no` on both transports (the
  wording of the question was never seen on a switch). Save is `copy running-config startup-config`, judged by error
  text only; a `#` behind an opening bracket on its line (the progress bar of the save) is not read as a prompt. A configuration line is rejected by the percent-sign rejections of the
  family and by a reply line that starts with `Error:` (the recorded switch answers an interface it does not have with
  `Error: Invalid range: ...`); the output of a command is not judged. A rejection of another wording
  (`Syntax error while parsing`) is not recognized.
- **Arista EOS.** Setup turns paging off (`terminal length 0`) and then sets the width (`terminal width 511`), each
  an ordinary step: the echo is checked and the prompt ends the reply, and no message of the device is waited for. A
  prompt is a configuration prompt only when its parenthesis opens with `config` (`(config)#`, `(config-if-Et1)#`, `(config-s-name)#`), so a session left
  pending (`host(s1)#`) is a privileged prompt. **A configuration session is never committed for you:** pass
  `ConfigOptions.ConfigModeCommand = "configure session <name>"` to enter one; the default exit `end` leaves it
  pending and its lines out of the running configuration, and the send still returns normally. Put a `commit` line (or
  `commit timer hh:mm:ss`) last to apply the session, or `abort` to discard it. EOS has no commit model in the
  engine's sense: the platform is `Immediate` and `CommitAfter` is refused. Entering the mode is read to the
  configuration prompt, so a refusal (the privileged mode is not reached) ends in a read timeout, not a mode failure.
  Save is `copy running-config startup-config`.
- **IOS XR (`cisco_xr`).** No enable mode (the session is always privileged), no save and no startup configuration to
  read (a commit makes the configuration permanent). The prompt names the node (`RP/0/RP0/CPU0:router#`) and the base
  prompt is used whole (recorded on IOS XR 25.3.1); `router(admin)#` is an exec prompt, `router(admin-config)#` a configuration prompt.
  The candidate belongs to the session: leaving the mode with uncommitted lines makes the device ask
  `Uncommitted changes found, commit them before exiting(yes/no/cancel)? [cancel]:`, and the engine answers `no`,
  which **discards** them. A send without `CommitAfter` therefore stays in the mode, and a rejected line of a send
  that commits leaves it (which drops the earlier lines, `RejectModel.DiscardsAll`). The commit may ask three
  questions: a large configuration (`Confirm?`, answered `y`), other sessions having committed in the meantime
  (answered `n`, which declines the commit and ends as a `DeviceConfigException`), and for `commit replace` the
  replacement of the running configuration (`yes`). A commit succeeds only when the reply is empty, is the line with
  the device time (`Mon Jan  1 00:00:00.000 UTC`), or is that line followed by `% Confirming commit for trial session.`
  (the commit that confirms a running trial commit); any other text is a failed commit, as is a reply with `Failed to`,
  a `% Invalid input` line or an `ERROR` line. A commit with nothing to commit and the reply of a release that prints
  a syslog line after a commit read as failures until a capture shows otherwise. The label and replace forms exist in
  the driver but are not reachable through the public API (below).
- **ASA.** Preparation is custom: a first prompt; an empty line, whose answering prompt proves that the command line
  answers and gives the base prompt (no show command is sent before privilege; no prompt to it is a
  `DevicePromptNotFoundException`); then the privileged mode (`enable` with the secret when the session has one,
  otherwise the `login` exchange with user name and password, at most four reads). Only then, because the firewall
  rejects both commands at the unprivileged prompt, is the terminal width set from configuration mode (best effort: a
  firewall that refuses the mode keeps its width) and paging turned off with `terminal pager 0` in privileged mode. An
  ASA that asks about anonymous error reporting at its first `configure terminal` is not answered: the open ends in a
  read timeout, with nothing typed at the question. The `login` exchange types the user name once and the password
  once. A question that comes back after its answer, or a prompt that is not privileged, is a
  `DeviceAuthenticationException` marked as a device refusal; a question drawn again at once (within the 200 ms quiet
  window) gets no second answer and is not a failure. Each read of the exchange waits 30 seconds. A wrong secret is a
  `DeviceModeException` with `Kind = Enable`, and so is a firewall with no enable password set, which is left without
  an answer ([section 7.2](#72-enable-secrets)). With security contexts the prompt carries the context
  (`firewall/context#`); the base prompt is the prompt without the configuration mode at its end (`(config...)`), and
  `changeto` re-detects the prompt. A rejected line prints `ERROR: ...` at the start of a line. Line ends include
  `\r\n\r`. Save is `write mem` in the privileged mode. The pager and the width are steps without a quiet window; on a
  device that answers at once the preparation pays 10 windows (2.0 s). The platform does not take the mode from the
  prompt that ends the reply to a mode command (`TrustsReplyPrompt` is off), so entering and leaving configuration
  mode read the prompt back.
- **Junos.** No enable mode and no save (a commit makes the configuration permanent). A login can land in a shell:
  preparation presses Enter, looks at the prompt that answers and leaves a shell of `root@...` or a bare `%` with
  `cli`; a shell of another user is not left and preparation times out, with no setting written to it. Setup is `set cli screen-length 0`, `set cli complete-on-space off`,
  `set cli screen-width 511`. Context lines (`[edit]`, `{master:0}`) belong to the prompt. The candidate is **shared**
  (plain `configure`, not private or exclusive): leaving the mode with uncommitted changes answers
  `Exit with uncommitted changes?` with `yes`, leaving them pending and inactive until *any* later commit, by any
  administrator, activates them. A committing send discards its own lines after a rejected line, a line the write gate refuses or a refused commit, where the automatic rollback applies, also when the request has rollback commands; after any other failure they stay pending ([section 8.5](08-commit-model-safety.md#85-automatic-rollback-on-junos-and-pan-os)). A commit is a success only on `commit complete` (a trial commit:
  `commit confirmed will be automatically rolled back in`; a check: `configuration check succeeds`); a failed commit
  prints a report no pattern lists, and the missing marker fails it. A trial commit takes whole minutes (a delay is
  rounded up). With `ConfigOptions.DiscardCandidateOnError` the candidate is read with `show | compare` (an empty
  reply is clean; anything else, an error included, is not) and discarded with `rollback 0`, confirmed by reading it
  again: **both commands are unverified against a device**.
- **PAN-OS.** No enable mode and no save. Setup turns scripting mode on (`set cli scripting-mode on`), then
  `set cli pager off` and, last, `set cli terminal width 500`. The session is open once the prompt is back: no
  operational command asks whether the firewall is ready. A firewall that is still starting can accept the login and
  then print `Cannot connect to management server` or `Forced session timeout from management server` in place of its
  prompt and close the session; the open then fails with a retriable `DeviceConnectionException`. With scripting mode on
  the device prints each prompt once, so only the prompt at the end of an output is taken off, together with an
  `[edit]` line above it. The candidate is
  shared (as on Junos; `DiscardCandidateOnError` reads it with `run show config diff` and discards with
  `revert config`, **both unverified against a device**). The commit is a job: the device prints progress, then the
  result, then the prompt; the engine reads to the prompt within the commit timeout and requires
  `configuration committed successfully` (any letter case), then leaves the mode as part of the commit. There is no
  job polling beyond that marker; a wait that runs out is an unknown outcome
  ([section 8.3](08-commit-model-safety.md#83-commitoutcomeunknown)). The comment is a `description`. The forced and
  partial forms of the driver (not public, see below) write `commit`, the description, `force`, `partial`,
  `vsys <name>`, `no-vsys`, `device-and-network excluded` and `policy-and-objects excluded`, each only when asked for;
  a partial commit that names none of the last four is refused. **No device has confirmed this line.**
- **Fortinet.** No enable mode, no configuration mode, no commit, no save: a configuration send writes its lines as
  ordinary commands and a `config`/`edit` block applies when it ends (`end`, `next`). Preparation accepts the
  post-login banner (only a text that ends with the line `(Press 'a' to accept):` is answered, with `a`), asks whether
  virtual domains are enabled
  (`get system status | grep Virtual`) and which release of FortiOS runs (`get system status | grep Version`: 6, 7
  and 8 open; any other release, or one that cannot be read as `v<major>.<minor>`, is a `DeviceUnsupportedException`
  before anything is changed), reads the console output mode (`show full-configuration system console`; Fortinet
  documents the setting from 6.0, and 7.2, 7.6 and 8.0 are recorded as printing its row) and, unless it is `standard`
  already, switches it to `standard`
  (no paging) with `config system console`; with virtual domains the console settings are read and changed inside
  `config global`. Disabling paging needs a role that may change the console settings: a line of the change that the
  device rejects, or a change of scope that it does not confirm, is a `DeviceModeException`. The driver does not read
  the mode back. **Questions:** the device can stop and wait for the password of the administrator who is logged in
  (`Please enter current administrator password: `, after `set password`, `end` or `delete` on an administrator) or
  for an answer to a line that ends in `(y/n)`. The session answers neither: it writes the interrupt sequence of the
  terminal and fails the command or the configuration line
  ([section 4.2](04a-client-and-sessions.md#42-command-options-and-results)). What the interrupt does at these
  questions is not verified. **Open blocks:** FortiOS keeps what a block collected until it ends; the driver sends `abort`
  until the prompt shows no block (at most four aborts, then one more look): after a rejected line when the send
  leaves its mode, before the next send after a failure that left a block open, and before the cleanup restores the
  console output mode. The block that held the rejected line is not applied; blocks that already ended stay applied.
  `DeviceConfigException.RetainedLineCount` is the number of lines before the outermost block open at the rejected
  line, and `null` when that cannot be established ([section 4.2](04a-client-and-sessions.md#42-command-options-and-results)). A block that
  cannot be left leaves the shell state unknown; the next send with lines is then refused with a `DeviceModeException`
  **before anything is written**. The console output mode outlives the session, so a session that switched it from
  `more` to `standard` restores it on close even when the shell state is unknown
  (`DeviceDriver.CleanupRestoresDeviceSettings`), bounded by `SessionCloseTimeout`. All of this is checked only
  against a scripted device. Only the running configuration exists (`show full-configuration`).
  **Port commands:** with virtual domains, `get system interface physical <port>` and
  `diagnose hardware deviceinfo nic <port>` are rejected at the top level and answered inside `config global`
  (recorded on FortiOS 8.0.3), so the driver types each of them there and leaves with `end`, unless the session is in
  a block already. Neither was typed on a unit without virtual domains; there they are sent as they are.
- 🧪 **Huawei VRP (`huawei`, `huawei_vrp`), experimental.** No enable mode. The prompt is `<name>` in the user view
  and `[name]` in the system view (sub-views add a word; a firewall pair prefixes `HRP_M` or `HRP_S`); the system view
  and its sub-views are one configuration mode, entered with `system-view` and left with `return`. Paging is turned
  off with `screen-length 0 temporary` (this login only); the logout is `quit`. No question a device may ask at a login
  is answered: over SSH nothing is written before the device shows its first prompt, so a question on the screen fails
  the open and receives no input; answer it on the device first. Save is `save`;
  the question (any question whose line ends in the choice `[Y/N]` or `(y/n)`, either letter case, with at most a
  default such as `[n]` and a colon behind it, as in `Continue? [Y/N]:` or `Are you sure to continue?[Y/N]`) is
  answered `y`, and a device that does not ask is not answered. A rejected line prints a caret and an `Error:` line (`Warning:` and `Info:` lines are notices).
  Over Telnet `huawei` logs in with the user name and the password (each with the Enter key); the login ends at the
  prompt of the device (`<name>` or `[name]` on a line of its own) at the end of the text. A save is waited for up to
  5 minutes and is judged by its error pattern alone (virtual VRPv8 devices print
  `Info: Save the configuration successfully.`).
- 🧪 **Huawei VRPv8 (`huawei_vrpv8`), experimental.** VRP with a candidate: lines typed in the system view are held until `commit`; the
  prompt shows `[~name]` (clean) or `[*name]` (uncommitted lines). The platform treats the candidate as private to the
  session (conservative reading, **not verified against a device**): a send without `CommitAfter` stays in the system
  view, a rejected line drops all lines when the view is left. `commit` leaves the system view as part of the commit,
  and the prompt of the user view is the success marker; a failure is a line of the reply that starts with `Error:`
  (after optional blanks), or the question below. A comment is written as `commit description "<comment>"`. Leaving the
  view with uncommitted lines asks whether to commit them first (`[Y(yes)/N(no)/C(cancel)]`), and the driver answers
  `N`, so they are dropped; the same question behind a commit line says that the lines were not committed, and the
  commit fails. SSH only: the platform accepts a transport-authenticated login alone, and as on `huawei` no login
  question is answered and a save is waited for up to 5 minutes.
- **VyOS.** No enable mode. Operational prompt `user@host:~$`, configuration prompt `user@host#` below a `[edit]`
  line. The candidate belongs to the session; leaving the mode with uncommitted lines is refused with
  `Cannot exit: configuration modified` and the engine answers `exit discard`. A send without `CommitAfter` stays in
  the mode. Escape sequences are stripped, because a current rolling release wraps its replies in bracketed-paste
  sequences. Verified live on VyOS 2026.03:
  - **Rejected lines.** A `set` VyOS rejects prints `Configuration path: [x] is not valid` and `Set failed`. A `set`
    that is only wrong in context (an interface that does not exist, a BGP neighbor without `system-as`) is accepted
    silently and rejected by the commit (`Commit failed` or `Failed to generate committed config`). The warnings of a
    successful commit (`WARNING: ...`) and `Nothing to delete` are not rejections. An operational command that the
    shell does not know (`run show ...` with a misspelled word) prints `Invalid command: ...` and rejects the line;
    the reply of `SendCommandAsync` is not judged by any pattern, on VyOS as elsewhere
    ([section 4.2](04a-client-and-sessions.md#42-command-options-and-results)). A commit refused because
    another commit holds the configuration prints
    `Configuration system temporarily locked due to another commit in progress`, which fails the commit even beside a
    warning (the text comes from a public forum post, not from our own capture).
  - **A commit** that worked prints nothing, `WARNING:` lines, or `No configuration changes to commit` when nothing is
    staged (a second identical send is a commit like any other); all three are successes. The prompt of a commit can
    arrive after more than two seconds in a later chunk, so the reply is read to the prompt and an Enter is written
    first. The comment is double-quoted and the CLI runs in a shell, so `"`, `\`, `$`, the backtick, `!` and control
    characters are refused.
  - **`save` is silent on success.** The prompt returns at once and `/config/config.boot` changes; an empty reply or
    one ending in a `Done` line is a success, anything else a `DeviceConfigException`. An Enter is written before
    `save`, so a leftover prompt is not read as its reply. The warning `exit` prints about unsaved changes is no
    evidence either way.
  - **The prompt is repainted after the echo** of a line, up to a few hundred milliseconds later; setup ends the paging
    step at the text of its command, not at a prompt, and then waits for a quiet channel (300 ms), and the reply to `exit` is read to the operational prompt or to the
    refusal (a reply that never ends there is left to the mode check, bounded by 2 s).
  - **A commit running when the session drops** is aborted if it is inside a pre-commit hook and lands if it is inside
    a post-commit hook, so "the commit may still complete on the device" holds only once the change has been applied.
- **Nokia SR Linux (`nokia_srl`).** No enable mode and no paging (`terminal length 0` is a parse error and the output
  is not paged). The prompt has two lines: a context line (`--{ + running }--[  ]--`,
  `--{ * candidate private nettiller-1a2b3c4d5e6f }--[  ]--`; `*` marks uncommitted lines in the candidate, `+` a
  running configuration not saved to the startup configuration, and a device without a startup configuration shows
  `[FACTORY]` in front of them) and `A:admin@host#`. The login phase redraws the prompt with
  cursor movements, so escape sequences are stripped; setup turns off complete-on-space and switches to the plain CLI
  engine (`environment cli-engine type basic`). Use absolute paths in generated commands (`set / ...`,
  `show /version`): from another context a relative path fails with `Parsing error`. The logout is `quit`.
  Configuration mode is a private candidate that belongs to the session
  (`enter candidate private name nettiller-<id>`, left with `enter running`). The unnamed candidate of
  `enter candidate private` is one per account, shared by all of its sessions (verified live), so it is never used:
  lines that another session or another client of the same account stages are not committed, discarded or taken over.
  **The device keeps a candidate with uncommitted lines after its SSH session ended**, so the engine discards
  (`discard stay`) when it enters the mode from outside it, when it leaves it, and after a rejected commit, reading
  the `*` flag of the context line; entering never discards while the session is already in the candidate, so a commit
  that follows staged lines in the same call commits them. If a discard cannot be confirmed the session throws
  `DeviceModeException` before any line is written. A candidate without uncommitted lines is removed by the device
  when its session ends. A connection that is dropped (not closed) while lines are staged leaves its candidate, and
  the device keeps a limited number of candidates (`system configuration max-candidates`, 10 by default): when a
  session cannot enter its own, the driver reads the candidates and the configuration sessions, clears every
  `nettiller-` candidate that no session is on (`tools system configuration candidate <name> clear`) and tries once
  more. `commit stay` succeeds on
  `All changes have been committed.` or `Nothing to commit.`; a rejected commit (`Error in <path>:`,
  `Error: Commit failed`) is a `DeviceConfigException`. `save startup` requires `Saved current running configuration`.
  Only the running datastore can be read (`info from running /`). Every commit comment is refused (the syntax is not
  verified) with a `DeviceUnsupportedException`.
- **FRRouting (`frr`).** `vtysh` starts privileged (no enable mode). The prompt is `host# `, `host(config)# ` or
  `host(config-if)# ` with a trailing space, never abbreviated. Login prints noise before the first prompt (a banner
  with a `>`, a `% Can't open configuration file /etc/frr/vtysh.conf ...` line and the version greeting), so the
  prompt terminator is `#` only and preparation waits for the first `#`. `terminal length 0` is accepted; there is no
  `terminal width` (it prints `% Unknown command`), so none is sent. Verified live on FRR 10.7.1: the rejection texts
  `% Unknown command`, `% Command incomplete`, `% Ambiguous command` and `% Can't find interface` (printed by
  `show interface <missing>`, not by `interface <missing>`), while `% Configuration applied with notes:` /
  `No changes found to be committed!`, printed on every entry of an existing interface, is a note, not a rejection.
  A change a daemon does not take is a rejection too: `% Configuration failed.`, a line starting `% Refusing `, a line
  `<daemon> is not running` and a line starting `Please specify `. There is no commit model and no startup
  configuration: `write memory` writes one file per running daemon, and only the running configuration can be read.
  A daemon that cannot write its file prints a line starting `Can't ` (`Can't backup old configuration file ...`)
  between the `Configuration saved to` lines of the others, and the save fails. A router without a host name prompts
  `(null)# `, which is not read as configuration mode.
- **MikroTik RouterOS 7 (`mikrotik_routeros`).** SSH only: the one key is `mikrotik_routeros`, which has no alias, and
  its description accepts a transport-authenticated login alone. The wording below was captured from a real RouterOS
  7.23.8 (long-term) Cloud Hosted Router running in a container and is replayed by scripted devices. The driver also
  runs against such a router in the live tier (`MikroTikLiveTests`, a ContainerLab node of the image
  `evilfreelancer/docker-routeros@sha256:f8a8...`, one node and no data link,
  section 13.6 of `docs/dev/nettiller/integration-tiers.md`): the
  login with the sized login name, the version, the identity and the prompt that follows it, the export and its volatile
  header, `where` listings and the `R` and `X` flags of a bridge and of a VLAN that the rows create, the two shapes of a
  rejected command, the lines after a rejected line, a cancelled command, and the question of a missing argument. The
  workflow and Durable Task lab tiers (`MikroTikContainerLabTests`, `containerlab/labs.md` section 10.9, `docs/dev/containerlab/labs.md`)
  run the workflows and the orchestrations on the same node: the probe, the commands, a one-line push with its read-back and a rejected line, the
  export hash, and the Port/Down flow on a bridge, a disabled bridge, an EoIP tunnel that never runs and a VLAN that comes up when its bridge is enabled.
  What this entry says beyond those rows rests on the captures. RouterOS 6
  was not captured and is not claimed to work (the detection signature asks for a `7.` version).
  - **Prompt.** One line that carries the account and the identity in brackets: `[admin@CHR] > `. The identity may hold
    spaces (`[admin@my router] > `). In Safe Mode the terminator is `<SAFE> ` (`[admin@CHR] <SAFE> `), and the base
    prompt (the account and the identity) is the same in both modes. The device draws a cursor movement before each
    prompt (`ESC [ 9999 B`), so escape sequences are stripped. A login without the terminal options draws the prompt
    padded and redraws it, so every output line that begins with the prompt is removed. `/system identity set` changes the prompt at once, so
    it is read like a context switch (`PromptSpec.ContextSwitchPattern`): its reply ends at any prompt and the base
    prompt is found again, for a command and for a configuration line. Only the absolute form is recognized
    (`/system identity set`, also with slashes between the words); the same change made through an abbreviation or
    from inside a menu is not. The logout is `/quit`.
  - **The terminal is sized by the login name.** RouterOS ignores the size of the pseudo-terminal and pages a `print`
    by row (24) unless told otherwise. The options after a plus sign in the login name (`admin+ct512w1000h`: no
    colours, no terminal detection, 512 columns, 1000 rows) fix that, so the platform carries them as
    `TerminalSpec.LoginNameSuffix` (`+ct512w1000h`) and the session factory appends them to the account name of a
    connection that opens a shell. A name that already holds a plus sign is sent as it is (the caller chose the
    options), and a connection that opens no shell (a file transfer) is made with the name as configured. There is no
    setup step (no `terminal` command exists): the session reaches the prompt with Enter keys alone. A detection
    session is generic and logs in without the options.
  - **Enter.** The driver ends a line with a carriage return, which is what a terminal sends for the key. A 7.23.8
    router takes a carriage return or a line feed for Enter, and the pair for two of them. A router of 7.17 in a hosted
    lab image showed its first prompt and drew no new one after a line feed; with a line feed the session fails with
    `DevicePromptNotFoundException`. A detection session is generic and ends its lines with a line feed, so name the
    device type for such a router. A host can also give the router the Enter sequence it needs ([Enter sequence](03-options.md#enter-sequence)).
  - **No modes, no commit, no save.** There is no enable mode and no configuration mode: a line takes effect when
    Enter is pressed, and ending the session loses nothing. Commit model `None`: `CommitAfter` and `SaveAfter` are
    refused before anything is sent, by the client and by a session. A send that fails part-way leaves the lines before
    the rejected one on the device (`RetainedLineCount` is the number of lines before it), and the calls that move
    between modes send no command. Safe Mode (Ctrl-X) is not entered or left by the driver. Use absolute paths in
    generated commands (`/interface disable ether1`).
  - **The pager and the question of a missing argument.** At the default terminal a `print` stops after a screenful
    with `-- [Q quit|D dump|right]` and waits for a key; a command that lacks a required argument
    (`/ip address add address=1.2.3.4`) prints the name of the argument and a colon (`interface: `) and waits on that
    line, and the next line written is taken as the value. The session answers neither as a user would: it writes `q`
    after the pager prompt, or Ctrl-C after the question, reads back to the prompt and fails the command
    ([section 4.2](04a-client-and-sessions.md#42-command-options-and-results)). The detection probe and the port-state profile name
    `without-paging` on every `print` they send.
  - **Rejections.** RouterOS reports no code for a rejected command: the reply is a plain line of text with the prompt
    after it (and an exec channel reports exit status 0 for it as well). The driver supplies the pattern
    (`DefaultErrorPattern`), anchored at the start of a line: `bad command name`, `bad parameter`, `no such item`,
    `expected end of command`, `Script Error:` (the end of a command whose question was cancelled), `failure:`,
    `input does not match any value of`, `invalid value for argument` and `not enough permissions (9)` (a write the
    account has no right to; recorded on 7.26rc1); the match runs to the end of the line. The
    same texts reject a `/export` that read as an error. Words inside a line (a comment in an export) are not a
    rejection. The list is that of the captures and may be incomplete.
  - **Configuration.** `/export` is the running configuration; there is no startup configuration
    (`ConfigSource.Startup` fails with `DeviceUnsupportedException` before anything is sent). A log message that the
    router prints into the session while the export runs (`18:57:49 echo: system,error,critical ...`) is left out of
    the configuration; a line of an export never starts with a time, so none of them is. The header comment with
    the date of the export is a volatile line of the family `routeros`, supplied by `AddMikroTikDriver`
    ([section 5](05-configuration-utilities.md#5-configuration-utilities)).
  - **A fresh image.** A fresh image asks a licence question once, at its first interactive login
    (`Do you want to see the software license? [Y/n]:`), and, while its password is empty, a forced password change
    (`Change your password (Ctrl-C to skip)`) at every interactive login. Setting a password removes the password
    change only: with a password set, the first interactive login still stops at the licence question. The driver
    answers neither. An open that ends at the password change (`new password>`) fails at once with
    `DeviceAuthenticationException`, as for an expired password
    ([section 15.2](15-known-limitations.md#152-transport-sessions-and-leases)), and the licence question cannot be a startup question of the description: the Enter that every
    session writes when it opens reaches the question first and answers it with its default (yes), the router starts
    paging the licence text, and a later `n` goes to the pager (checked on a fresh 7.23.8 router). A fresh router has
    to be logged in to once, declining the licence, before NetTiller connects: a lab sets a password through an SSH exec
    request and then makes one interactive login that answers `n`, as the capturing session did for the sized captures. The lab of
    the live tier does exactly this (`RouterOsFirstLogin`, in `NetTiller.TestKit`, which the lab classes of the workflow and Durable Task projects
    use too) before NetTiller connects.
  - **Logins are throttled.** Measured on 7.23.8 in the live tier: the router accepts about twenty SSH logins from one
    address in a short time (the time to open a session climbing from about 1.6 s to about 3.3 s) and then refuses most
    of them like a wrong password, with nothing in its log, accepting about one in ten seconds until it has been idle for
    a while. A caller that opens many sessions in a row sees `DeviceAuthenticationException` for a correct password; the
    live tier retries it for up to 90 seconds. The cause is not known; a higher `max-sessions` of the SSH service and
    disabled connection tracking did not remove it.
  - **Port-down.** The profile reads one interface with `/interface print terse without-paging where name=<name>` and
    changes it with `/interface disable <name>` and `/interface enable <name>`; an interface name that does not exist
    prints nothing ([section 12.7](12b-commit-model-fleet-port-down-and-planners.md#127-port-down-diagnosis-and-remediation-portdown)).
- **Linux (`linux`).** SSH only: the description keeps the default accepted login, transport-authenticated, so Telnet
  is refused. The driver and its file-transfer command set come with `AddLinuxDriver`. See
  [section 7.3](#73-linux-sudo-and-runningconfigcommand).
- **Commit comments.** A comment is refused when it could inject a second command: every platform refuses control
  characters; the refused characters per platform are in the table of [section 8](08-commit-model-safety.md#8-commit-model-safety); Nokia SR
  Linux refuses every comment. The check is made before anything is sent: `DeviceUnsupportedException` through
  `ConfigOptions.CommitAfter` (so no line is staged in a shared candidate or silently discarded), `ArgumentException`
  through `DeviceSession.CommitAsync`. A comment on a platform without a commit model is ignored (`CommitAfter` itself
  is refused there).
- **Vendor commit options are not public.** IOS XR labels and `commit replace`, Junos `and-quit`, and the PAN-OS
  forced and partial commits are implemented in internal option records of the vendor packages (for Junos and PAN-OS
  `JuniperJunosCommitOptions` and `PaloAltoPanosCommitOptions`, with the Junos shell helpers beside them) and are not
  reachable through the public API. The vendor drivers reach the commit engine through the protected static helpers of
  `DeviceDriver` (`CommitWithAsync`, `PlanOf`, `ReadBudget`, `RequireComplete`, `RunDriverAsync`), which any driver of a
  package may use.
  What a caller can request is the `CommitRequest` surface: a comment, a timeout, a trial commit (`ConfirmDelay`, IOS
  XR in seconds and Junos in minutes, rounded up to whole units) and a check (`Check`, Junos only), through
  `DeviceSession.CommitAsync` inside `INetTillerClient.ExecuteAsync`, and `ConfigOptions.CommitAfter` with
  `CommitComment` and `CommitTimeout` through `SendConfigAsync`.
- **Session cost.** A session pays one quiet window for each write of its setup and one for the last read, because
  devices repaint the prompt right after the echo: `TimingSpec.SetupSettle` (200 ms) while it opens,
  `TimingSpec.ModeCheckSettle` (200 ms) in the mode flows and at close; a command pays none (`CommandSettle`, zero). A
  device that is silent after its prompt costs the whole window. An IOS-shaped setup (Enter, width, paging, Enter)
  costs 800 ms, pinned by `SetupQuietWindowTests`. `SetupWindowBudgetTests` pins the cost of every platform of the
  catalogue of scripted devices on the fake clock (open, first command, enter and leave the configuration mode, close),
  so a change that adds a window to a platform fails there. The budgets for opening a session, in milliseconds, are
  `generic` 0, `linux` and `mikrotik_routeros` 400 (the RouterOS figure is derived from the shape of its session, a one-line prompt and no setup step, and was not measured on a device), `frr` 600, `cisco_ios`, `cisco_nxos`, `arista_eos`, `cisco_xr`, `nokia_srl`, `huawei` and
  `huawei_vrpv8` 800, `vyos` 900, `paloalto_panos` 1000, `juniper_junos` 1200, `fortinet` 1600, `cisco_asa` 2000 (the
  longest preparation) and, over Telnet, `cisco_ios` 1200 and `generic` 0. The explicit performance test
  `SessionSetupLatencyTests` measures the same flows against the scripted devices on the real clock (network and device
  think time excluded); a normal run lists it as not run. The close costs no window when the session knows the base
  mode: the last read ended at the whole prompt of the platform, nothing was written, read or received since, no read of
  the session failed or ran out of time, less than one `ModeCheckSettle` passed, and the prompt shows the user or the
  privileged mode; the logout is then written at once. The close asks with an Enter and pays one window (about 200 ms)
  after idle time, after a failure, after raw access, after a command on `nokia_srl` (its mode is in a line above the
  prompt) and right after the open of `vyos`; the close of `fortinet` costs 600 ms (its own cleanup), that of `generic`
  none. Entering and leaving configuration mode costs two windows each (400 ms) on `cisco_ios`, `cisco_nxos`, `frr` and
  `huawei`, which take the mode from the prompt that ends the reply (`PromptSpec.TrustsReplyPrompt`, read with a
  mode-check window; a configuration set reads the prompt back with an Enter before its first line, at no window), and
  `arista_eos` leaves in two and enters in three; the other Cisco-style, Junos, PAN-OS, VyOS and Huawei platforms cost
  three windows each (600 ms), and `linux` 1.0 s to enter and 0.8 s to leave, where the privilege change finds the base
  prompt again. A close in configuration mode costs two windows on the five that trust the reply prompt with a one-line
  prompt (`cisco_ios`, `cisco_nxos`, `arista_eos`, `frr`, `huawei`). A live node adds its own connect and think time to
  these figures. A pool or a leased session ([section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities),
  [section 4.7](04e-sessions-leases-and-filters.md#47-connect-retry-and-the-session-pool)) amortizes these costs.

### 7.2 Enable secrets

Five platforms have an enable mode: `linux` (`sudo -s`), the IOS family, `cisco_nxos`, `arista_eos` and `cisco_asa`
(`enable`). A secret set on any other platform is ignored.

- **When the client enters it.** After the connection is open, for `SendCommandAsync`, `SendCommandsAsync`,
  `SendConfigAsync`, `GetConfigAsync`, `TransferFileAsync`, `ExecuteAsync` and `OpenAsync`
  (`DeviceOpenOptions.Enable`, default `true`), when the resolved credentials carry a non-empty secret and the driver
  supports an enable mode. It is not entered for `TestConnectionAsync` or `DetectDeviceTypeAsync`.
- **How.** The engine sends the enable command and reads up to the anchored secret pattern or the privileged prompt.
  It types the secret **once**, and only when the pattern matched; trailing white space of the secret is removed
  before it is typed (a login password is typed as configured). The mode is then checked from the prompt.
- **A wrong secret** raises `DeviceModeException` with `Kind = DeviceModeKind.Enable`: the device asked again, or the
  prompt is not privileged. It is deterministic and non-retriable (`FailureKind` `AuthenticationFailed`,
  `DeviceStateImpact.None`, `[NT:AuthFailed]` in the workflow steps): a retry cannot fix it and could lock the account.
  When the device asks again, the session first leaves the question with the interrupt sequence of the terminal
  (`TerminalSpec.InterruptSequence`, Ctrl-C by default), so that the next command is not typed into it. When no prompt
  comes back, the session writes nothing more: later operations on it fail with a `DeviceConnectionException`, and it is
  closed without a logout.
  This includes the ASA, where the privileged mode is reached during preparation, so a probe reports it
  (`DeviceProbeResult.ErrorKind` is `DeviceModeException`) and a command throws it. When the device neither asks again
  nor shows a prompt, the wait ends as a `DeviceReadTimeoutException`.
- **No enable password on the device.** An ASA without one answers `enable` with
  `The enable password is not set.  Please set it now.` and asks `Enter  Password:`. The secret would become the new
  password, so neither it nor the Enter key is typed (`EnableSpec.NoticePattern`): the session leaves the question as
  after a refused secret and raises `DeviceModeException` with `Kind = DeviceModeKind.Enable`, whose message says that
  no enable password is set. This holds at open and for a later request.
- **A missing secret** raises nothing at connect: the client does not try to enter enable mode, so a login that lands
  in user mode stays there and the commands that need privilege are rejected by the device (`GetConfigAsync` reports
  that as a `DeviceConfigException` that points at the enable secret instead of storing the rejection as a snapshot,
  [section 4.3](04a-client-and-sessions.md#43-configuration-snapshots)). A flow that needs the secret and meets its question anyway (a
  configuration send on `linux` runs `sudo -s`) throws a `DeviceAuthenticationException` ("the device asked for the
  enable secret, but none is configured") and types nothing: it leaves the question with the interrupt sequence, as
  after a refused secret. A configuration send that cannot reach the configuration
  mode from user mode fails with `DeviceModeException` and `Kind = DeviceModeKind.Config`, which maps to
  `[NT:ConfigRejected]`.

### 7.3 Linux, sudo and `RunningConfigCommand`

The `linux` driver (`AddLinuxDriver`, package `NetTiller.Drivers.Linux`) treats the shell as the CLI; "enable" and
"configuration mode" both mean root. With a `PrivilegedModeSecret` the client elevates with `sudo -s`, answering the password request
with the secret (the sudo password), so **every session that carries a secret runs as root**; without a secret it stays
the login user. A wrong sudo password, or a user that may not use sudo, fails with `DeviceModeException` (`Kind =
Enable`, not retriable), because sudo asks again or the prompt stays a user prompt. When sudo asks again, the session
leaves the question with Ctrl-C, so the secret is still typed once. A login as `root` never leaves its
shell: a configuration send neither enters nor leaves a mode, and the close only logs out. Otherwise the close leaves
the root shell (`exit`) and then logs out. A shell has no save and no commit model, and no error pattern: `SaveAfter`
and `CommitAfter` are refused before connecting, and a rejected command is detected only through
`ConfigOptions.ErrorPattern`: a configuration send with lines and no pattern is refused before anything is written, in a
dry run too (a send with no lines is not). Verified live on an OpenSSH container: the elevation works on every new connection (the
first sudo prints a lecture), and without a secret the session stays the login user.

Two ways out of the refusal. A pattern for a shell names what the shell prints for a refused line; the opt-out is an
explicit empty string, and the consequence is that a refused line then reads as accepted, so something else (a
verification command) has to tell. On the steps and the fleet push the opt-out is `NoDefaultErrorPattern`.

```csharp
// A pattern of your own: the shell's usual refusals.
ConfigOptions withPattern = new() { ErrorPattern = "Permission denied|No such file or directory|Is a directory|command not found" };

// The explicit opt-out: no rejection can be detected, so a refused line reads as accepted.
ConfigOptions noDetection = new() { ErrorPattern = "" };
```

A user prompt ends in `$` and a root prompt in `#`. A `#` that nothing but blanks precede counts only at the start of a
line, so the first-sudo lecture line `    #1) Respect the privacy of others.` cut mid-buffer is not mistaken for a root
prompt. The password request is a last line that mentions `password`, in any letter case, and ends in a colon, so neither
the lecture line "the password you type will not be visible" nor an earlier notice that ends in a colon makes the session
type the secret ahead of the request.

A Linux host has no configuration command by default: `GetConfigAsync` for either source fails with
`DeviceUnsupportedException` before connecting. Either pass `ConfigRetrievalOptions.Command` per call, or set one on the
driver with `UpdateLinuxDriver`. The command serves `ConfigSource.Running` only:

```csharp
services.AddNetTiller("NetTiller")
    .UseSshProtocol("NetTiller:Ssh")
    .ConfigureDrivers(static drivers => drivers
        .AddLinuxDriver()   // or AddLinuxDrivers() / AddDefaultDrivers()
        .UpdateLinuxDriver(static options => options.RunningConfigCommand = "cat /etc/ssh/sshd_config"));
```

`LinuxDriverOptions.RunningConfigCommand` is validated at assignment: a blank value, a line break or any control
character (a tab included) throws an `ArgumentException` whose message never quotes the value, before anything is
changed; surrounding white space is trimmed, and `null` (the default) means no command. The options of every call start
from their defaults, so a second `UpdateLinuxDriver` replaces what the first set, and a call on a drivers scope that
does not hold the Linux driver is a start-up problem: add the driver first. The command runs in the current shell, as
root when a secret is configured. A host that only calls `AddNetTillerSteps` still calls
`services.AddNetTiller(...).ConfigureDrivers(...)` separately; the customization applies to the one registry every domain
shares, the workflow steps included.

### 7.4 Experimental drivers

🧪 The assembly of the experimental package carries .NET's `[Experimental]` attribute, with a diagnostic id of its own:

| Package | Diagnostic id |
|---|---|
| `GoldBull.NetTiller.Drivers.Huawei` | `GBNP0001` |
| `GoldBull.NetTiller.Core`, the state-source seam only | `GBNP0002` |
| Parts of the endpoint protocols: in `GoldBull.NetTiller.Core`, the `Endpoint` properties of `DeviceEndpointLease`, `DeviceOperationScope` and `DeviceCapabilityContext`, `EndpointLeaseGroups`, `UpdateEndpointProtocol` with `EndpointProtocolOptions`, `RemoveEndpointProtocol`, and the UDP transport value; in `GoldBull.NetTiller.Testing`, the endpoint contract suite, the in-memory endpoint device and the replay of typed messages; the health checks of each protocol, the token bucket settings of protocols and the policy rules on typed operations | `GBNP0003` |
| Event streams of long-lived operations: in `GoldBull.NetTiller.Core`, `DeviceEventStream<TEvent>`, `DeviceStreamOptions`, `DeviceStreamOverflowPolicy` and `IDeviceOperationRunner.OpenStreamAsync`; in `GoldBull.NetTiller.Testing`, `ScriptedEventSource<TEvent>` | `GBNP0004` |
| `GoldBull.NetTiller.Core` and `GoldBull.NetTiller.Testing`: the neutral channel contract and the in-memory channel types | `GBNP0005` |

**What ends the status** of the Huawei drivers (`GBNP0001`): they stay experimental until they are tested and their
device output is captured in a lab built with CloudLabBox UNL and checked with the sample application. A later minor
release then ends the status.

**The runner does not open event streams yet.** In this version `OpenStreamAsync` (`GBNP0004`) throws
`NotSupportedException`, so no member of the runner returns a `DeviceEventStream<TEvent>`.

Code that uses a type of it, for example a driver verb or a template verb, gets the id as a compile **error**
until the project opts in. A `using` directive alone raises nothing. Opt in for a whole project:

```xml
<PropertyGroup>
	<!-- The Huawei drivers are experimental; this project accepts that. -->
	<NoWarn>$(NoWarn);GBNP0001</NoWarn>
</PropertyGroup>
```

or for one place in the code:

```csharp
#pragma warning disable GBNP0001 // The Huawei drivers are experimental.
drivers.AddHuaweiDrivers();
#pragma warning restore GBNP0001
```

To keep the reminder in the build without failing it, list the id in `WarningsNotAsErrors` instead: it is then
reported as a warning.

**The state-source seam of `GoldBull.NetTiller.Core` is experimental too.** The rest of the package is not. `IStateSource`,
`StateSourceRegistry`, `AddStateSource<TSource>()`, `RemoveStateSource<TSource>()` and `UpdateStateSourceOrder(...)`, the
contract scenarios of `GoldBull.NetTiller.Testing` for it (`StateSourceContractScenarios`, `IStateSourceContractHarness`)
and `FeatureSeams.STATE_SOURCE` carry `GBNP0002`. The seam has no state records yet, so it may change, or go, in a minor
release ([the state-source limitation](15-known-limitations.md#157-extension-seams-and-absent-features)). Opt in the same
way as above, with the id `GBNP0002`:

```csharp
#pragma warning disable GBNP0002 // The state-source seam is experimental.
services.AddNetTiller("NetTiller")
    .ConfigureState(static state => state.AddStateSource<MyStateSource>());
#pragma warning restore GBNP0002
```

**The umbrella package leaves it out.** `AddDefaultDrivers` and `AddDefaultTemplates` of
`GoldBull.NetTiller.Drivers` do not add the package: no `huawei`, `huawei_vrp` or `huawei_vrpv8` driver, detection
signature or template pack. The umbrella still references the package, so a host adds it next to the default ones, with
the verbs of the package, and opts in there:

```csharp
#pragma warning disable GBNP0001 // This host accepts the experimental platforms.
services.AddNetTiller("NetTiller")
    .ConfigureDrivers(static drivers => drivers
        .AddDefaultDrivers()
        .AddHuaweiDrivers())
    .UseTextExtractTemplates(static templates => templates
        .AddDefaultTemplates()
        .AddHuaweiTemplates());
#pragma warning restore GBNP0001
```

A pack added this way is an explicit claim of its platform, not a pack of a group, so two template engines that both
hold it stop the host from starting ([the template engine seam](02b-seams-and-a-host.md#the-seams)). A device type
given as text (`"huawei"`) raises no diagnostic; without the verb above it is refused as
unsupported.
