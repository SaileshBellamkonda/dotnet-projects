# TextExtract converter: the legacy importer and the bundle writer

> **Scope**: This document specifies the importer that converts the line-oriented template files of the `ntc-templates`
> collection (the legacy format that the TextFSM tool popularized) and the collection's index file into the TextExtract
> languages, and the converter application (`Apps.Cli.TextExtract`) that applies the importer to a whole collection and
> writes the bundle, the converted templates that the NetTiller vendor packages embed. The application also lints, runs and
> tests templates, prints record schemas, suggests templates from samples and serves editor diagnostics, and ships as the .NET
> tool `textextract`. The importer and the application are not part of the `GoldBull.TextExtract` package.
> The engine that reads the converted text, its languages, its diagnostics and its API are specified in [`textextract/index.md`](index.md).

## 1. Purpose and place in the repository

The TextExtract engine reads two languages of its own, the template language and the catalog language ([spec §2](02-template-language.md#2-the-template-language), [spec §8.7](08-public-api.md#87-catalog-and-library)).
The collection that the network automation of this repository was built around, `ntc-templates`, is written in another
format, the line-oriented legacy format. The importer and the converter application bring the collection over:

- The **importer** converts one legacy template, or the collection's index file, into TextExtract text and reports what it
  cannot translate faithfully. It is a set of internal types of the converter application (§2, §3).
- The **converter application** is a console program and a composition root. Its `convert` command applies the importer to
  every file of a collection and writes the **bundle**, the converted collection that the conformance gate and NetTiller use
  (§4). Its `lint` command reads template files with the engine and prints what the engine's linter finds in them (§5). Its
  other commands convert one template of your own (`import`, §6), run a template on an input (`run`, §7), print the JSON Schema
  of its records (`schema`, §8), check a template directory against recorded fixtures (`test`, §9), write a starting template
  from sample outputs (`suggest`, §10) and serve editor diagnostics (`lsp`, §11).

| Piece | Where | Namespace | Distribution |
|---|---|---|---|
| Engine, catalog and library | `src/foundation/TextExtract` | `GoldBull.TextExtract` | The NuGet package `GoldBull.TextExtract` |
| Importer | `src/apps/Cli/TextExtract/Import` | `GoldBull.Apps.Cli.TextExtract.Import` | None: every type is internal to the converter application |
| Converter application | `src/apps/Cli/TextExtract` | `GoldBull.Apps.Cli.TextExtract` | The .NET tool package `GoldBull.Apps.Cli.TextExtract` (command `textextract`) |
| Bundle | `src/nettiller/Drivers/<Vendor>/templates` (nine folders) | Data files, no code | Each folder is embedded in its package `GoldBull.NetTiller.Drivers.<Vendor>` |

What follows from that placement:

- **No library package contains code that reads the legacy format.** The engine reads TextExtract text only ([spec §1.3](01-purpose.md#13-non-goals)). A
  host that wants parsed device output references the engine through the NetTiller adapter and the template packs of the vendor
  packages; nothing at run time calls the importer. The one package that carries the importer is the tool package of the
  application, which a host does not reference. The application references the engine and the NetTiller adapter (for
  `suggest`, §10).
- **The engine is the judge of the output.** The importer parses everything it writes with the engine's public readers
  (§3.8), so a converted file is valid exactly when the engine accepts it.
- **A few engine helpers are shared.** The importer reuses internal helpers of `GoldBull.TextExtract` (the diagnostic bag and
  factory, the name and keyword rules, the pattern-syntax scanner and the text cutter). They stay internal to the engine,
  which makes its internals visible to the converter application ([spec §8.1](08-public-api.md#81-packaging-and-constraints)).
  The list of reserved words ([spec §2.3.8](02-template-language.md#238-reserved-words)) is one of the shared pieces, and format version 2
  added no word to it: `as` was reserved already, and `example`, `input` and `expect` are keywords of the files of version 2
  only. The importer therefore accepts and refuses the same value and state names as before (a legacy value or state named
  `example` still converts), and every file it writes keeps the header `textextract 1` ([spec §2.8](02-template-language.md#28-format-versioning)).
  The linter reports such a name in a converted file as the info TX0606, and the bundle has none.
- **The importer's tests belong to the application.** They live with the converter's own tests in
  `test/apps/Cli/TextExtract` ([spec §12.8](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/spec-internals.md#128-tests-and-gates)).
- **`convert` is built for the `ntc-templates` collection.** It needs the collection's `index` and `LICENSE` and a release
  tag, and it writes the change notice of [spec §10](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/spec-internals.md#10-conversion-change-notice), which names that project, into every file (§4). A legacy template of your own is
  converted with `import` (§6), which writes no notice. Templates are otherwise written in the TextExtract language
  ([spec §12.5](12-nettiller-adapter.md#125-adding-templates-as-a-consumer)).
- **Refreshing the bundle** is done with `scripts/pwsh/Sync-NtcTemplates.ps1`, which stages a collection and runs the
  converter once for each vendor, with a platform file that it writes from its vendor table, so that each vendor folder keeps
  only the platforms of that vendor's drivers (§4, [spec §12.7](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/spec-internals.md#127-refreshing-the-bundle)).

**Installing the tool.** The application is packed as a .NET tool:

```bash
dotnet tool install --global GoldBull.Apps.Cli.TextExtract   # add --prerelease for a release-candidate version
textextract lint --catalog my-templates
```

Installed, the command is `textextract`, followed by one of the commands of this document. The message for a missing or unknown
command word gives the synopses of all commands and says that a published template collection is converted with `convert`, which
keeps its licence notice.

## 2. The importer's entry points

Contributor material, moved to [docs/dev/textextract/converter-spec.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#2-the-importers-entry-points).

## 3. The importer

Contributor material, moved to [docs/dev/textextract/converter-spec.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#3-the-importer).

## 4. The converter application and the bundle

Contributor material, moved to [docs/dev/textextract/converter-spec.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#4-the-converter-application-and-the-bundle).

## 5. The lint command

The `lint` command reads template files with the engine, runs the
linter of [spec §6.6](06-diagnostics.md#66-linter-findings-tx0601-to-tx0609) on every one that reads without error and prints what
reading and the linter found. It is the check that a set of templates, the bundle above all, has no template that fails to read
and keeps the number of its warnings under a ceiling for each code. The command reads files and writes nothing to disk.

**Command line.**

```text
lint (<path>... | --catalog <dir> [<path>...]) [--max-warnings <code>=<count>]...
```

- `--catalog <dir>` (at most once) lints the template files of a template directory, which holds `index.textextract-catalog`,
  and checks the catalog against them. The directory is searched like a path, and its catalog is read too; paths that are given
  are linted as well. A directory without a catalog is a usage error; one without a template file is not, since its missing
  templates are findings. The diagnostics of reading the catalog are reported under the catalog's path. Besides them there are
  three findings of the catalog, which are not codes of the engine and cannot have a ceiling (`--max-warnings` accepts only
  `TX` codes):

  | Code | Severity | Finding |
  |---|---|---|
  | `CAT001` | Warning | A template file of the directory (a file in a subfolder included) that no entry names. |
  | `CAT002` | Error | An entry names a template that the directory does not hold. |
  | `CAT003` | Warning | An entry that is never selected. This is shown conservatively: an earlier entry has the same platform and command patterns, or the entry's patterns are literal text that an earlier entry matches first. |

  A template directory that a host serves is checked this way before it is deployed, including the files that neither the
  host's start-up validation nor a `Reload()` reads ([spec §12.4](12-nettiller-adapter.md#124-template-providers)). Such a run fails
  (exit code 1) for a template file that does not read, whether or not an entry names it, for an error of the catalog and for
  `CAT002`. `CAT001` and `CAT003` are warnings that cannot fail a run: a pipeline that must reject them looks for the codes in
  the output.
- `<path>` is a template file or a directory; at least one is required without `--catalog` and there is no upper bound. Nothing names a folder: the
  caller gives the locations, for example one or more bundle directories. A file is linted whatever its name. A directory is
  searched recursively, hidden entries included, for the files whose name ends with `.textextract` (the comparison is ordinal, so the
  catalog `index.textextract-catalog`, `LICENSE`, `NTC_TEMPLATES_VERSION` and every other file are skipped). Within one directory the
  files are taken in the ordinal order of their path relative to the directory, with `/` as the separator. The paths are processed
  in the order given. A file that is reached more than once (named twice, or named and also inside a directory that is given)
  is linted once, the first time; a link to a file counts as the file it points to, so it is the same template (a file reached through a link to a directory is not
  recognised as the same file, and is linted again). A link to a directory
  that is met inside a directory being searched is not followed, so a link back to a parent cannot make the search loop; a link to a
  directory that a path names is searched like the directory itself. A lone `-` is an ordinary argument; any other argument that starts with `-` and is not
  `--max-warnings` or `--catalog` is an unknown option.
- `--max-warnings <code>=<count>` sets a ceiling: the run fails when the warnings with that code, over all templates, are more than
  `<count>`. It may be given any number of times, for different codes, and may stand anywhere after the command. Its value is the
  next argument, unless that is missing or starts with `--`. `<code>` is a diagnostic code of the engine as written in the
  catalog of [spec §6](06-diagnostics.md#6-diagnostics), for example `TX0604`: upper case, and known to the engine
  (`DiagnosticCodes.GetName`), so that a misspelled code cannot switch a ceiling off without a word. The importer codes `TX3nnn` of
  [spec §6.5](06-diagnostics.md#65-importer-diagnostics-tx3002-to-tx3106) are not known to the engine and are refused: a lint run never produces them. `<count>` is a non-negative integer in decimal digits that fits a 32-bit integer
  (no sign, no blank, no other notation). The text is split at the first `=`. Only warnings count: an info or an error with the code
  does not. The warnings of reading (TX0112 and TX0206, for example) count as well as the findings of the linter. A ceiling for a code that
  is never a warning, an info such as TX0310 or any error code, never applies; when the run reported such a code (and no warning with
  it), standard error says so in a note and the exit code is not changed (below). A code given twice is a usage error.

**What is done for each template.** The file is read as UTF-8 (a byte-order mark stays in the text; the engine skips it) and parsed
with `TextExtractTemplate.Parse` and the default `TemplateOptions`. The diagnostics of reading that are warnings or infos are
findings. When reading finds no error, `TemplateLinter.Lint` adds its findings. The findings of a template are ordered together
by line, then column, then code, and a finding of reading comes before a finding of the linter with the same position and code. The
linter leaves out what reading already reports (the warnings TX0112 and TX0206 and the info TX0310), so printing the findings of the
linter alone would lose them; the command prints both. A failing example of a template of format version 2 is a finding with the code TX1110, TX1111 or
TX1112 ([spec §6.3](06-diagnostics.md#63-run-time-and-example-check-diagnostics-tx1001-to-tx1112)); the command does not
extract anything else.

**Report.** Standard output (UTF-8 without byte-order mark, LF, buffered and written once at the end, so a cancelled run writes none of
it) holds, in this order:

1. one line for each finding, the templates in the order of processing and, within a template, by line, column and code:

   ```text
   <path>:<line>:<column>: <Severity> <code>: <message>
   ```

   `<path>` is the path as the command line gave it, followed for a file found in a directory by the relative path inside the directory
   (so `bundle` and `a.textextract` give `bundle/a.textextract` with the separator of the platform); control characters in it and in the
   message are shown as `?`. `<Severity>` is `Info` or `Warning`. The position is always printed, also when the finding has none
   (`0:0`, as for `CAT001`), unlike `Diagnostic.ToString()`. A finding about a state or a field has the position of its name
   ([spec §6.6](06-diagnostics.md#66-linter-findings-tx0601-to-tx0609));
2. one line for each code and severity that occurred, in the ordinal order of the code and then of the severity, with the number of
   diagnostics, errors included: `<code> <Severity> <count>`;
3. the summary, the last line: `linted <T> templates; <X> errors, <Y> warnings, <Z> infos.`, where `<T>` is the number of
   templates that read without error and were linted, `<X>`, `<Y>` and `<Z>` the numbers of diagnostics of each severity, and `<X>`
   includes the files that could not be read.

Standard error holds, in this order: one line for each error, in the order of processing, then one line for each ceiling that is
exceeded, in the ordinal order of the code, then one note for each ceiling that never applies, in the ordinal order of the code. An error of reading a template is a diagnostic of severity error, printed in the format of
item 1 with `Error` as the severity (`<path>:1:1: Error TX0002: ...`); an error of reading a file (it cannot be read, or is not valid
UTF-8) is `error: cannot read '<path>': <reason>` or `error: '<path>' is not valid UTF-8`. A template with an error is not linted, but
the warnings and infos that reading gave for it are findings, and the other templates are processed as usual. An exceeded ceiling is
`error: ceiling exceeded for <code>: <found> warnings, at most <count> allowed`. A ceiling that never applies, because the run reported
its code only as an info or an error, is
`note: the ceiling for <code> does not apply: this run reported the code as <Severity>, and only warnings count` (`<Severity>` is `Info`
or `Error`, or `Info and Error` when the run reported both); a code that the run did not report at all gets no note, since a clean set of templates cannot be told from a code that is never a
warning.

**Exit code.** 0 when no template or file had an error and no ceiling is exceeded, whatever the number of warnings and infos: warnings
do not fail a run unless a ceiling says so. 1 when at least one file could not be read or at least one template has an error. 3 when
no error occurred and at least one ceiling is exceeded; an error wins over a ceiling for the exit code, and the ceiling lines are
printed anyway. 2 for a usage error, with one line on standard error and nothing on standard output. 130 when the run is interrupted
(Ctrl+C): the token is observed before each template and passed to the linter, and the run ends with `error: cancelled` on standard
error and nothing on standard output.

A usage error is reported by the first of these checks that fails: (1) the command line (a missing or unknown command word, an unknown
option, a missing value or a value that is not `<code>=<count>`, a code that is not a known code, a code given twice, `--catalog`
given twice, no path and no catalog); (2) the catalog directory, when given: it exists and holds a catalog; (3) each
path in the order given: it exists, and a directory (with each directory below it that is not a link) can be listed, the message naming
the one that cannot, and holds at least one file that ends with `.textextract` (a mistyped location must not pass as a clean run). The same arguments and files give the same report.

For the repository's bundle (`lint` with the nine vendor folders as its paths) the exit code is 0 and the summary reads
`linted 549 templates; 0 errors, 70 warnings, 73 infos.`: the warnings are TX0206 (1), TX0603 (21) and TX0604 (48), and the
infos are TX0310 (49), the rules that run on the backtracking engine alone, TX0607 (17) and TX0608 (7). The count of warnings per code is the number that
a ceiling for the code is set from.

**In CI.** The step `Lint the bundled TextExtract templates` of the `test-foundation` job runs the command after the tests of the converter,
with the copy of the converter application that the test project carries. It lints the locations of the environment variable
`TEXTEXTRACT_BUNDLE_LOCATIONS` (one or more paths separated by blanks; today the nine vendor folders) with the ceilings
`--max-warnings TX0206=1 --max-warnings TX0603=21 --max-warnings TX0604=48`. The locations are an input of the step: when templates
move to another project, the list changes and the step does not. A ceiling is the number of warnings of its code that the
folders together have today; it may be lowered and must not rise, so a change that adds a warning of one of the three codes makes
the step exit 3. TX0310, TX0607 and TX0608 are infos and have no ceiling.

---

## 6. The import command

`import` converts one legacy template of your own. It writes no third-party notice, keeps the comments of the file, and the
licence duties of that file stay with its user. For a published template collection use `convert` (§4), which keeps the
licence notice.

```text
import <template.textfsm> <output.textextract>
```

There are no options. The checks are made in this order: the command line; the input (it exists, is not a directory, which has
its own message, can be read and is valid UTF-8); the output, which must not exist yet. The output directory is not created and
nothing is overwritten. A file that cannot be written whole is deleted.

The report has the form of `convert`'s: the diagnostics, each under the legacy file's name or, for the verification parse, the
output file's name, then `converted <T> templates and <E> index entries; ...` (here `converted 1 templates and 0 index
entries; ...` on success). The exit code is 0 when the template was converted and written, 1 when the conversion has errors
(nothing is written), 2 for a usage error and 130 when the run is interrupted, also when the template has errors and the
interrupt is seen at the conversion.

---

## 7. The run command

`run` extracts the records of one input with a template or with a catalog entry of a template directory.

```text
run (<template> | --catalog <dir> --platform <platform> --command <command>) <input|-> [--format json|csv] [--stats] [--trace] [--strict-types]
```

- `<template>` is a template file. With `--catalog`, the directory holds `index.textextract-catalog` and the template files, and
  the entry that matches the platform and the command is used (its set when it names several templates).
- `<input|->` is a file, or `-` for standard input, read as UTF-8; a leading byte-order mark is skipped. One input per run.
- `--format` is `json` (the default) or `csv`. `--stats` adds the counters of the run, `--trace` the per-line trace
  ([spec §3.10](03-semantics.md#310-the-result)), and `--strict-types` fails the run on a text that is not valid for its type.
  **A trace holds the text of the input**; handle it like the input.

**JSON** (indented, LF) is one object with `records`, `diagnostics`, and `statistics` and `trace` when asked for. A record has one
member for each column, under the declared name. An `int`, `uint`, `bytes` or `decimal` cell is a number, a `bool` a Boolean,
every other typed cell its canonical text, a `collect` column an array of strings, and a column without a type its text. A typed
cell that is empty or whose text is not valid for its type has no member. A diagnostic has `code`, `severity`, `line`, `column`,
`message` and, when it has one, `source`.

**CSV** has a header line of column names and one line for each record, with LF line ends and RFC 4180 quoting; the items of a
list are joined by LF inside a quoted cell, and a typed cell without a typed value is empty. The records go to standard output
only when the run succeeded. The diagnostics go to standard error, one per line as
`<file>:<line>:<column>: <Severity> <code>: <message>`, and `--stats` and `--trace` go to standard error as JSON.

A spreadsheet can run a cell as a formula, and the cells hold the text of a device. So the CSV
writes a cell that starts with `=`, `+`, `-`, `@`, a tab or a carriage return with a leading single quote (`'`), inside the usual
quoting. A list cell gets one quote, decided by its first item. The header line follows the same rule. Signed numbers stay
numbers: a typed value of an `int` or a `decimal` column is written unchanged. Every other cell is guarded, whether its column
has no type or another type. A program that reads the CSV must strip a leading quote from a text cell when one of those
characters follows it, and only then: a quote before anything else is part of the text. A text that itself starts with a quote
and one of those characters cannot be told apart, so read the JSON form, which adds nothing, when the exact text matters.

The exit code is 0 when the extraction succeeded, 1 when the template, the catalog or the set of the entry has errors or the
extraction failed, 2 for a usage error (a missing or unreadable file, an input that is not valid UTF-8, a catalog directory
without a catalog, no entry for the platform and command) and 130 when the run is interrupted.

---

## 8. The schema command

```text
schema (<template> | --catalog <dir> --platform <platform> --command <command>)
```

`schema` prints the JSON Schema (draft 2020-12) of one record of the template or the entry, as `run` writes it: an object with
`additionalProperties` `false` and one property for each column. A list is an array of strings; `int`, `uint` and `bytes` are
integers (`uint` and `bytes` with a minimum of 0); `decimal` is a number; `bool` a Boolean; every other column a string. Only
the columns without a type and the lists are `required`, since a typed cell may be absent. The diagnostics of reading go to
standard error. The exit code is 0, 1 when the template has errors (nothing is printed), 2 for a usage error and 130 when the
run is interrupted.

---

## 9. The test command

`test` checks a template directory against recorded fixtures.

```text
test <bundle-dir> <fixtures-dir>
```

The bundle directory holds `index.textextract-catalog` and the template files. A fixture is a pair of files below
`<platform>/<command with _ for spaces>/`: `<case>.raw`, the output, and `<case>.json`, the array of records that `run` prints
for it. For each case the entry that matches the platform and the command is run on the input and the records are compared:
the same keys in any order, the same items in the same order, equal strings (their escapes are free) and numbers spelled the
same. Each failing case is one line, `<platform>/<command>/<case>: <reason>`, and the last line is
`tested <N> cases; <M> failed.`

The exit code is 0 when every case passed, 1 when a case failed or the catalog has errors, 2 for a usage error (a missing
directory, no catalog, no fixture, a template file that cannot be read) and 130 when the run is interrupted.

---

## 10. The suggest command

```text
suggest <sample>... [--no-types] [--output <file>]
```

`suggest` writes a starting template from 1 to 16 sample outputs of one command with the suggester of the NetTiller adapter
([`nettiller/04b-parsing-templates.md`](../nettiller/04c-parsing-matching-and-results.md#suggesting-a-template-from-a-sample-templatesuggester)), which also lists its limits; review the
template before you keep it. A sample is a UTF-8 file of at most 262,144 characters; a leading byte-order mark is not part of
it. `--no-types` writes a template of format version 1 with text columns only. The template goes to standard output, or to
`--output`, which is never written over. The diagnostics go to standard error, with
`note: the template does not extract every sample` when it applies. The exit code is 0 when every sample is extracted, 1
otherwise, 2 for a usage error and 130 when the run is interrupted. A "yes" is not proof that nothing was left out.

---

## 11. The lsp command

```text
lsp [--stdio]
```

`lsp` is a language server for template and catalog files over standard input and output; editors may name the transport with
`--stdio`, which changes nothing. It offers diagnostics only: no completion, hover or other feature, and the repository ships
no editor extension.

- Requests: `initialize` and `shutdown`. Notifications: `exit`, `textDocument/didOpen`, `didChange` (full-text synchronisation
  only) and `didClose`, which publishes an empty list. Other notifications are ignored.
- For each opened or changed document it publishes `textDocument/publishDiagnostics`. A document whose URI ends with
  `.textextract-catalog` gets the diagnostics of reading the catalog; every other document is read as a template and, when it
  reads without error, linted ([spec §6.6](06-diagnostics.md#66-linter-findings-tx0601-to-tx0609)). A diagnostic has the source
  `textextract`, its code and message, severity 1, 2 or 3 for error, warning and info, and a range from the engine's line and
  column (clamped to the text) to the end of the line.
- A message is at most 8 MiB. The errors are -32700 (a header without a usable length, invalid UTF-8 or JSON), -32600 (an
  invalid request, a message over the limit, a second `initialize`, a request after `shutdown`), -32601 (a method that is not
  supported) and -32002 (a request before `initialize`).
- The exit code is 0 when `exit` follows `shutdown`, 1 when the session ends otherwise (`exit` without `shutdown`, the end of
  the input or a stream that fails), 2 for a usage error and 130 when the server is interrupted.
