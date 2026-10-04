# TextExtract — Purpose and scope

## 1. Purpose, scope and non-goals

### 1.1 Why an independent engine

Contributor material, moved to [docs/dev/textextract/spec-internals.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/spec-internals.md#11-why-an-independent-engine).

### 1.2 Scope

- The template language (§2) and its execution semantics (§3).
- The regex dialect and the matching strategy (§4).
- Diagnostics (§6), limits (§7) and the public .NET API (§8).
- Template sets (several templates run over the same text and joined on key fields, §3.11) and the catalog that selects a
  template set from a platform name and a command (§8.7).
- The conversion change notice that the converter application writes into every converted file (§10). The importer for the
  legacy template file format, the converter application and the contract of the bundle it writes are specified in a
  document of their own, [`textextract/cli.md`](cli.md); they are not part of the `GoldBull.TextExtract` package (§8.8).
- The conformance procedure that proves that the engine reproduces the recorded outputs from the converted collection (§11).
- The NetTiller adapter that makes the engine available to a host, the template packs of the NetTiller vendor packages that
  ship the converted collection, the ways in which a consumer adds templates, and the procedure that refreshes the
  converted templates (§12).

### 1.3 Non-goals

- **No code in templates.** No expressions, macros, scripts or callbacks. A `fragment` of version 3 is a named piece of
  pattern text, not code: it takes no parameters and captures nothing (§2.6).
- **Typed values are opt-in (§5).** A template of format version 1 yields strings and lists of strings only. A template of
  version 2 or 3 may declare the type of a scalar field, and only a field that declares one is converted; nothing else changes.
- **No nested or hierarchical output.** The result is a flat list of records.
- **No streaming of records.** Back-filling (§3.7) rewrites rows that were already produced, so records are final only
  when an extraction ends.
- **No include or inheritance mechanism, no per-template regex flags, no learning or diffing of outputs.** The engine learns
  nothing and compares no outputs. The `TemplateSuggester` of the NetTiller adapter (§12.9) only writes a starting template from
  recorded output by fixed rules, for a person to review; it trains nothing and changes no template at run time.
- **No typed lists, no enumerations, no user-defined types.** Only a scalar field can be typed, and only with one of the types
  of §5.1 (eight in version 2, eleven in version 3). The engine returns .NET values and writes no JSON.
- **No input/output in the core.** Callers decode bytes and pass text; template and catalog sources are supplied as text.
- **The package does not read the legacy file format.** The engine reads the TextExtract languages only. The importer that
  converts the legacy format is internal to the converter application ([converter §3](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#3-the-importer)) and is not part of the package (§8.8).
- **Not a sandbox for hostile templates.** Patterns are regular expressions evaluated by the platform engine. Limits,
  timeouts and linear-time screening (§4.3) contain accidents; templates should still come from trusted authors. The opt-in
  strict admission options of §8.4 (`RequireScreens`, `RejectBacktrackingRisk`) refuse some risky templates when they are read;
  they are not a sandbox either, and the backtracking-risk check is a heuristic over the shape of a pattern.

### 1.4 Glossary

| Term | Meaning |
|---|---|
| **Input** | The text to analyse. It is split into **lines** (§3.2). |
| **Template** | A parsed, validated, immutable description: fields, states, rules and one end-of-input policy. |
| **Field** | A named column of the output. Declared once, with a pattern fragment and options. |
| **State** | A named group of rules. Exactly one state is current while lines are read. |
| **Rule** | A pattern plus optional actions. The pattern is tried against the start of each line. |
| **Cell** | The current content of one field: a text, or a list of texts for a `collect` field. |
| **Pending record** | The cells of all fields while a record is being assembled. |
| **Record** | An emitted row: one value per field, in field declaration order. |
| **Template set** | Several templates run over the same text; their records are joined on key fields. |
| **Catalog** | An ordered list of entries mapping a platform pattern and a command pattern to template names. |
| **Library** | A catalog plus a source of template text; it compiles templates lazily and caches them. |
| **Bundle** | The converted collection written by the converter application: the converted templates, the converted index as a catalog, and the copied `LICENSE` and version files ([converter §4](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/converter-spec.md#4-the-converter-application-and-the-bundle)). The repository keeps it split by vendor into nine folders `src/nettiller/Drivers/<Vendor>/templates` (§12.6); "the bundle" of the repository means those folders taken together. |
| **Format version** | The number in the header of a template (`textextract 1`, `textextract 2`, `textextract 3`) or of a catalog (`catalog 1`); §2.8. |
| **Typed value** | The conversion of the text that a field of a template of version 2 or 3 captured into an integer, a Boolean, an address, a duration, a byte count or, in version 3, a decimal number or a network prefix, when the field declares a type; §5. |
| **Example** | An input and the records it must produce, written at the end of a template of version 2 or 3 and checked on request; it takes no part in extraction; §2.5.5. |
| **Fragment** | A named piece of pattern text declared in a template of version 3 and inserted with `{{@NAME}}`; §2.6. |
