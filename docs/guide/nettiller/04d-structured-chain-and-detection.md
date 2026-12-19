# NetTiller — Parsing and detection: the structured chain, comparisons and device type detection

#### The structured chain and comparisons

**The structured chain.**

`StructuredOutputParserChain` asks the `IStructuredOutputParser`s of a credential domain in order of priority and
returns the first document. It is a singleton per domain, built when it is first resolved: the default domain resolves
`StructuredOutputParserChain`, a keyed domain `[FromKeyedServices("key")] StructuredOutputParserChain`. It holds the
parsers registered for the key and those registered without a key (a parser package is added once and serves every
domain), plus the adapter of the domain's `ICliOutputParser` (the keyed one, otherwise the unkeyed one). With no parser
at all it answers `NotFound`; it never needs a parser package.

| Priority constant | Value | For |
|---|---|---|
| `StructuredParserPriorities.COMMAND_PARSER` | 100 | A parser written for one command (nested documents with fixed keys). |
| `StructuredParserPriorities.TEMPLATE` | 200 | A parser that fits any command to a template (flat records from a catalogue). |
| `StructuredParserPriorities.CLI_ADAPTER` | 1000 | The adapter of the host's `ICliOutputParser`, added by the chain itself after the parsers written for the chain: its records are flat. An `Empty` outcome of the parser becomes an empty JSON array, which is a document, so the chain stops there. Each `ParsedRecord` becomes one JSON object in a JSON array: a scalar is a string and a list an array of strings, except that a scalar column with a typed value is a JSON number, a Boolean or a canonical string, and has no property when the typed value is absent (**Typed values**, above). |

The lowest value is asked first; equal priorities keep their registration order. The chain goes on to the next parser on
`NotFound` and on `Failed`, returns the first `Parsed` outcome, and never throws for a parser failure:

| Outcome | Reason | Fixed message |
|---|---|---|
| `Parsed` | `None` | none; `Node` holds the document |
| `NotFound` | `NoParser` | `No structured output parser is registered.` |
| `NotFound` | `NoMatch` | `No structured output parser covers the platform and command.` |
| `Failed` | `ParserFailed` | `A structured output parser could not process the output.` |
| `Failed` | `ParserThrew` | `A structured output parser failed with an error.` |
| `Failed` | `InputTooLarge` | `The output is larger than the structured output parsers accept.` |
| `Failed` | `TimedOut` | `The structured output parsers used more time than allowed.` |

A parser that throws or returns `null` counts as `ParserThrew`, one that returns `Failed` as `ParserFailed`, and in both
cases the next parser is asked; when no parser produced a document the answer is `Failed` with the reason of the first
failure, or `NotFound` / `NoMatch` when none covered the command. The outcome has no free-text member, so a parser
cannot put a line of the output into it. A caller's cancellation is not a failure: it surfaces as
`OperationCanceledException`.

`StructuredParseLimits` bounds a call and is read from the container when registered: `MaxInputLength` (default 16 Mi
characters, the default of `MaxBufferedOutputLength`; a longer output reaches no parser) and `Timeout` (default one
minute, shared by all parsers of the call; `Timeout.InfiniteTimeSpan` removes the bound). The time bound is cooperative:
the chain cancels the token it hands to the parsers and does not ask the next one, but it cannot interrupt a parser that
ignores the token. The adapter hands that token to the `ICliOutputParser`, and the TextExtract engine observes it while it
extracts, so the time bound reaches the engine.

**A custom parser plugs in** in one of two ways. `UseOutputParser<T>()` registers an `ICliOutputParser`; it replaces the
parser of the credential domain (a keyed builder registers it for its key only) and so changes what `ParseOutput` does.
`AddStructuredOutputParser<T>()` adds an `IStructuredOutputParser` to the chain and replaces nothing: it is registered
once, a keyed builder adds it to that domain only and the default builder to every domain. A parser type is in a chain
once: a verb that is called on the default builder and on a keyed one registers its parser both without a key and for
the key, and the chain of the keyed domain keeps the keyed registration and skips the other. An implementation must be
safe for concurrent calls, must not throw for a command it does not cover, and observes the cancellation token when it
works for long. `RemoveStructuredOutputParser<T>()` takes a parser out again, and
`UpdateStructuredParseLimits(limits => ...)` changes the bounds, which belong to the whole container. The structured
parser verbs record themselves in the feature log; `UseOutputParser<T>()` records nothing, so the catalog's
`output-parser` seam does not show the parser that a host selected.

```csharp
public sealed class RouteLineParser : IStructuredOutputParser
{
    public string Name => "route-lines";

    public int Priority => StructuredParserPriorities.COMMAND_PARSER;

    public StructuredParseOutcome TryParse(
        string platform, string command, string rawOutput, string? hostname = null, string? templateName = null,
        CancellationToken cancellationToken = default)
    {
        if (platform != "cisco_ios" || !command.StartsWith("show ip route summary", StringComparison.OrdinalIgnoreCase))
        {
            return StructuredParseOutcome.NotFound();
        }

        int lines = rawOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
        return StructuredParseOutcome.Parsed(new JsonObject { ["lines"] = lines });
    }
}

services.AddNetTiller("NetTiller").AddStructuredOutputParser<RouteLineParser>();

// A consumer resolves the chain of the default domain:
StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();
StructuredParseOutcome outcome = chain.TryParse("cisco_ios", "show ip route summary", output);
JsonNode? document = outcome.Status == StructuredParseStatus.Parsed ? outcome.Node : null;
```

**For parser pack authors: bands and order.** A pack that ships several parsers, or that shares a chain with another
pack, relies on two things: the band of its priorities and the order the chain gives equal ones.

| Priority | Who is asked | Meaning |
|---|---|---|
| below 0 | first | Not for a pack. Negative values are kept for a host that must be asked before every pack, and the contract suite refuses them. |
| 0 to 99 | before the conventional parsers | A parser that must win over every command parser. |
| 100 (`COMMAND_PARSER`) to 199 | command parsers | One command, nested documents with fixed keys. |
| 200 (`TEMPLATE`) to 999 | template parsers | Any command fitted to a template, flat records. |
| 1000 (`CLI_ADAPTER`) | the adapter of the host's `ICliOutputParser` | The slot of the adapter, which the chain adds itself. A pack parser below 1000 is always asked before the adapter, so the host's CLI parser never shadows a pack. A parser at 1000 or above ranks with the adapter, and the contract suite accepts it only when the harness says so (`RanksWithTheCliAdapter`): at 1000 it ties with the adapter and is still asked before it, and above 1000 it is asked after it, which makes the parser a last resort for what the host's CLI parser did not cover. |

The order of the chain follows four rules:

1. **Ascending priority.** The chain reads each `Priority` once, when it is built, and sorts stably. A priority that
   changes between reads has no defined effect, so make it a constant.
2. **Equal priorities keep the order of registration, across packages.** A package registers its parsers when its verb is
   called, so two packs of the same priority are asked in the order their verbs were called; calling them the other way
   round reverses them. A host has no list to reorder parsers (state sources have `UpdateStateSourceOrder`, parsers do not), so
   the order of those calls is the only lever for a tie.
3. **A keyed parser beats an unkeyed one of the same priority.** The chain of a keyed domain lists the parsers registered
   for its key first, then the unkeyed ones, then the CLI adapter, whatever the order they were registered in; priority
   still decides first, so a keyed parser of a higher value is asked after an unkeyed one of a lower value. A parser
   type that is registered both for the key and without one is asked once, in its keyed place. Add a pack on the
   default builder once to serve every domain, and on a keyed builder only to restrict it to that domain.
4. **Priority is not identity.** A parser that must be asked before or after a particular other pack cannot say so; give
   it a priority of its own inside the band (`COMMAND_PARSER + 10`) rather than the constant of the band, so that its place
   does not depend on which package was added first.

The contract suite (`StructuredOutputParserContractTests` in `NetTiller.TestKit`) holds a parser to the first and last
facts through the scenario `Priority_IsInADocumentedBandAndStable`: the priority is the same on every read and after a call,
is not negative, and is below `CLI_ADAPTER` unless the harness declares that the parser ranks with the adapter. It does
not ask for a unique value: equal priorities are legal.

**Comparing and fingerprinting parsed output (`StructuredDiff`, `StructuredSnapshot`).**

Two documents of the chain, or a document and a stored one, are compared with the types of the namespace
`GoldBull.NetTiller.Core.Structured` in `NetTiller.Core` (no package of their own). They are pure functions of their
arguments, the structural counterpart of `ConfigDiff`, which compares two configuration texts line by line
([section 5](05-configuration-utilities.md#5-configuration-utilities)).

```csharp
public static StructuredDiffResult Compare(JsonNode? oldDocument, JsonNode? newDocument, StructuredDiffOptions? options = null);
```

A `null` document is the JSON null. Objects compare by member name (ordinal, in any order); a member that holds the JSON
null is present, so it is never equal to an absent member. Strings compare ordinal. Numbers compare by exact value: the
literals `1`, `1.0` and `1e0` are equal and two integers beyond 2^53 are told apart. A value of another JSON type is a
change, so the string `"1500"` and the number `1500` differ, which is why the typed values above matter. Lists compare by
position, as unordered, or by key, as the options say.

Parsed records of a typed column (above) have no property in a row whose cell is empty or not valid for the type, so such
a property can appear and disappear from one read to the next, and the comparison reports it as added or removed: an
absent member is unequal to a present one, a JSON null included. In a list compared by key, a row that lacks a key
component is unkeyed and pairs by position.

- **Both forms from one result.** `StructuredDiffResult` has `AreEqual`, `IsTruncated`, `AddedCount`, `RemovedCount`,
  `ChangedCount` (the nodes below an added or removed node are not counted separately), the list `Changes` and the method
  `ToJsonPatch()`. A `StructuredChange` has `Kind` (`StructuredChangeKind.Added`, `Removed` or `Changed`), `OldPath` and
  `NewPath` (RFC 6901 JSON Pointers, each valid in its own document; `OldPath` is `null` for an added node and `NewPath`
  for a removed one, and the empty text is the document itself), `RowKey`, and `OldValue` and `NewValue` (clones that share
  no node with the documents; `null` for the missing side and also for the JSON null, so tell them apart with `Kind`). The
  changes come in the order of the new document, and inside each object or list what only the old document has comes
  last. `RowKey` is the key of the innermost keyed row that holds the node, written as `pointer=value` for each key
  component with strings quoted.
- **The patch.** `ToJsonPatch()` returns a new `JsonArray` of RFC 6902 `add`, `remove` and `replace` operations; every
  call returns new nodes. Its paths address the old document, with the exclusions of the options applied, after the
  operations before them were applied: the changes inside the elements of a list come first, at the indexes of the old
  list, then the removals from the highest index down, then the additions from the lowest index up, so every path stays
  valid while the patch is applied. It throws an `InvalidOperationException` for a truncated result. There is no `move`
  operation, which is the documented limit for a list compared by key or as unordered: when rows or elements that matched
  changed their relative order, the additions are appended with the `-` index and the patched list holds the new rows
  but not in the order of the new document, and a list that only changed its order gives an empty patch.
- **Redaction.** Values can hold secrets, and so can a row key, which is made of values. `ToString` of the result and of a
  change prints the kind, the pointers and the counts, never a value or a row key; render values deliberately, after
  redaction, when they have to be shown.

| `StructuredDiffOptions` | Default | Meaning |
|---|---|---|
| `ExcludeKeys` | none | Object member names (ordinal, case matters; the empty name is a name) that are left out wherever they occur, together with everything below them, in both documents, before the comparison starts. Typical use: counters and clocks that change on every read. |
| `ExcludePaths` | none | JSON Pointer globs of the object members that are left out. A token that is exactly `*` matches exactly one token, a token that is exactly `**` matches zero or more tokens, and every other token matches itself (ordinal; `~1` is a slash and `~0` a tilde). `/a/**` therefore also matches `/a`. Only object members can be left out: a glob that matches a list element or the document itself has no effect, because dropping an element would shift the pointers of the elements after it. Write `*` for the position in a list. A member really named `*` or `**` cannot be addressed by a glob. |
| `ListMode` | `Positional` | For a list without a `KeyPaths` entry, at any depth: `StructuredListMode.Positional` pairs the elements by position (a surplus element is added or removed); `Unordered` makes two lists equal when they hold the same elements the same number of times, and the leftovers are added or removed, never changed. |
| `KeyPaths` | none | A map from the pointer glob of a list to the row-relative pointers that make up the key of its rows, in order (the empty text as the glob for a list that is the document itself, the empty text as a key pointer for a list of scalars). The key of a row is the tuple of the scalars (string, number, `true`, `false`) at its key pointers, and the type is part of the key: `"1"` and `1` are two keys. A row is unkeyed when a component is missing, the JSON null, an object or a list; unkeyed rows pair by position with the unkeyed rows of the other side, rows that share a key pair in the order they occur, and nothing throws for an odd row. An entry applies to a list when its glob matches the pointer of the list in either document; when several apply, the one with the most literal tokens wins and equal specificity falls to the glob that sorts first (ordinal). A list that an entry selects is always compared by key, whatever `ListMode` says. |
| `MaxDepth` | 64 | The depth, counted in pointer tokens with the document at 0, from which an object or a list is compared as one unit: equal, or one `Changed` change at its own pointer. |
| `MaxChanges` | 10,000 | The most changes reported; beyond it the comparison stops and `IsTruncated` is `true`. It does not throw. |

An option that is out of range or malformed (a bound that is not positive, a list mode that is not defined, a `null`
entry, a glob that is not a pointer glob, a key entry without key pointers, a key pointer that is not a pointer) is an
`ArgumentException` that names `options`. So is a document that holds a number that is not a valid JSON number and that
the comparison has to read (not a number, infinite, or with an exponent of more than 64 digits unless both numbers are
written with the same literal). A subtree that is compared as a unit or
reported as added, removed or changed and is nested deeper than 1,000 levels is an `InvalidOperationException`, and a
document nested so deeply that the stack cannot hold the walk is an `InsufficientExecutionStackException`.

```csharp
JsonNode? before = JsonNode.Parse("""{"rows":[{"name":"Gi0/1","mtu":1500},{"name":"Gi0/2","mtu":1500}]}""");
JsonNode? after = JsonNode.Parse("""{"rows":[{"name":"Gi0/2","mtu":9000},{"name":"Gi0/1","mtu":1500}]}""");
StructuredDiffOptions options = new()
{
    KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["/rows"] = ["/name"] },
};

StructuredDiffResult diff = StructuredDiff.Compare(before, after, options);

// The rows are paired by name, so the new order does not matter. diff.AreEqual is false, and diff.Changes holds one change:
//   Kind Changed, OldPath "/rows/1/mtu", NewPath "/rows/0/mtu", RowKey /name="Gi0/2", OldValue 1500, NewValue 9000
string patch = diff.ToJsonPatch().ToJsonString();    // [{"op":"replace","path":"/rows/1/mtu","value":9000}]
```

`StructuredSnapshot` is the canonical, versioned and hashed form of a document, to store and compare later:

```csharp
StructuredSnapshot snapshot = StructuredSnapshot.Create(document, options);              // SHA-256 of the canonical form
StructuredSnapshot keyed = StructuredSnapshot.CreateKeyed(document, key, options);       // HMAC-SHA256; key: ReadOnlySpan<byte>
JsonNode? stored = snapshot.ToNode();                                                    // the canonical document, for StructuredDiff.Compare
bool same = ConfigHash.AreEqual(snapshot.Sha256, StructuredSnapshot.Create(current, options).Sha256);
```

- **What it holds.** `Version` (`StructuredSnapshot.CURRENT_VERSION`, 1; stored beside the hash and not part of it),
  `CanonicalJson`, `Sha256` (64 upper-case hexadecimal characters: the SHA-256 of the UTF-8 bytes of `CanonicalJson`, or
  its HMAC-SHA256 when `IsKeyedHash` is `true`) and `IsKeyedHash`. `Create` and `CreateKeyed` take the same
  `StructuredDiffOptions` as the comparison (`MaxDepth` and `MaxChanges` are ignored but still validated); two documents
  have equal snapshots exactly when their comparison under the same options is empty.
- **The canonical form (version 1).** Object members in ordinal order; no insignificant white space; numbers written from
  their value alone (`1`, `1.0` and `1e0` all become `1`, a negative zero becomes `0`, and a number never passes through a
  floating-point type, so a 64-bit counter keeps every digit); strings escaped by the default JSON encoder (every non-ASCII
  and HTML-sensitive character becomes an upper-case `\uXXXX` escape); the JSON null as `null`; the members that the options
  leave out are not written. Lists keep their order, are sorted by the text of their elements when the options make them
  unordered, or, when a key entry selects them, hold the keyed rows sorted by key (rows with the same key in document
  order) followed by the unkeyed rows in document order.
- **Limits, stated plainly.** The form is not RFC 8785 and cannot be reproduced by an external canonicalizer, only by this
  type. A string with an unpaired surrogate, which only a tree built in code can hold, is written as U+FFFD, so the
  snapshot cannot tell it from that character; the statement about equal snapshots holds for valid UTF-16. The options are
  not stored, so compare only snapshots that have the same `Version`, the same kind of hash (and the same key) and were
  made with the same options. Nesting deeper than 1,000 levels is an `InvalidOperationException`.
- **Secrets.** `CanonicalJson` holds the values of the document, so store it with the care the document needs, or keep the
  hash alone; `ToString` never prints it. A plain hash of a document that holds secrets is an oracle that anyone who sees
  the hash can use to test a guess offline, so use `CreateKeyed` for such a document, as for the configuration hash
  ([section 4.3](04a-client-and-sessions.md#43-configuration-snapshots)): the key is at least `ConfigHash.MINIMUM_KEY_LENGTH` (16) bytes, is only
  read and may be cleared by the caller afterwards, and a shorter key is an `ArgumentException` whose fixed message never
  carries the key.

### 4.5 Device type detection

`INetTillerClient.DetectDeviceTypeAsync(target, options?, ct)` asks a device which platform it is, so that the answer can
be used as `DeviceTarget.DeviceType`. It sends read-only commands only, is bounded in time and output, and returns a
ranked list of candidates. It can name only a platform that is registered, and `AddNetTiller` alone registers `generic`,
which cannot be detected: add the drivers of the vendors you expect first ([vendor packages](07a-driver-catalogue.md#vendor-packages)).

```csharp
services.AddNetTiller("NetTiller")
    .UseSshProtocol("NetTiller:Ssh")
    .ConfigureDrivers(static drivers => drivers.AddDefaultDrivers());   // or the drivers of single vendors

DeviceTypeDetectionResult result = await client.DetectDeviceTypeAsync(
    new DeviceTarget("192.0.2.10"), new DeviceTypeDetectionOptions { TotalTimeout = TimeSpan.FromSeconds(30) }, ct);

if (result.BestMatch is { } deviceType && !result.IsTie)
{
    // deviceType (for example "juniper_junos") is a registered key: use it as DeviceTarget.DeviceType
}
```

**How it works.** A signature is data of the platform: `PlatformDescriptor.Detection` lists `DetectionSignature`s, each
with a source (`DetectionSource.Command`, the default, or `LoginText`), a command (none for login text), a .NET regular
expression (case-insensitive by default) and a priority from 1 to 99 (50 by default). The platform a signature names is
always a registered one: a platform added through `ConfigureDrivers` brings its signatures
([section 14](14-adding-a-platform.md#14-adding-a-driver)) and a removed driver takes them with it. `AddDetectionSignature(platform, signature)`
on the drivers scope gives a registered platform a further signature, and `RemoveDetectionSignature` takes such a one
back. The detector builds its plan from the registry once, on first use.

1. The client opens a **generic** session with no assumed prompt: the device type of the session is `generic`, which
   accepts both login styles, so the probe runs over whatever session protocol the credential domain selected (SSH,
   Telnet or another). A domain that selected none is refused for lack of support. The session does not look for a first
   prompt, and the enable mode is not entered.
2. It reads what the device printed at login, until the device is quiet and the text ends like a prompt, and scores the
   `LoginText` signatures. The whole wait is at most five seconds and at most `ProbeTimeout`, so a CLI that starts after a
   pause is still heard. A device that names itself in its banner needs no command.
3. When a hint is given and is a registered platform other than `generic`, the session setup of that platform (paging,
   width) is sent first, so that its replies are complete. Nothing is sent for a device without a hint: a setup command
   of one platform means something else on another. Hint the platform you suspect when the device pages its output.
4. The commands of the signatures are sent one at a time, each distinct command once. `show version`, which most
   command line interfaces answer, goes first when a signature uses it; the others follow by the highest priority among
   their signatures, commands of equal priority in ordinal order of their text. The commands of the hinted platform go
   before all others. With all vendor drivers added the order without a hint is `show version`,
   `/system resource print without-paging`, `display version`, `get system status`, `show system info`, `uname -a`. The order in which drivers
   were added changes neither the plan nor the result. The reply of a command is judged against **all** signatures that
   use it. A reply that reads as an error (`Invalid input`, `Unknown command`, `command not found`, `syntax error`,
   `% Error` and similar) is not judged. A banner signature is also looked for in everything that is read later, because
   a device can print its banner late.
5. A reply is what follows the echo of its command, so late output of an earlier command and a repaint of it are not
   taken for it. A device that echoes nothing is judged by what it prints after the line was written, as long as the
   login and every earlier reply ended at a prompt and before the read ran out of time; otherwise the text cannot be
   attributed and is not judged. An echoed reply is complete when it holds a match or ends at a prompt. Any other is read
   on until the device has been silent for three seconds more, within `ProbeTimeout`, so blank lines and a pause inside
   the output are bridged, and a reply without an echo is judged only then: a notice that precedes a late echo is not
   taken for the reply.
6. The run stops once a platform has reached `EarlyStopAccuracy` (checked after the login text and after each line that
   is sent; a banner that reaches it means that neither the setup nor any command is sent), or when `TotalTimeout` is used
   up.

**The hint.** `DeviceTarget.DeviceType` is only a hint: it decides which probes go first and which setup runs before
them, and the device is still judged against every platform. `AddNetTiller` clients fall back to
`NetTillerOptions.DeviceType` when the target names none. A device type that is not registered is ignored, and so is
`generic`; detection does not fail for a device type it is not asked to trust.

| `DeviceTypeDetectionOptions` | Default | Meaning |
|---|---|---|
| `QuietPeriod` | 500 ms | What a probe has read is judged when the device has been quiet this long. `null` also means 500 ms; negative is refused. |
| `ProbeTimeout` | 10 s | The most time one reply is waited for; what was read by then is judged and the run goes on. `null` or zero means 10 s. |
| `TotalTimeout` | 60 s | The whole run (positive). Probes not yet sent are skipped and the result holds what matched so far. |
| `MaxProbeOutputLength` | 65,536 | The most characters of one reply (at least 1024); a longer reply is cut and judged as far as it goes. |
| `EarlyStopAccuracy` | 90 | From 1 to 99. The run stops once a platform has this accuracy. All signatures that share the reply of a command are still judged first. |

**The result.** `DeviceTypeDetectionResult(Candidates, BestMatch, BestAccuracy)`:

- `Candidates` is the list of `DeviceTypeMatch(DeviceType, Accuracy)` that matched, best first; equal accuracies are
  ordered by device type (ordinal), never by the order of registration. `BestMatch` and `BestAccuracy` are those of the
  first entry, `null` and `0` when nothing matched.
- The accuracy of a platform is the highest priority among its signatures that matched (1 to 99; 90 or more ends the search by default).
- `IsTie` is `true` when the first two candidates have the same accuracy; then `BestMatch` is only the first of them. A
  caller that needs one answer asks for a confirmation (a second command) or takes the device type from its inventory.
- The names are the canonical names of the platforms of the registry, so each is a key you can connect with: an IOS XE
  device is `cisco_ios`, never `cisco_xe`, and a Junos device is `juniper_junos`, never `juniper`. With both Huawei
  drivers added, a VRP v8 device matches both signatures and ranks `huawei_vrpv8` (90) above `huawei` (75), without a
  tie.

**Bounds and failures.** Every read is bounded in time and characters, and so is the run; a probe that runs out of
either is judged as far as it got. A device that stays silent, answers with errors or matches nothing gives an empty
result; detection does not throw for it. A failure to connect, to authenticate or to verify the host key throws the
exceptions of every other operation, and a cancellation surfaces as `OperationCanceledException`. No message holds
device text.

**Detectable platforms.** The signatures are part of the platform descriptions of the vendor packages
(`GoldBull.NetTiller.Drivers.<Package>`), so a row applies only while the driver of its platform is registered.
`AddDefaultDrivers` registers 13 of the 15 platforms of the table, all but the experimental `huawei` and
`huawei_vrpv8`, whose signatures come with their own verbs ([section 7.4](07b-platform-notes-and-experimental-drivers.md#74-experimental-drivers));
`AddNetTiller` alone registers none of them.

| Platform (result name) | Package | Source and command | Signature (letter case never matters; `^` is the start of a line) | Priority |
|---|---|---|---|---|
| `arista_eos` | `Arista` | `show version` | The word `Arista` or the word `vEOS` anywhere in the reply, as a whole word (not continued by a letter, digit or underscore on either side) | 90 |
| `cisco_asa` | `Cisco` | `show version` | The text `Cisco Adaptive Security Appliance`, or `Cisco ASA` as whole words (the name of the virtual appliance continues the word, so its banner does not match) | 90 |
| `cisco_ios` | `Cisco` | `show version` | One of the three software banners of the family: `Cisco Internetwork Operating System Software`, `Cisco IOS Software` or `Cisco IOS XE Software` (the IOS XR banner is not one of them) | 90 |
| `cisco_nxos` | `Cisco` | `show version` | The text `Cisco Nexus Operating System`, or the whole word `NX-OS` | 90 |
| `cisco_xr` | `Cisco` | `show version` | The text `Cisco IOS XR` | 90 |
| `fortinet` | `Fortinet` | `get system status` | The text `FortiGate` or `FortiOS` (the names of the other Fortinet products do not match) | 90 |
| `frr` | `Frr` | login text | `Hello, this is FRRouting` | 90 |
| `frr` | `Frr` | `show version` | `^FRRouting\s+\d` | 90 |
| `huawei` | `Huawei` | `display version` | The text `Huawei Versatile Routing Platform Software` or `VRP (R) software`, which every VRP release prints | 75 |
| `huawei_vrpv8` | `Huawei` | `display version` | The banner `VRP (R) software, Version 8`, where the 8 is not followed by another digit (`8.150` matches, `80` is another release) | 90 |
| `juniper_junos` | `Juniper` | `show version` | Any of: a line that starts with `Junos:` (nothing before it, not even a blank); the package text `JUNOS OS Kernel` or `JUNOS Software Release`; a line on which the word `JUNOS` is followed, after some text, by the word `Software` (the two words next to each other do not match) | 90 |
| `linux` | `Linux` | `uname -a` | the kernel line: it starts with `Linux` (no blank before it), then a host name and a release that begins with a digit | 75 |
| `mikrotik_routeros` | `MikroTik` | `/system resource print without-paging` | A line `version:` whose value starts with `7.` (RouterOS 7), followed within at most 40 lines by a line `platform:` with the whole word `MikroTik`; each field may follow blanks. Neither line alone is evidence (a Linux kernel line and the version line alone do not match), and a version of another series does not match because the pattern asks for `7.` | 90 |
| `nokia_srl` | `Nokia` | login text | `Welcome to the Nokia SR Linux CLI` | 90 |
| `nokia_srl` | `Nokia` | `show version` | `^OS\s*:\s*SR Linux` | 90 |
| `paloalto_panos` | `PaloAlto` | `show system info` | The `model:` row, separated by at least one blank or tab from a model name that starts with `PA` | 90 |
| `vyos` | `Vyos` | login text | The greeting `Welcome to VyOS!` | 90 |
| `vyos` | `Vyos` | `show version` | A line that starts with `Version:`, then at least one blank or tab and the whole word `VyOS` | 90 |

`generic` has no signature and cannot be detected. A platform whose driver is not added gives no candidate: without
the VyOS driver, for example, a VyOS shell that answers `uname -a` is reported as `linux` when the Linux driver is
added.

`linux` and `huawei` score 75 and the other signatures 90: a VyOS shell also answers `uname -a`, and a VRP v8 device
also prints the banner of every VRP release. A run stops at the first 90 by default, so a VyOS router is normally reported as
`vyos` alone: its greeting at login ends the run before any command, and without a greeting `show version` is sent
before `uname -a`. Both candidates, `vyos` (90) above `linux` (75), appear only when both drivers are added, the router
printed no greeting and the run is hinted with `linux`, so that `uname -a` goes first. The patterns are written so that
neither the echo of the command nor the prompt can match.

**The default method and the DI client.** `DetectDeviceTypeAsync` is a **default interface method** of
`INetTillerClient`, so an implementer compiles without a source change, but the default does not detect: it returns a task
that fails with a `NotSupportedException` ("This client does not support device type detection. Use the client that
AddNetTiller registers, or implement DetectDeviceTypeAsync."). The client of `AddNetTiller` implements the method: it opens a
generic session of its credential domain (the device type of the target, else `NetTillerOptions.DeviceType`, becomes the
hint) and runs the `IDeviceTypeDetector` of the domain, which by default is
`SignatureDeviceTypeDetector` built over the driver registry that every credential domain shares, so platforms added with
`ConfigureDrivers` are detectable at once. Detection passes the operation filters and takes a lease
like any other operation (kind `DeviceOperationKind.DetectDeviceType`, no command counted).

**The Enter key of a detection session.** The session is generic and does not know the platform yet, so it writes the Enter
sequence of the first of these that exists: the value of the target (`DeviceTarget.EnterSequence`, which an inventory entry
carries); the value of the domain for the hint (the entry of `NetTillerOptions.EnterSequences` for the hint, else
`NetTillerOptions.EnterSequence`); the Enter sequence of the hinted driver, which includes a setting made with
`UpdateEnterSequence`; otherwise a line feed. With no hint and no setting a router that needs a carriage return is not
detected, because a probe that retried with another sequence would cost a read timeout and send a stray Enter to every
other device. For such a router, name the device type of the target, or set the Enter sequence of the host or the domain
([Enter sequence](03-options.md#enter-sequence)).

`IDeviceTypeDetector` (`DetectAsync(session, hintedDeviceType, options, ct)`) is the replaceable part: an implementation
must not write a line that changes the configuration, must bound its own time and output, and must not put device text
in an exception message. The detector is an exclusive seam of the credential domain: `AddNetTiller` selects
`SignatureDeviceTypeDetector` for the default domain when the application registered none. This is a default group of
`NetTiller.Core`, listed in the catalog under the owner `GoldBull.NetTiller.Core`; `RemoveDefaults()` leaves it and no
verb removes it (see [default groups](02a-layering-and-feature-model.md#default-groups)). `UseDeviceTypeDetector<T>()`
selects your own for the domain (the call replaces the one the domain had, and the catalog records the replacement as
information), and `UseSignatureDetector()` selects the built-in one again. A keyed
domain that selected none uses the detector of the default builder. A detector that the application registered in the
service collection before `AddNetTiller`, without a service key, is kept, and the catalog then has no entry for the built-in one.
One that is registered directly in the collection after `AddNetTiller` is the one the container uses (the last registration
wins), but the feature log sees only the builder methods, so the catalog goes on listing the built-in detector; use
`UseDeviceTypeDetector<T>()` when the catalog is to show the detector in force.

```csharp
services.AddNetTiller("NetTiller")
    .UseSshProtocol("NetTiller:Ssh")
    .UseDeviceTypeDetector<InventoryDetector>();   // recognizes devices by other means
```

**Verification status.** The `linux` signature runs against an OpenSSH container in the Docker tier, hinted and
unhinted. The ContainerLab tier (section 13 of `docs/dev/nettiller/testing.md`) detects live VyOS, FRR and Nokia SR Linux nodes without a
hint: each is found and no other platform scores (for VyOS there is no `linux` candidate, because the banner ends the
run before `uname -a` is sent). The unit tests of the detector replay the text that those three platforms printed,
captured through a generic session. The `mikrotik_routeros` signature is verified against the listing of
`/system resource print` as captured from RouterOS 7.23.8 (the standard output of an exec request and the listing an
interactive session printed, whose lines are padded with blanks), replayed by the detector tests. The live RouterOS
class does not run detection, so no live node ran it. The listing was also not captured at the login without options
that a detection session uses. The probe names `without-paging` because a detection session logs in without the login
options of the
platform ([section 7.1](07b-platform-notes-and-experimental-drivers.md#71-platform-notes-and-quirks)), so the default terminal would page the listing at 24 rows.
The signatures of every other platform are verified against scripted devices (an
in-process SSH server that plays the platform); a real device can differ (a banner, a localized reply, a paged
`show version`). Tests in `test/nettiller/Drivers/Detection` pin which candidates appear, and in which order, for subsets
of the Linux, FRRouting, VyOS and Nokia SR Linux drivers, and that the order in which drivers are added changes nothing.
