# NetTiller — Parsing and detection: matching, shipped templates and suggestions

#### Matching, platform names and results

**Matching.** The catalog of a library maps a platform pattern and a command pattern to the template, or the templates,
of an entry. Entries are tried in file order and the first entry that matches wins. The platform pattern must match the
**whole** platform name. The command pattern matches from the **start** of the command, and characters after the match
are ignored unless the pattern ends in `$`, so an entry for `show version` also serves `show version brief`. Both are
case-sensitive, and the command is passed trimmed. The catalog has no host-name column: the converter drops the
host-name field of the original index (it is `.*` in every shipped entry), and the host name that a session passes is
not used. The command completion `abc[[xyz]]` of the original index is expanded by the converter to `abc(x(y(z)?)?)?`,
so abbreviated commands match. An entry that names several templates (4 entries of the shipped catalogs) is a template set: the
templates run over the same output and their records are joined on key fields
([`textextract/03-semantics.md` section 3.11](../textextract/03-semantics.md#311-template-sets)).

**Slow lines.** A rule is matched in two steps
([`textextract/04-regular-expressions.md` section 4.3](../textextract/04-regular-expressions.md#43-matching-a-line-screening-then-extraction)). A screen, the same
pattern built as a linear-time non-backtracking regex the first time a line is tested against the rule, rejects the
lines the rule cannot match, and only a line that the screen accepts reaches the backtracking regex that takes the
captures. A rule whose pattern can backtrack exponentially (a repeated group that holds a quantifier or an alternation,
such as `^(\s*-*)*\s*$`) therefore costs one linear-time call on a line it does
not match. A rule that uses a construct the non-backtracking engine does not support (look-ahead, look-behind, an
atomic group, a conditional group or `\G`) has no screen and runs on the backtracking engine only: 51 of the 8,865
rules of the shipped templates, in 20 templates. A match that exceeds `MatchTimeout` is not retried: the extraction fails with the
diagnostic `TX1005` ([`textextract/04-regular-expressions.md` section 4.5](../textextract/04-regular-expressions.md#45-timeouts)), and the parse is `Failed`.

**The platform names.**

A device type has an ordered list of template platforms: `DeviceDriver.GetTemplatePlatforms(deviceType)`. Its first entry is
`DeviceDriver.GetTemplatePlatform(deviceType)`: the `TemplatePlatform` of the platform description when it sets one (for
example `huawei_vrp` for `huawei`, `juniper_junos` for `juniper`), otherwise the device type itself (a device type carries
no protocol suffix). The entries after it are the fallback platforms of the platform description, in their order, each
name once (names are compared ignoring case). The list is data of the driver: `cisco_xe` and `cisco_ioswlc` (the
IOS-based wireless controller, a Catalyst 9800 on IOS XE) list `cisco_ios` after their own name, `huawei_vrpv8` lists
`huawei_vrp`, and every other device type of NetTiller's drivers lists its template platform alone. A driver of another
package overrides `GetTemplatePlatforms` to name other fallbacks (the first entry should stay `GetTemplatePlatform`).

Every caller asks the parser for the platforms of the list one after the other, with the same command and output, and
stops at the first answer that holds records. When none does, the first `Empty` answer is the outcome, because a template
that fits the output says more than a later platform that has none; Without an `Empty` answer, the outcome is that of
the last attempt: a missing template, or the failure of the last template that was tried. The session
(`CommandResult.Parsed`), the structured
adapter, the workflow command steps and the Durable Task command activities all follow that rule, so a record set and a
chain document come from the same template. (They differ in form for the typed columns of a template of format version 2 or 3,
see **Typed values** below.) A template named in the call (`CommandOptions.TemplateName`) is the exception: it is looked up
by its name alone and the list is not walked; a name that is empty or white space names nothing. The parser itself
(`TextExtractCliOutputParser`) looks a platform up exactly as written and has no knowledge of fallbacks.

Because the own platform is asked first, in every template source, rows that a consumer adds for it win over the fallback
(all sources, the directory first and the packs last, are asked for `cisco_xe` before any of them is asked for
`cisco_ios`).
A consumer row for the fallback platform answers for the aliases as well: a `cisco_ios` override of `show module` is used
by `cisco_xe` and `cisco_ioswlc` devices. An own-platform row that matches but gives no records does not stop the walk,
as no outcome without records does (an `Empty` one is remembered and reported when no later platform gives records).

The structured chain (`StructuredOutputParserChain`) only receives a platform name. Its adapter finds the fallbacks by
resolving that name in the driver registry of the host as a device type (every template platform that NetTiller's drivers
name is also one of their device types) and asking `GetTemplatePlatforms` of that driver; a platform name that is not a
registered device type, and a custom driver whose `TemplatePlatform` is not itself a registered key, get no fallbacks
through the chain unless the driver overrides `GetTemplatePlatforms` for its own key.

The counts below are the catalog entries of the vendor packs ([Template packs](04b-parsing-templates.md#template-packs)). A platform has them only
when its driver and its pack are added: `linux` output, for example, parses with `AddLinuxDriver()` and
`AddLinuxTemplates()`.

| Device type keys | Platforms asked, in order | Catalog entries that match them |
|---|---|---|
| `cisco_ios` | `cisco_ios` | 139 |
| `cisco_xe` | `cisco_xe`, `cisco_ios` | none for `cisco_xe`; 139 for `cisco_ios` |
| `cisco_ioswlc` | `cisco_ioswlc`, `cisco_ios` | none for `cisco_ioswlc`; 139 for `cisco_ios` |
| `cisco_nxos` | `cisco_nxos` | 82 |
| `cisco_xr` | `cisco_xr` | 64 |
| `cisco_asa` | `cisco_asa` | 41 (39 for `cisco_asa`, 2 for the pattern `cisco_(asa\|ftd)`) |
| `arista_eos` | `arista_eos` | 47 |
| `juniper`, `juniper_junos` | `juniper_junos` | 21 |
| `paloalto_panos` | `paloalto_panos` | 21 |
| `fortinet` | `fortinet` | 20 |
| `huawei`, `huawei_vrp` | `huawei_vrp` | 39 |
| `huawei_vrpv8` | `huawei_vrpv8`, `huawei_vrp` | none for `huawei_vrpv8`; 39 for `huawei_vrp` |
| `linux` | `linux` | 20 |
| `mikrotik_routeros` | `mikrotik_routeros` | 47 (see below for what they read on RouterOS 7.23.8) |
| `vyos`, `vyatta_vyos`, `brocade_vyos` | the key itself | 3 (the pattern `.*vyos.*`: `show ip bgp summary`, `show interfaces`, `show arp`) |
| `endpoint_only`, `frr`, `nokia_srl`, `generic`, `generic_termserver`, `terminal_server` | the key itself | none: `TemplateNotFound` unless a directory, a provider or a pack of your own has entries |

A platform pattern matches the whole platform name, so a name that only begins with the platform of an entry does not
find it: `cisco_ioswlc` does not reach the entries of `cisco_ios`, and `huawei_vrpv8` does not reach those of
`huawei_vrp`, except through the list above. The AireOS controller (`cisco_wlc` in the collection, where the name carries an SSH
suffix; a different operating system with its own `show wlan summary`) is not in any list: no device type reaches its
entries, so no vendor package carries them, and `show wlan summary` on a `cisco_ioswlc` device is `TemplateNotFound`.

**What the fallbacks cover, and what they do not.** The IOS templates are the templates of the IOS XE command line, which
is also what a Catalyst 9800 runs: `show version`, `show ap summary`, `show ap cdp neighbors` and
`show wireless tag policy summary` have upstream recordings of that output and are replayed by the conformance tests
(`show wlan summary`, `show redundancy`, `show license status` and the other wireless commands of the 9800 are not
covered or are covered only partly). The VRP templates serve VRPv8 for `display version`, `display device` and
`display vlan` (recordings of CloudEngine, NE40E, CX600 and ATN output); `display interface` and `display interface brief`
fail on VRPv8 output (the legend lines and the counters differ from the VRP templates, which end in a rule that fails on
any line they do not know), `display lldp neighbor brief` reaches the template of the detailed command, and the commands
whose recordings look like VRP5 output (`display arp`, `display bgp peer`, `display ip routing-table verbose`,
`display eth-trunk`, `display mac-address`) may fail the same way. A failed parse is reported as always: the raw output
with `ParseError`. The mapping is research: it comes from
the recorded outputs and the vendor documentation, and no device of either type was available to confirm it.

**RouterOS.** The `mikrotik-templates` pack holds 47 templates, which the collection wrote for RouterOS 6 and for 7 up to 7.12.
Fifteen of them were changed in this repository to read RouterOS 7.23 as well: the second line of the header of each says
what was changed, and `templates/LOCAL_TEMPLATES` lists them. The conformance gate runs all the recorded outputs of the
collection through the templates, so the older layouts still parse. Of the commands that have both a template and a capture
of the RouterOS 7.23.8 Cloud Hosted Router that the driver tests replay, every listing that holds an item gives records.
The listings without an item of the firewall filter, the firewall NAT and the address export are empty parses (a rule of
the template matches a line that is not blank). The neighbor listing and the read of an interface that the router does not
have hold blank lines only and stay failed parses, as the DHCP lease listing does (no rule matches a line, `TX1010`).
`/system routerboard print` is a failed parse on the virtual router, which answers it with an error
(`bad command name routerboard`). The catalog matches a command from its start, so `/system resource print without-paging`
reaches the template of `/system resource print`, while `/interface print without-paging`, `/ip firewall filter print` and
`/log print` have no template. What to know about the records of RouterOS 7.23:

- A column that the older tables do not have (`VRF`, and `status` and `vrf` in the terse ARP listing) is read past: the
  record has the same fields for every release.
- A ping time with microseconds is given as printed (`6ms305us`); a whole number of milliseconds is its number, as before.
- A log entry with the date as `2026-10-31` has no `WHOLE_MESSAGE`; its `TOPIC` and `MESSAGE` hold the content.
- Detail listings, log entries and the ping summary that are wrapped at 80 columns are joined again. A NetTiller session
  asks for 1000 columns at login, so it rarely sees them wrapped.
- A comment (`;;; text`) is read in the detail listings of interfaces and routes, in the address and user tables, and
  passed over in the interface tables. The ARP and SNMP templates have no rule for one.

The cases are in `MikroTikCaptureParsingTests` (`test/nettiller/Integration/Standalone/Fixtures`). The standalone lab tier
checks the same classification on a live RouterOS 7.23.8 router (`MikroTikLiveTests`): the same commands, sent in one
parsing session, reach the same templates and end the same way, parsed, without a template, as an empty parse, without
records or with the same diagnostic code.

**Result shape and outcomes.**

- **Column names are lower-cased.** A scalar field is an entry of `ParsedRecord.Values`. A `collect` field (the `List`
  column of the original template) is an entry of `ParsedRecord.ListValues`; an element whose group did not take part in
  the match is the placeholder text that the template declares for the field (the converted templates declare `None`
  where the original produced an absent element), and is left out when the field declares none. A record is flat: it
  holds no nested group and no nested record.
- **Typed columns.** A scalar column that a template of format version 2 or 3 declares with a type (`as int`) also has an entry
  in `ParsedRecord.TypedValues`, and `Values` keeps its text; **Typed values** below has the details. The shipped
  templates declare no type, so their records have no typed values.
- **`TemplateNotFound`:** no catalog entry matches the platform and command, the named template does not exist, or no
  engine serves the platform (the router then gives no text of its own).
- **`Failed`:** the template or the template set of the entry has errors, the extraction failed (an `abort` rule, a
  limit of the extraction, a match timeout; a failed extraction returns no records), the run succeeded without a record and
  does not count as `Empty` (an output without a line, one of which no rule matched a line (`TX1010`) or one of which only
  blank lines matched), or the template source
  could not be used (a catalog that is missing, unreadable or invalid, or a catalog match that timed out).
- **`Empty`:** the run succeeded without a record and at least one rule of the first template of the set matched a line that
  holds more than white space. A match of an empty line or of a line of white space does not count.
- **`Parsed`:** at least one record.

Besides the status, the records and `Error`, a `ParseOutcome` carries `Failure` (a `ParseFailure`: the diagnostic code, the
template, the input line and the template line of the rule behind it; only for `Failed` with a diagnostic code, so not for an
unusable source, a timed-out lookup, an output without a line or one of which only blank lines matched), `Warnings` (code,
template and input line; empty when no template ran), `Statistics` (the counters of the run, `null` when no template ran) and
`KeyFields` (the key columns of the template in the form of the record keys, filled for `Parsed` and `Empty`). None of them
holds a line of the output.

**Known limit of `Empty`.** One matched line of the first template that is not blank is enough. 122 of the 549 shipped
templates have no `abort` rule, which would fail a line they do not know, so an unexpected reply of a device that matches one
of their rules, for example an error message, can read as a success with no records. How often real error replies do that has
not been measured. A caller for which an empty list must not stand for success checks the reply itself.

The failure text in `ParseOutcome.Error` is built from the diagnostics of the engine: fixed wording, the template name,
the `TX` codes with their names and, for a problem in a template or a catalog, its line and column; at most five errors
are listed and it never holds a line of the input ([`textextract/06-diagnostics.md` section 6](../textextract/06-diagnostics.md#6-diagnostics)).

**Typed values.**

A template of format version 2 or 3 can declare the type of a scalar column with `as TYPE` (``field MTU `\d+` as int``; the
types (eight in version 2, eleven in version 3), the accepted spellings and the canonical forms are in [`textextract/05-typed-values.md` section 5](../textextract/05-typed-values.md#5-typed-values)).
`TextExtractCliOutputParser` then gives the record an entry for that column in `ParsedRecord.TypedValues`, an
`IReadOnlyDictionary<string, ParsedValue>` under the same lower-case key as in `Values`, and `Values` keeps the captured
text as it does for every column. The typed form is an addition: a consumer of strings reads `Values` and loses nothing,
and the record of a template without a typed column carries the shared empty dictionary. A command run with `ParseOutput`
returns the records as the parser made them in `CommandResult.Parsed`, typed values included. `ParsedValue`
(`GoldBull.NetTiller.Core.Parsing`) is a small immutable struct. Its `Kind` is a `ParsedValueKind`; it is made with
`FromInteger`, `FromUnsignedInteger`, `FromBoolean` or `FromText` and read with `TryGetInteger`,
`TryGetUnsignedInteger`, `TryGetBoolean` or `TryGetText`, each of which returns `false` for another kind; `ToString` names
the kind (`Absent` for no value) and never the content.

| Type of the column | `ParsedValueKind` | Read with | In the chain document |
|---|---|---|---|
| `int` | `Integer` (a `long`) | `TryGetInteger` | JSON number |
| `uint`, `bytes` | `UnsignedInteger` (a `ulong`; for `bytes` the number of bytes: `10KB` is 10240) | `TryGetUnsignedInteger` | JSON number |
| `bool` | `Boolean` | `TryGetBoolean` | `true` or `false` |
| `ipv4`, `ipv6`, `mac`, `duration`, and in version 3 `decimal`, `cidr4`, `cidr6` | `Text`: the canonical text of the type | `TryGetText` | JSON string with the canonical text |
| any type, when the cell is empty or its text is not valid for the type | `None`: `ParsedValue.Absent`, which is also the default of the struct | no getter returns `true` | no property |

- **One entry per typed column, in every record.** A key of `TypedValues` is always a key of `Values`. For an empty cell,
  or a text that is not valid for the type, the entry is `ParsedValue.Absent` and `Values` holds the empty text or the text
  the device sent. The parser extracts in the default mode of the engine, where a text that is not valid stays a text; the
  warning that counts such cells is not part of the outcome.
- **A template set** takes the type of a joined column from the first template of the set that has a field of that name
  (ignoring case). A `collect` column is a list and has no typed value. A set made only of templates of format version 1
  gives records without typed values.
- **The structured chain** writes a column that has an entry in the JSON form of the last column of the table. A number
  has exactly the digits of the value, so a number above 2^53 is exact in the text of the document and loses precision in a
  reader that reads JSON numbers as doubles. An absent value is no property at all, so the captured text of an empty or
  invalid cell never appears in the document: a column never changes its JSON type from row to row, but a row can lack a
  property that another row has. A record without typed values gives the document of strings and arrays that records have
  always given.
- **Where the typed form stops.** `TypedValues` is not serialized with a record (`[JsonIgnore]`): a serializer could write
  the kind of a value and none of its content. `DeviceParsedRecordV2` of the workflow steps and of the Durable Task
  activities holds `Values` and `ListValues` only, so their results carry the text. The shipped templates are written in
  format version 1, so typed values come from templates of format version 2 or 3 that a consumer supplies (`TemplateDirectory`,
  `Providers`, `AddTemplateProvider`, a pack of its own or an `Update<Vendor>Template` call) or that `TemplateSuggester`
  writes.

A consumer template of format version 2 for the command `show one`:

```text
textextract 2
field NAME  `\S+`
field VALUE `\S+` as int
state Start
  match `{{NAME}}\s+{{VALUE}}\s*$` then emit
  match `{{NAME}}\s*$` then emit
```

and what it gives for the output line `x +007`:

```csharp
ParsedRecord row = result.Parsed![0];                                     // result: a CommandResult run with ParseOutput
string captured = row.Values["value"];                                    // "+007", the text the device sent
bool isInteger = row.TypedValues["value"].TryGetInteger(out long value);  // true, and value is 7

// The chain document of the same output: [{"name":"x","value":7}]
// For the output line "x 12a": [{"name":"x"}]; Values["value"] is "12a" and TypedValues["value"] is ParsedValue.Absent
```

#### Shipped templates and conformance

**The engine and the shipped templates.**

- **Engine.** TextExtract (`GoldBull.TextExtract`) is a foundation library of this repository with no package or
  project dependency. A template is declarative data in the TextExtract template language: no scripting and no
  callbacks, every template is validated when it is read, and every resource is bounded by a documented limit. The
  language, its semantics, the diagnostics and the limits are specified in [the TextExtract guide](../textextract/index.md) and are
  not repeated here.
- **Vendor folders.** Each folder `src/nettiller/Drivers/<Vendor>/templates` holds the converted templates of its vendor
  (`NAME.textextract`), the converted index as a catalog (`index.textextract-catalog`), the licence of the collection,
  the version file `NTC_TEMPLATES_VERSION` and its own platform file `bundle-platforms.txt`; the package embeds them
  (below `templates/`). The nine folders hold 549 templates and 544 catalog entries, about 1.1 MB (the whole collection
  is 979 templates and 970 entries; the entries of platforms that no NetTiller driver asks for, and the templates only
  they name, are left out: 430 templates and 426 entries).
- **Platform files.** The platform file of a vendor folder lists the platforms of the vendor; a name that is served
  through a fallback platform is marked `no-templates`. `src/nettiller/Templates/TextExtract/bundle-platforms.txt` lists
  the names of the default driver registry that no vendor templates folder serves (`endpoint_only`, `frr`, `generic`, `generic_termserver`,
  `nokia_srl`, `terminal_server`), all marked `no-templates`, and a test keeps it equal to the template platforms of the
  default drivers whose package has no templates folder. A platform that none of the files lists has no shipped template:
  a host that needs one brings it with `TemplateDirectory`, `Providers` or a pack of its own, or converts templates with
  a platform file of its own (`textextract/converter-spec.md` section 4, `docs/dev/textextract/converter-spec.md`).
- **Notices.** Every converted file starts with a change notice that names the original file and the release
  (`textextract/spec-internals.md` section 10, `docs/dev/textextract/spec-internals.md`); the notice of a catalog also says that the
  entries of platforms not listed in `bundle-platforms.txt` were removed. Each vendor package with templates packs a
  `THIRD-PARTY-NOTICES.md` (Huawei also packs `THIRD-PARTY-NOTICES.Oxidized.md`, for a configuration rule and not for a
  template); the names and licences are in the repository's
  `THIRD-PARTY-NOTICES.md`.

**Upgrading them.** `pwsh scripts/pwsh/Sync-NtcTemplates.ps1 -Tag <tag>` converts a tag of the collection into the vendor
folders. It stages the upstream templates, index and licence in a temporary directory (the repository keeps no copy of
the upstream files), records the tag there, and runs the converter application once for each vendor of its vendor table,
with a platform file written from the table row. The conversion is all-or-nothing: every run writes into a temporary
root, and only when all have succeeded are the converted files copied into `src/nettiller/Drivers/<Vendor>/templates`;
a copy that is interrupted puts the started folders back from the copies made first. A template of any vendor that cannot
be converted stops the script with the converter's report and leaves every folder as it was. Only the converter's own
files (the templates, the catalog, `LICENSE`, `NTC_TEMPLATES_VERSION`) are replaced. The script refuses content whose
licence is not Apache-2.0 and clones with `core.autocrlf=false` and `core.eol=lf`, so the staged bytes are the upstream
bytes whatever the local git configuration is; with `-SourcePath` it uses a local clone, which must be checked out at
the tag, and warns about local changes or a line-ending conversion. The same run refreshes the curated copy of the
conformance fixtures (byte for byte from the clone's `tests/`): a fixture missing at the tag stops the script before
anything is written unless `-DropMissingFixtures` removes it, `-SkipFixtures` leaves the fixtures alone and
`-SkipConversion` refreshes the fixtures only. For a dry run, `-DestinationPath` (the staging directory, which is kept),
`-FixturesPath` and `-DriversPath` point it at other directories. `-MovedVendors`, `-BundlePath` and `-PlatformsPath`
concern a vendor row that is not yet marked as having its own folder, and every row is. After a tag bump run the full
conformance set (below): every fixture has to pass
(`textextract/spec-internals.md` section 12.7, `docs/dev/textextract/spec-internals.md`).

**Conformance.**

The conformance procedure is `textextract/spec-internals.md` section 11 (`docs/dev/textextract/spec-internals.md`). For every recorded device
output of the converted release whose platform a platform file lists (1,168 of the 1,894 fixtures of the collection),
the catalog of the converted templates has to find an entry and the records of the extraction have to equal the recorded
ones: same number, same order, same fields with the same values. A single differing fixture fails the gate, and there is
no list of known exceptions. A curated copy of 112 fixtures over 12 platforms (raw device output plus reference YAML) is
committed and always runs, through the engine (`test/foundation/TextExtract`) and through the adapter over the vendor
packs (`test/nettiller/Templates/TextExtract`); the 1,168 fixtures run when the environment variable
`NTC_TEMPLATES_TESTS_DIR` names the `tests` folder of a checkout of the collection at the tag of the templates (`v9.3.0`)
and are skipped otherwise.

#### Suggesting a template from a sample (`TemplateSuggester`)

`TemplateSuggester.Suggest` (package `NetTiller.Templates.TextExtract`, namespace `GoldBull.NetTiller.Templates.TextExtract`)
writes a starting template from one or more recorded outputs of a command:

```csharp
public static TemplateSuggestion Suggest(string sample, TemplateSuggestionOptions? options = null);
public static TemplateSuggestion Suggest(IReadOnlyList<string> samples, TemplateSuggestionOptions? options = null);   // 1 to 16
```

It is a static, pure function of the samples and the options: it reads no file, opens no connection, uses no clock or random
number and keeps no state (a source scan in the tests keeps it so), so the same samples always give the same suggestion.

- **Three shapes, in this order of preference.** A *table* gives one record per row. It is read as a run of adjacent lines with
  the same number of words, usually under a header line, with or without a separator line between the header and the rows; or,
  when the header shows gaps of two spaces or more and a cell holds several words or nothing, as columns that start at fixed
  positions. *Key and value lines* (`Version: 6.5`, `Mode = fast`) give one record for the whole sample, or one per block when
  the first key opens several blocks. Text with neither shape gives one record per non-blank line, which is a starting point to
  edit and not a parser. A sample with both a table and key and value lines gets the shape that explains more lines. The
  template holds only the header words and the keys, as text that matches itself; no value of a sample is copied into it.
- **Several samples** give one template: the shape is read from all of them, the types from the values of all of them, and each
  sample is extracted on its own by the check, so a record never spans two samples. The first key of a sample opens blocks when
  the sample has it more than once, or, when no sample shows that, when all samples with a key start with the same one and
  there are two or more of them. The table header is taken from another sample when the sample with the most rows has none. The
  template comment says "Suggested from N samples".
- **A table at fixed positions** pins the start of each column with a look-behind, which the non-backtracking engine does not
  support, so its row rule runs on the backtracking engine without a screen (`TX0310` is in `Diagnostics`), and the strict
  screen option of the engine (`TemplateOptions.RequireScreens`) refuses the template.
- **The format version follows `InferTypes`.** With `TemplateSuggestionOptions.InferTypes` (the default, `true`) the
  suggestion is a template of format version 2, and each column whose every non-empty value is valid for one type of the
  format is declared with it (`as bool`, `as int`, `as uint`, `as bytes`, `as ipv4`, `as ipv6`, `as mac`,
  `as duration`; the engine itself judges the values). A column with a value written with leading zeros or a plus sign is
  an identifier or a format, not a quantity, and stays text unless another type fits it. With `InferTypes = false` the
  suggestion is a template of format version 1 with text columns only.
- **The suggestion checks itself.** `TemplateSuggestion.Source` is the text and `TemplateSuggestion.Template` that text
  as the engine read it (`null` when the engine refused it). `Diagnostics` holds the diagnostics of reading the text, then
  the findings of the linter ([`textextract/06-diagnostics.md` section 6.6](../textextract/06-diagnostics.md#66-linter-findings-tx0601-to-tx0609)), then
  the diagnostics of extracting each sample with the template. `ExtractsSample` is `true` when the text was read, every sample
  was extracted and each yielded at least one record, one for each row, block or line that the shape expects, **compared value
  by value**: a record count alone could let a record of another line make up for a lost one (a key line with another sign than
  the first one of its key is not claimed).
- **Lines that make a table fail the check.** A line between the header, or the first row, and the last row that is not a row
  (blank and separator lines aside) makes `ExtractsSample` `false`, instead of being dropped, or taken as a row, without a
  word. So does a line above the header that would be passed over: below a header of the sample's own, a line with the shape of a
  row that looks like data (at least half of its cells repeat a value of their column, or have a digit where every value of the
  column has one), while prose above the header is ignored; below a header borrowed from another sample, which only happens to a
  table of words, every line with the shape of a row, and the line of the header's words as well. A header is borrowed by a
  sample that holds it over none of its runs of rows as wide as the table, when a run as long and as wide as the longest one
  has no header. Every line of the header's words, a repeated or last one too, also has to be shown to be a header in its
  sample, by a row with a digit or a separator below it; with columns at fixed positions this holds when some line is shown
  so. The answer does not depend on the order of the samples.
- **Bounds and failures.** `MaxSampleChars` (default 262,144) refuses a longer sample with an `ArgumentException`
  instead of cutting it, and a value that is not positive is an `ArgumentOutOfRangeException`; a `null` sample is an
  `ArgumentNullException`. A problem of the suggested template is never thrown: it is in `Diagnostics`. An empty sample
  gives the template for lines, which reads without error and extracts nothing (`ExtractsSample` is `false`).
- **Known limits.** `ExtractsSample` is not proof that nothing was left out. It can be `true` although:
  text stands after the last row of a table (it is not judged); a sample of key and value lines also holds other lines (only key
  lines are judged); a sample has more than 256 keys (the later ones get no field); a table at fixed positions has a header
  without digits that no line shows to be a header; or a line of words above rows with digits, which may be data, is read as the
  header. It can be `false` although the template is usable: a real header over rows without digits, or a line shaped like
  `key: value` inside a table of words. A header borrowed from another sample can give wrong field names.
  The shapes have limits of their own. A row with a cell of two words or an empty cell (`administratively down` on IOS) is
  taken only by the reading at fixed positions, which needs: a header without a digit and with a gap of two spaces or more; no
  tab; values that start where their column starts, so no right-aligned values, and not a value that fills its column up to the
  next one; the same positions in every sample; the first line under the header a row; at most 40 columns; and only the first
  8 candidate header lines are tried. A line that reads as a key and a value is not a row. A header with several words per
  column is named only when the columns are separated by gaps of two spaces or more. A table with a line between its rows that
  is no row is never reported as extracted. A suggestion that extracts its own samples can still miss lines of other outputs of
  the same command, so review it before it is kept.

```csharp
TemplateSuggestion suggestion = TemplateSuggester.Suggest("Mode = fast\nLimit = 5\n");
// suggestion.ExtractsSample is true, and suggestion.Source is:
//
//   textextract 2
//
//   # Suggested from a sample: one record per block of key and value lines; keys: 2.
//   field MODE  `.*\S`
//   field LIMIT `.*\S` as int
//
//   state Start
//     match `\s*Mode\s*=(?:\s+{{MODE}})?\s*$`
//     match `\s*Limit\s*=(?:\s+{{LIMIT}})?\s*$`

ExtractResult result = suggestion.Template!.Extract("Mode = fast\nLimit = 5\n");
bool isInteger = result.Records[0]["LIMIT"].TryGetInt64(out long limit);   // true, and limit is 5
```
