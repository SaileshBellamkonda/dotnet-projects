# TextExtract — specification internals

### 1.1 Why an independent engine

Network devices, appliances and operating systems print human-oriented text. Turning that text into records (a list of
named string values per table row, interface, neighbor and so on) is a solved problem only as long as someone has written
the matching description for every command. The `ntc-templates` collection holds such descriptions for roughly a thousand
commands, and a large part of the value of this repository's network automation is the ability to run them. The engine
that runs them must be an independent design: its template language, its execution semantics, its error reporting and its
implementation are specified here from the data (the bundled templates and their recorded device outputs), from public
documentation of the .NET regular-expression engine and from the behaviour that the recorded outputs require, rather
than by transcription of any existing parser. The language is deliberately not a dialect of the legacy template file format.
The importer, which lives in the converter application and not in the package, exists so that the existing, Apache-2.0
licensed template collection keeps working unchanged in behaviour.

The design goals, in priority order, are: **declarative** (a template is data, never code: no scripting, no callbacks,
no environment dependence, so every template can be analysed, validated, converted and diffed); **safe by default**
(everything is validated when the template is read, every resource is bounded by a documented limit, matching is
linear-time wherever the regex engine allows it, a rule that could misbehave is reported rather than silently accepted,
and no diagnostic ever echoes more than a short excerpt of device output); **explicit** (anchoring, end-of-input handling,
back-filling, optional captures and record boundaries are keywords, not side effects of spelling); and **cheap to embed**
(zero package dependencies, no reflection, compiled templates are immutable and shareable across threads, trimming and
ahead-of-time compilation are supported).

## 9. The importer and the converter application

The importer for the legacy template format, the converter application and the contract of the bundle it writes are
specified in [the TextExtract converter guide](../../guide/textextract/cli.md). They are not part of the engine, of its API or of the
`GoldBull.TextExtract` package.

The importer's diagnostics (TX3002 to TX3106) are in the catalogue of §6.5, and its test vectors in Appendix E.6.

## 10. Conversion change notice

Every file written by the converter starts with these four comment lines, then a blank line. Tokens in angle brackets are
replaced: `<SOURCE_PATH>` by the path of the legacy file inside the upstream release, relative to the release root and with `/`
separators (for example `ntc_templates/templates/cisco_ios_show_version.textfsm`; for the index:
`ntc_templates/templates/index`; the importer inserts the option `SourcePath` verbatim and the converter application forms it
from the file name, [converter §4](converter-spec.md#4-the-converter-application-and-the-bundle)), `<UPSTREAM_TAG>` by the release tag of the collection (for example `v9.3.0`). The text is
exact; nothing else is added or varied.

Templates:

```text
# Converted from <SOURCE_PATH> of the ntc-templates project, release <UPSTREAM_TAG>.
# Changed: converted to the TextExtract template syntax; otherwise unmodified.
# Original work licensed under the Apache License, Version 2.0; the full text of the licence is at https://www.apache.org/licenses/LICENSE-2.0.
# The copyright notice of the original work is in the LICENSE file shipped with the converted templates.
```

Catalog (the index file):

```text
# Converted from <SOURCE_PATH> of the ntc-templates project, release <UPSTREAM_TAG>.
# Changed: converted to the TextExtract catalog syntax; otherwise unmodified.
# Original work licensed under the Apache License, Version 2.0; the full text of the licence is at https://www.apache.org/licenses/LICENSE-2.0.
# The copyright notice of the original work is in the LICENSE file shipped with the converted templates.
```

When the converter application filters the catalog by platform ([converter §4](converter-spec.md#4-the-converter-application-and-the-bundle)), the second line of the catalog notice is extended before its closing words, so that it still states the change truthfully and the notice stays four lines: `# Changed: converted to the TextExtract catalog syntax; the entries of platforms not listed in <PLATFORM_FILE> were removed; otherwise unmodified.` (`<PLATFORM_FILE>` is the name of the platform file without its directory.) The templates keep their notice as it is.

This is the notice of a changed file that the Apache License 2.0 asks for: it states that the file was changed (converted
to the new syntax, the content being otherwise as upstream), names the origin (the source path) and the release, names the
licence together with the address of its full text, and says where the copyright notice of the original work is. Every
statement is true of the bundle that the converter application writes ([converter §4](converter-spec.md#4-the-converter-application-and-the-bundle)): the `LICENSE` file of the collection is
copied into the bundle byte for byte and ships beside the converted files, and for the bundled collection it holds the
copyright line of the original work and the standard licence grant, which refers to the licence by its address. That file is
the collection's own licence statement and not the text of the licence, so the notice does not claim that the file contains
the full text; the full text is at the address. The statement "otherwise unmodified" is exact: the pattern text, the field
names, the options and the rule order are those of the source; the only edits are the syntax rewrites of [converter §3.3](converter-spec.md#33-converting-a-template) and [converter §3.4](converter-spec.md#34-regular-expression-translation) (the
arrow actions, the escaped brace, the repeated value suffix, the `{,m}` form), the removal of trailing blanks, and the
`placeholder "None"` data that records the quirk of the legacy outputs. Comments of the source are preserved.

## 11. Conformance

One gate decides whether the engine, the importer and the converted collection are correct (§11.2): a single differing
fixture fails it. There are no waivers. It needs only the implementation under test and the data of the collection, and runs
in the tests of the repository.

### 11.1 The fixtures

The fixture tree is the `tests` directory of the collection. A **fixture** is a pair of files in a directory tree
`<platform>/<command_with_underscores>/`, that is, exactly two directory levels below the tree root:

- `NAME.raw`: the device output (UTF-8 text; no byte-order mark; the files include CR LF inputs, inputs without a final
  newline, three empty files, and seven inputs with non-ASCII characters).
- `NAME.yml`: the expected records. A YAML document with one key, `parsed_sample`, a sequence of mappings. Each mapping has the
  **lower-cased field names** as keys, in no particular order; values are double-quoted strings (possibly spread over several
  physical lines: YAML folds a line break inside a double-quoted scalar to a single space, and a backslash at the end of a
  line joins the lines) or sequences of double-quoted strings (the `collect` fields), or `[]` for an empty list; an empty
  sequence of records is written `parsed_sample: []`. Use a standard YAML loader; do not parse these files by hand. Only double-quoted scalars, plain
  or quoted keys and plain sequences occur, so a YAML 1.1 loader reads them the same way as a YAML 1.2 loader.

Nothing else in the tree is a fixture: the seven harness scripts at its root, and the directory `mocks`, whose ten files
(three `.raw` and seven `.yml`) lie deeper or have no partner at fixture depth. The enumeration rule (a `.raw` file with a
sibling `.yml`, two levels below the root) yields exactly **1,894** fixtures (112 of them are also kept in the repository as a
curated copy, see below).

The **template set** for a fixture is found through the catalog: platform = the first directory name; command = the second
directory name with `_` replaced by a space.

**Which fixtures run.** The bundle keeps the templates of the platforms listed in its platform files only: the
`bundle-platforms.txt` of each of the nine vendor folders and the shared
`src/nettiller/Templates/TextExtract/bundle-platforms.txt` (§12.6, [converter §4](converter-spec.md#4-the-converter-application-and-the-bundle)), ten files that together list 22
names. The gate therefore runs the fixtures whose **platform folder** (the first directory
below the root) is one of the listed names: 1,168 of the 1,894 (`arista_eos` 103, `cisco_asa` 100, `cisco_ios` 373, `cisco_nxos` 177,
`cisco_xr` 105, `fortinet` 49, `huawei_vrp` 75, `juniper_junos` 42, `linux` 29, `mikrotik_routeros` 81, `paloalto_panos` 31, `vyatta_vyos` 3). The filter is the
folder, not whether the catalog happens to find an entry (the three `cisco_ftd` fixtures are not run, although two of them would
still match a kept entry). The other 726 belong to platforms whose templates the bundle does not keep.

**Where the fixtures are in the repository.** The repository keeps the curated copy of 112 fixtures, all of listed platforms, in
`test/nettiller/Templates/TextExtract/Fixtures/tests` (with the upstream `LICENSE` beside it and a `.gitattributes` that keeps
the files byte for byte); the engine's tests and the adapter's tests both read that one copy, and the refresh script keeps
it up to date (§12.7). The full set of 1,894 fixtures is not kept: the environment variable `NTC_TEMPLATES_TESTS_DIR` names
the `tests` directory of a checkout of the collection at the tag of the bundle (`v9.3.0`), and the tests that need the upstream
fixtures (the 1,168 of listed platforms) are skipped when it is not set.

### 11.2 Gate (a): fixtures reproduce

For every fixture: decode the `.raw` file as UTF-8, open the bundle written by the converter application ([converter §4](converter-spec.md#4-the-converter-application-and-the-bundle)), find the
entry with `TemplateCatalog.Find(platform, command)` (it must exist), build the template set from the converted templates of
the entry (through a `TemplateLibrary` over the bundle, or directly), run `Extract`, and compare with the `.yml`:

- the extraction must succeed;
- the records must **equal** the expected ones (definition in §11.3): same number, same order, and for each record the same
  keys, with the same string or the same list of strings.

All fixtures of the listed platforms (1,168 of the 1,894) must pass, 20 of them through a multi-template entry. Before the bundle
was trimmed to those platforms, the gate was run over all 1,894 fixtures with the whole converted collection, and all of them
passed (32 through a multi-template entry).

**Where it runs.** In the repository, gate (a) is run by two sets of tests. The conformance tests of the engine
(`test/foundation/TextExtract`, namespace `GoldBull.TextExtract.Conformance`) open the nine vendor template folders and run
the engine on them: the build of the test project bakes the full paths of the folders into the assembly as one list separated
by semicolons, a fixture runs against the first folder whose catalog has an entry for its platform and command, and a
template name that two folders hold is an error. The conformance tests of the adapter (`test/nettiller/Templates/TextExtract`,
folder `Conformance`) run the same fixtures through the NetTiller parser (§12.3) over the template packs of the vendor
packages, in a host with the default drivers and `AddDefaultTemplates()`. Each set runs the 112 curated fixtures always and
the 1,168 upstream fixtures of the listed platforms when `NTC_TEMPLATES_TESTS_DIR` is set; in both sets all of them
reproduce the expected records.

The corpus is written in format version 1, which a reader of a later version reads with the same meaning (§2.8), so the gate runs through that reader; typed values and examples
are covered by their own vectors (Appendices D and E) and are not part of the corpus. The vector E.FLIP-1 reads every template of
the bundle once more with its header changed to `textextract 2` and requires the same result.

### 11.3 Equality of records

The gate of §11.2 compares the records of an extraction with the expected records of a fixture by the rules below. Both are
read into one model: a record is an ordered list of cells; a cell is a text or a list of items; an item is a text or *absent*.

**Equality** of two sequences of records:

1. Compare *sequences of records*. Record order is significant; the number of records must match; a result with zero records
   equals only another with zero records. (Empty records, with no content, are never produced by the engine.)
2. A record is a mapping from field name to value. Field names are compared after **lower-casing with the invariant
   culture**; the key sets must be identical. The order of keys is not significant.
3. A value is a *string* or a *list of strings*, and the kind must match: the string `"x"` does not equal the list `["x"]`. A typed
   value is compared by its captured text, so the rule is unchanged.
4. Strings are compared ordinally, character for character. No trimming, no normalization, no case folding.
5. Lists compare item by item in order, with the same length. An *absent* item (a null text) is read as the string `None`: this
   is how the recorded outputs, and the converted templates (`placeholder "None"`), represent it. This mapping is part of the
   definition, not a test-side adjustment.
6. In a template-set result a column may be a list in some records and an empty string in others (rows without a partner,
   §3.11); the comparison follows rules 3 and 5.

### 12.1 The package and its place in the layering

These projects carry the pieces, each in the tier that its path gives it:

| Project | Where | Role |
|---|---|---|
| `TextExtract` | `src/foundation/TextExtract` | The engine, the catalog and the library (§8.1), namespace `GoldBull.TextExtract`. Declares no package and references no other project. |
| `NetTiller.Templates.TextExtract` | `src/nettiller/Templates/TextExtract` | The adapter: a Library project of the NetTiller product. Package id and root namespace `GoldBull.NetTiller.Templates.TextExtract`. References `NetTiller.Core`, the engine and `Microsoft.Extensions.DependencyInjection.Abstractions`. Registers the engine, holds the template providers and the template suggester (§12.9), and embeds no template. Packable. |
| `NetTiller.Drivers.<Vendor>` (nine of the vendor packages) | `src/nettiller/Drivers/<Vendor>` | Arista, Cisco, Fortinet, Huawei, Juniper, Linux, MikroTik, PaloAlto and Vyos. Each embeds the converted templates of its folder `templates` (§12.6) and offers them as template packs; none references the engine or the adapter. |
| `Apps.Cli.TextExtract` | `src/apps/Cli/TextExtract` | The converter application ([converter §4](converter-spec.md#4-the-converter-application-and-the-bundle)) and the importer it applies ([converter §3](converter-spec.md#3-the-importer)), with the commands `convert`, `import`, `lint`, `run`, `schema`, `test`, `suggest` and `lsp` ([converter](../../guide/textextract/cli.md)), namespace `GoldBull.Apps.Cli.TextExtract`. References the engine and the adapter. Runnable, and packed as the .NET tool `textextract` (package `GoldBull.Apps.Cli.TextExtract`). |

The adapter and the vendor packages belong to the **standalone set** of the NetTiller product, the projects under
`src/nettiller` outside its `Workflow` and `DTFx` layers. The architecture rules keep these projects from reaching the
workflow product, the DTFx product, ASP.NET Core or a concrete host. The engine is in the project closure of the adapter
and, declaring no package, adds none to it; the only package that the adapter adds is the dependency-injection abstractions.
A host that wants parsed command output references the adapter and the vendor packages whose templates it wants, and
registers the adapter (§12.2).

The adapter ships no third-party notice, because it embeds nothing of the collection. Each of the nine vendor packages with
templates packs a `THIRD-PARTY-NOTICES.md` that holds the `ntc-templates` section: the converted templates are modified works
under the Apache License 2.0 (§10), and the licence of the original work is embedded with them (§12.6). The Huawei package
packs a second file, `THIRD-PARTY-NOTICES.Oxidized.md`, for a configuration rule and not for a template.

### 12.6 The bundle

The bundle is the converted `ntc-templates` collection, trimmed to the platforms that NetTiller has a driver for, written by
the converter application ([converter §4](converter-spec.md#4-the-converter-application-and-the-bundle)) and
committed to the repository. It is the only copy of the collection that the repository keeps: there are no `*.textfsm` files
in it. It is split by vendor: each of nine folders `src/nettiller/Drivers/<Vendor>/templates` holds the part of one vendor,
and the package `GoldBull.NetTiller.Drivers.<Vendor>` embeds it. The adapter embeds no template. The trim is made by the
converter, never by hand: the refresh script (§12.7) passes it a platform file for each vendor.

| Folder | Platforms in its platform file | Templates | Catalog entries |
|---|---|---|---|
| `Arista` | `arista_eos` | 47 | 47 |
| `Cisco` | `cisco_asa`, `cisco_ios`, `cisco_nxos`, `cisco_xr`; marked `no-templates`: `cisco_ioswlc`, `cisco_xe` | 332 | 326 |
| `Fortinet` | `fortinet` | 20 | 20 |
| `Huawei` | `huawei_vrp`; marked `no-templates`: `huawei_vrpv8` | 38 | 39 |
| `Juniper` | `juniper_junos` | 21 | 21 |
| `Linux` | `linux` | 20 | 20 |
| `MikroTik` | `mikrotik_routeros` | 47 | 47 |
| `PaloAlto` | `paloalto_panos` | 21 | 21 |
| `Vyos` | `brocade_vyos`, `vyatta_vyos`, `vyos` | 3 | 3 |
| All nine | | 549 | 544 |

- **Location and embedding.** Every file of a vendor folder except `.gitattributes` is embedded in the vendor package as a
  resource `templates/<name>`, which the template packs of the package read through `EmbeddedTemplateSource`. The packs,
  their ids and their verbs are in [`nettiller/04b-parsing-templates.md`, template packs](../../guide/nettiller/04b-parsing-templates.md#template-packs).
- **Platform files.** `bundle-platforms.txt` inside each vendor folder lists the template platforms of the drivers of that
  vendor, one per line, with `#` comments; a name for which the collection has no entry is marked `no-templates`
  (`cisco_xe` and `cisco_ioswlc` fall back to `cisco_ios`, and `huawei_vrpv8` to `huawei_vrp`). The shared
  `src/nettiller/Templates/TextExtract/bundle-platforms.txt` lists the platforms of the default driver registry that no
  vendor templates folder serves, all marked: `frr`, `generic`, `generic_termserver`, `nokia_srl`, `terminal_server`. Together the
  ten files list the 22 template platforms of the default driver registry (the union of `DeviceDriver.GetTemplatePlatforms`
  over its device types), 14 of them with entries and 8 marked.
- **What keeps them right.** Tests of the drivers (`test/nettiller/Drivers`) keep each vendor file equal to the template
  platforms of its drivers and all ten together equal to those of the default registry, with no name listed twice. They
  require every listed name to match an entry of its own folder or carry the marker, every catalog entry to be reached by a
  platform of its own folder, no template to be left unreferenced, no entry to name a missing file, and no template or
  platform to be shared by two folders. Tests of the adapter keep the shared file equal to the platforms of the default
  drivers whose package has no templates folder, and require that the adapter embeds no catalog, template or licence file of
  a collection.
- **Contents.** Every folder holds its `*.textextract` templates, the catalog `index.textextract-catalog`, `LICENSE` (the
  upstream licence statement, copied byte for byte), `NTC_TEMPLATES_VERSION` (`v9.3.0`), its platform file and a
  `.gitattributes` with `* -text`, which the converter neither writes nor deletes. A folder with templates that were
  changed by hand also holds their list, `LOCAL_TEMPLATES`
  ([locally changed templates](../nettiller/adding-a-driver.md)). The licence and the version are the same
  in all nine folders. The folders hold 549 templates and 544 entries, about 1.1 MB; the whole collection is 979 templates
  and 970 entries (982 files). Converting the whole collection, as the converter does before it filters, reports 0 errors,
  9 warnings and 66 infos.
- **Platforms without a built-in driver.** The bundle holds no template for a platform that no built-in driver asks for:
  the 430 templates and 426 entries of such platforms are left out by the trim. A host that needs one
  of them adds its templates with `TemplateDirectory`, a provider or a pack of its own (§12.5; a pack serves a platform only
  while a registered device type lists it, §12.4), or converts the platforms it
  needs with the converter application and a platform file of its own ([converter §4](converter-spec.md#4-the-converter-application-and-the-bundle)).
- **Notice header.** Every converted file starts with the change notice of §10: the source file and release, the statement
  that it was converted to the TextExtract syntax and is otherwise unmodified, or what was changed by hand (the second line of a catalog also says that
  the entries of the platforms not in the platform file were removed), the Apache License 2.0 with the address of its
  text, and the pointer to the `LICENSE` file shipped beside the templates.
- **Byte for byte.** The files are kept exactly as the converter writes them (UTF-8 without byte-order mark, LF line ends, a
  final LF); `.gitattributes` switches line-ending conversion off for each folder so that the tests, which compare bytes,
  hold on every platform. A bundle file is never edited by hand: the refresh procedure (§12.7) regenerates the folders, an
  architecture test records a content hash of every vendor folder (its platform file included), and a hand edit would fail
  it.
- **Notices.** `THIRD-PARTY-NOTICES.md` at the repository root has a section for `ntc-templates`, which each of the nine
  vendor packages with templates packs as its `THIRD-PARTY-NOTICES.md`: the build sets the property
  `EmbedsVendoredTemplates` for every project whose `templates` folder holds `NTC_TEMPLATES_VERSION`, and one target packs
  the section for that whole family. The Huawei package also packs `THIRD-PARTY-NOTICES.Oxidized.md`. A further section,
  kept in the repository only, covers the curated fixtures of §11.1. The architecture rule `ThirdPartyNoticeRuleTests` keeps
  the notices file, the packaging targets and the source consistent: every packaged section has exactly one target and
  conversely, a repository-only section has none, the target of a section that a family ships is gated on the family
  property and not on a project name, every vendor folder is listed and read by the conformance test projects, no two
  targets that match one project write the same file, and no committed text line claims to be ported or derived from a
  third-party project without a notice section for it (the TextFSM template format name is not a claim).

### 12.7 Refreshing the bundle

The bundle is upgraded to a new release of the collection with `scripts/pwsh/Sync-NtcTemplates.ps1`, which needs PowerShell
(`pwsh`) and a checkout of the collection at the release tag.

1. **Keep a clone of the release.** Clone the collection at the tag into a directory that stays, with line-ending conversion
   off so that the files are the upstream bytes:

   ```bash
   git -c core.autocrlf=false -c core.eol=lf clone --branch <tag> --depth 1 https://github.com/networktocode/ntc-templates.git <clone>
   ```

2. **Run the script** from the repository root:

   ```bash
   pwsh scripts/pwsh/Sync-NtcTemplates.ps1 -Tag <tag> -SourcePath <clone>
   ```

   Without `-SourcePath` the script makes a shallow clone of its own and removes it when it ends, together with the fixture
   tree that step 3 needs; refresh from a clone that stays.

3. **Rebuild and run the tests** with the environment variable `NTC_TEMPLATES_TESTS_DIR` set to the `tests` directory of the
   clone (the full upstream fixture set, 1,894 fixtures, of which the tests run the 1,168 of the listed platforms), so that the tests that are skipped without it run:

   ```bash
   export NTC_TEMPLATES_TESTS_DIR=<clone>/tests
   dotnet test --project test/foundation/TextExtract/TextExtract.Tests.csproj -c Release -- --filter-namespace GoldBull.TextExtract.Conformance
   dotnet test --project test/nettiller/Templates/TextExtract/NetTiller.Templates.TextExtract.Tests.csproj -c Release
   dotnet test --project test/nettiller/Drivers/NetTiller.Drivers.Tests.csproj -c Release
   dotnet test --project test/nettiller/Drivers/MikroTik/NetTiller.Drivers.MikroTik.Tests.csproj -c Release
   dotnet test --project test/apps/Cli/TextExtract/Apps.Cli.TextExtract.Tests.csproj -c Release
   dotnet test --project test/architecture/Architecture.Tests.csproj -c Release
   ```

   The first two run gate (a) (§11.2) over the engine and over the adapter, and the third checks the vendor folders against
   their drivers and their pinned counts. The fourth holds the converter's own test over the real collection,
   `Collection/RealCollectionTests`: it converts the checkout that the variable names into a temporary directory twice:
   without a platform file, which must convert the whole collection (979 templates) and whose output holds the committed
   folders as its kept part, and with one platform file that joins the lines of the ten platform files of the repository,
   whose templates (those listed in a `LOCAL_TEMPLATES` aside), `LICENSE` and version file must equal those of the nine folders byte for byte and whose catalog must hold
   exactly the entries of their catalogs ([converter §4](converter-spec.md#4-the-converter-application-and-the-bundle)). It is skipped when the variable is not set. Every fixture has to
   pass; there are no waivers (§11). The last compares every vendor folder with its recorded content hash: update the
   entries of `ProductNameAllowList` in the change that refreshes the folders.

What the script does:

- It refuses a `LICENSE` that is not the Apache License 2.0 (the packaged notice states that licence), and a local git clone
  that is not checked out at `-Tag`. It warns when the clone has local changes or a line-ending conversion configured, because
  its files then may not be the upstream bytes, and when the folder has no git metadata, in which case the tag is recorded as
  given.
- It stages the `*.textfsm` templates and the `index` of `ntc_templates/templates`, the upstream `LICENSE` and a
  `NTC_TEMPLATES_VERSION` file that holds the tag, byte for byte, in a temporary directory. That directory is the
  `<source-directory>` of [converter §4](converter-spec.md#4-the-converter-application-and-the-bundle). It is removed when the script ends; no raw copy of the collection is kept in the repository.
- It runs the converter once for each row of its vendor table (nine rows, at the top of the script: the vendor, its platform
  lines and a flag `Moved`, which is set on every row). Each run gets a platform file that the script writes from the row
  into a temporary folder (named `bundle-platforms.txt`, because the notice of the catalog names the file) and an output
  folder of its own: `dotnet run --project src/apps/Cli/TextExtract/Apps.Cli.TextExtract.csproj -c Release -- convert
  <staging> <output> --platforms <file>`.
- It is all-or-nothing across the vendors: nothing is written into `src/nettiller/Drivers/<Vendor>/templates` until every run
  has ended with exit code 0 and every output holds the catalog and a version file with the tag. A template of any platform
  that cannot be converted, and a listed name that no entry of the new release matches and that is not marked
  `no-templates`, stop the script with the converter's report ([converter §4](converter-spec.md#4-the-converter-application-and-the-bundle)) and leave every folder as it was, so no vendor ends up
  on another release than the others. Only the converter's own files (`*.textextract`, the catalog, `LICENSE` and
  `NTC_TEMPLATES_VERSION`) are replaced, so a template that the new release dropped disappears, and `.gitattributes` and the
  committed platform file stay. A copy that is interrupted (an error, Ctrl+C) puts the started folders back from copies made
  first; a hard kill cannot be rolled back, and running the same command again converges.
- It does not write the committed platform files. A test keeps the vendor table of the script equal to them, so a platform
  is added or removed in both.
- A shared run, with the platform file `-PlatformsPath` and the output `-BundlePath`, is made only for rows that are not
  marked `Moved`. There are none, so it is left out; the script then stops if the shared platform file lists a platform
  with templates that no row owns.
- It refreshes the curated fixtures from the same tag, after the bundle was written, so a conversion that fails leaves them as
  they were: every file already under `test/nettiller/Templates/TextExtract/Fixtures/tests` is replaced, byte for byte, by the
  file with the same relative path under the `tests` directory of the clone, and the `LICENSE` beside them by the upstream
  one. The curated set itself does not change: a fixture that the release adds is not picked up. A curated fixture that no
  longer exists at the tag stops the script before anything is written, unless `-DropMissingFixtures` removes it (both files
  of the pair).

The switches of the script:

| Switch | Effect |
|---|---|
| `-SourcePath <clone>` | Use a local clone instead of cloning the tag from GitHub; the clone must be checked out at `-Tag`. |
| `-SkipFixtures` | Convert the templates only; leave the curated fixtures as they are. |
| `-DropMissingFixtures` | Remove the curated fixtures that do not exist at the tag instead of stopping. |
| `-SkipConversion` | Refresh the fixtures only: nothing is staged and the converter is not run. |
| `-DriversPath <dir>` | Write the vendor folders below another root than `src/nettiller/Drivers`, as `<dir>/<Vendor>/templates`. |
| `-MovedVendors <names>` | Treat the named rows as marked `Moved` for this run; every row is marked already. |
| `-BundlePath <dir>` | The output folder of the shared run (default `src/nettiller/Templates/TextExtract/templates`, which does not exist); unused while every row is marked. |
| `-PlatformsPath <file>` | The platform file of the shared run (default `src/nettiller/Templates/TextExtract/bundle-platforms.txt`); while every row is marked it is only checked for platforms with templates that no row owns. |
| `-FixturesPath <dir>` | Use another folder (it holds `tests` and `LICENSE`) than `test/nettiller/Templates/TextExtract/Fixtures` for the curated fixtures. |
| `-DestinationPath <dir>` | Stage into the given folder, which is kept, instead of a temporary one. |
| `-ConverterPath <file>` | A hook for tests: run this executable instead of the converter project. |

`-DriversPath`, `-FixturesPath` and `-DestinationPath` together make a dry run into copies, whose result can be compared with
the working tree before it is applied for real.

A new release changes the counts that name the collection (templates, catalog entries, fixtures, files, diagnostics). They are
in this document ([converter §3.8](converter-spec.md#38-verification-and-determinism), [converter §4](converter-spec.md#4-the-converter-application-and-the-bundle), [converter §5](../../guide/textextract/cli.md#5-the-lint-command), §11, Appendix A and this section) and in what pins them: the converter's
real-collection test (which also pins the tag), the bundle sanity test of the engine's conformance tests, the vendor template
tests of the drivers, the content hashes of the architecture tests and the warning ceilings of the CI lint step (§12.8).

### 12.8 Tests and gates

| Suite | Where | What it checks | Tests |
|---|---|---|---|
| `TextExtract.Tests` | `test/foundation/TextExtract` | The engine, the catalog and library, the semantic and diagnostic vectors, format versions 2 and 3 (typed values, examples and their check, fragments and defaults), trace and drift, strict admission (`StrictAdmissionTests`) and a seeded mutation test of the reader (`RandomTemplateReaderTests`: 2,400 mutants under the default options and 400 under the strict ones), the linter, the editor grammar, and gate (a) over the engine (namespace `GoldBull.TextExtract.Conformance`, §11.2). | 7,584 with the upstream fixtures; 6,417 without |
| `NetTiller.Templates.TextExtract.Tests` | `test/nettiller/Templates/TextExtract` | The adapter: parsing and failures, the typed values of its records and the JSON documents of the structured chain, the providers and packs, registration and start-up validation, consumer extension, the template suggester, the shared platform file, and gate (a) through the adapter. | 2,780 with the upstream fixtures; 1,613 with the curated set only |
| `Apps.Cli.TextExtract.Tests` | `test/apps/Cli/TextExtract` | The converter and its importer: command line, bundle, report, processing order, the importer's conversion rules and diagnostics, the `lint`, `import`, `run`, `schema`, `test`, `suggest` and `lsp` commands, and the real collection (when the variable is set). | 3,454 |
| Architecture rules | `test/architecture` | The standalone set (§12.1), the third-party notices and the content hashes of the vendor folders (§12.6). | n/a |

The counts are those that test discovery lists at the time of writing. The upstream fixtures are one test theory in each of the
first two suites: it lists one placeholder test (skipped) when `NTC_TEMPLATES_TESTS_DIR` is not set, and one test for each of
the 1,168 fixtures when it is set, which is why the two counts of a suite differ by 1,167. The curated fixtures (112) are in
`test/nettiller/Templates/TextExtract/Fixtures`, and the engine's tests and the adapter's tests read that one copy. The vendor
template folders themselves are checked by `NetTiller.Drivers.Tests` (`test/nettiller/Drivers`, §12.6).

**Lint in CI.** After `Apps.Cli.TextExtract.Tests`, the `foundation` test group of the CI workflow runs the `lint` command (the copy of the
converter that the test project carries) over the nine vendor folders, with the ceilings `TX0206=1`, `TX0603=21` and
`TX0604=48`: the number of warnings of each code that those folders have together today, which may be lowered and must not
rise ([converter §5](../../guide/textextract/cli.md#5-the-lint-command)). The step takes the folders as one input, so moving
templates between projects changes the input and not the step.

Gate (a) holds for both the 112 curated fixtures and the 1,168 upstream fixtures of the listed platforms, through the engine and
through the adapter: every one reproduces the expected records.
