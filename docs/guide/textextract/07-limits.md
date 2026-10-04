# TextExtract — Limits

## 7. Limits

Every limit is a property of an options object with the default below. A caller overrides a limit by passing options with a
different value (`options with { MaxLineChars = 1_000_000 }`); a value `<= 0` throws `ArgumentOutOfRangeException`
(naming the property) before any work, so a limit of zero is never valid and the examples use a limit of 1. There are no
configurable ceilings above the type's range; the only fixed bounds are those of §7.5. Defaults are chosen well above the
largest value seen in the whole collection that the converter reads and in its recorded outputs (measured on the converted collection of [converter §4](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#4-the-converter-application-and-the-bundle), before the bundle is trimmed), so that
no template or output of the collection comes near them. Exceeding a limit fails closed: the operation reports a diagnostic and
produces no partial result. The limits on counts (TX0110, TX0205, TX0218, TX0219) and the size of the text (TX0001) also
stop the reader (§6.1.1).

### 7.1 Template limits (`TemplateLimits`, part of `TemplateOptions`)

| Limit | Default | Largest in the whole collection | Diagnostic |
|---|---|---|---|
| `MaxTemplateChars` | 262,144 | 21,117 (a converted template with its notice) | TX0001 |
| `MaxFields` | 512 | 206 | TX0110 |
| `MaxStates` | 64 | 17 | TX0205 |
| `MaxRules` | 4,096 | 229 | TX0218 |
| `MaxRulesPerState` | 1,024 | 186 | TX0219 |
| `MaxPatternChars` (one literal of a rule, field or fragment, decoded: a doubled backtick counts one) | 4,096 | 1,289 | TX0302 |
| `MaxExpandedPatternChars` (the literal with each reference replaced by `(?<NAME>BODY)` or, for a fragment, `(?:BODY)`, without the anchor wrapper; checked for rules, for fragments and for field patterns that reference fragments) | 16,384 | 1,862 | TX0303 |
| `MaxNameChars` (field or state name) | 64 | 48 | TX0103, TX0202 |

### 7.2 Regex timeout (`TemplateOptions.MatchTimeout`)

Default **2 seconds** per match. A valid value is greater than zero and at most 2,147,483,646 milliseconds (the platform's
maximum, a little under 25 days); fractions of a millisecond are accepted, `Timeout.InfiniteTimeSpan` is not. Any other value
makes the method that receives the options throw `ArgumentOutOfRangeException` before any work (§8.4). Applies to the
extractor and the screen of every rule (§4.5). The timeout belongs to the template, fixed when it is read: a caller that needs
two budgets for one template reads it twice. A caller that extracts untrusted-size inputs with fallback rules may lower it.

### 7.3 Extraction limits (`ExtractLimits`, part of `ExtractOptions`)

| Limit | Default | Largest seen | Diagnostic |
|---|---|---|---|
| `MaxInputChars` | 33,554,432 (32 Mi characters) | 199,141 characters | TX1002 |
| `MaxLineChars` | 65,536 | 869 | TX1003 |
| `MaxRecords` | 100,000 | 2,404 | TX1004 |

**Input size.** For `Extract(string)` and `Extract(ReadOnlySpan<char>)` the length of the text, terminators included, is
checked before any line is read: TX1002 with `Line` 0, no line examined. For a `TextReader` the engine keeps a count: every
line adds its length **plus one**, whatever its terminator. A line is refused as soon as it is over what is left of
`MaxInputChars`, not after it was read, and the extraction fails with TX1002 and `Line` = the number of that line, which is
not examined (and not counted in `LinesRead`). The count of a reader is therefore the length of the same text as a string,
less one for each CR LF terminator (the count sees one character for it, the string two), plus one when the text is not empty
and its last line has no terminator. A text of exactly `MaxInputChars` characters without a final line terminator passes as a
string and fails as a reader (E.TX1002.c, E.TX1002.d). A template set of two or more templates over a `TextReader` counts in
the same way while it reads the reader (§3.11).

**Line size.** A reader is read in chunks of at most 4,096 characters and a line is refused as soon as it is over
`MaxLineChars`, so no more than about one limit and one chunk is held in memory for it. The reader may have been consumed up to
4,096 characters past the line that ended reading. When a line is over both limits, it is TX1002 if what is left of
`MaxInputChars` after the one character counted for the terminator is not larger than `MaxLineChars`, and TX1003 otherwise. A
reader that is read line by line (§3.2) is not consumed past that line, but `ReadLine` returns whole lines, so a line of such a
reader is held in memory in full before the limit rejects it.

### 7.4 Catalog limits (`CatalogOptions`)

| Limit | Default | Largest seen | Diagnostic |
|---|---|---|---|
| `MaxCatalogChars` | 2,097,152 | 109,377 (the converted index of the whole collection, with its notice) | TX0001 |
| `MaxEntries` | 20,000 | 970 (the whole collection; the nine catalogs of the bundle keep 544 in all) | TX2016 |
| `MaxPatternChars` | 4,096 | 170 | TX0302 |
| `MatchTimeout` | 2 seconds | | |

### 7.5 Other bounds, and what is not bounded

Fixed by this specification and not configurable:

- Diagnostic text from template authors and input excerpts is cut at 64 characters (§6.1).
- A catalog entry may list at most 16 templates (TX2012).
- A template name has at most 128 characters (TX2012 in a catalog, TX3104 in the importer, TX2014 in the library); the
  longest name in the whole collection has 75.
- Cancellation is observed before the first line and after every 64th line read (§8.9).
- The input of the importer (internal to the converter application, §8.8) is bounded by the limits of its options: a legacy template longer than `Limits.MaxTemplateChars`, or an
  index longer than `CatalogLimits.MaxCatalogChars`, is rejected up front with TX0001.
- The strict admission options (`TemplateOptions.RequireScreens`, `RejectBacktrackingRisk`, §8.4) only refuse templates while
  they are read. They bound no match and are not a sandbox, and the backtracking-risk check is a heuristic over the shape of a
  pattern; the match timeout still bounds each match.

Not bounded by a number, by design:

- The number of diagnostics. Read-time diagnostics are not truncated; their number is bounded by the template size limits. A
  failed extraction reports exactly one error diagnostic, preceded in a failed template set by the warnings of the templates
  that ran before it; a successful one reports at most one TX1010 per template and at most one TX1101 per typed field.
- The cache of a library, which keeps one result per distinct valid template name it was asked for and never evicts (create
  one library per trusted source, and a new one to refresh), and `Find`, which evaluates the entries one after another (no
index is built), at most `MaxEntries` of them, each
  bounded by the catalog timeout. `Parse` and `Find` take no cancellation token: their work is bounded by the
  limits above.
