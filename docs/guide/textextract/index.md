# TextExtract: declarative text-to-records extraction

> **Scope**: This document is the complete specification of the `TextExtract` engine (`GoldBull.TextExtract`), its template
> language (format versions 1, 2 and 3), its public API and its diagnostics, the conformance procedure, and an account of how the
> repository uses the engine in NetTiller (§12). The importer that converts the line-oriented template files of the
> `ntc-templates` collection into that language, and the converter application that applies it to the whole collection, are
> not part of the engine or of its package: they are specified in [`textextract/cli.md`](cli.md). This document is written to
> be implemented from, and tested against, without access to any other parser.

## Chapters

- [1. Purpose and scope](01-purpose.md)
- [2. Template language](02-template-language.md)
- [3. Semantics](03-semantics.md)
- [4. Regular expressions](04-regular-expressions.md)
- [5. Typed values](05-typed-values.md)
- [6. Diagnostics](06-diagnostics.md)
- [7. Limits](07-limits.md)
- [8. Public API](08-public-api.md)
- [12. NetTiller adapter](12-nettiller-adapter.md)
- [Sample template](sample-template.md)
- [Command-line tool](cli.md)

## 9. The importer and the converter application

Contributor material, moved to [docs/dev/textextract/spec-internals.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/spec-internals.md#9-the-importer-and-the-converter-application).

## 10. Conversion change notice

Contributor material, moved to [docs/dev/textextract/spec-internals.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/spec-internals.md#10-conversion-change-notice).

## 11. Conformance

Contributor material, moved to [docs/dev/textextract/spec-internals.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/spec-internals.md#11-conformance).

## Appendix A: coverage checklist of the bundled collection

Contributor material, moved to [docs/dev/textextract/conformance-appendix-a.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/conformance-appendix-a.md#appendix-a-coverage-checklist-of-the-bundled-collection).

## Appendix C: design decisions

Contributor material, moved to [docs/dev/textextract/design-decisions.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/design-decisions.md#appendix-c-design-decisions).

## Appendix D: semantic test vectors

Contributor material, moved to [docs/dev/textextract/test-vectors.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/test-vectors.md#appendix-d-semantic-test-vectors).

## Appendix E: diagnostic test vectors

Contributor material, moved to [docs/dev/textextract/test-vectors.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/textextract/test-vectors.md#appendix-e-diagnostic-test-vectors).

## References

Public documentation consulted for this design (no source code of any template engine was used):

- .NET regular expressions: options and the non-backtracking engine
  (https://learn.microsoft.com/en-us/dotnet/standard/base-types/regular-expression-options),
  source generators (https://learn.microsoft.com/en-us/dotnet/standard/base-types/regular-expression-source-generators),
  best practices and backtracking
  (https://learn.microsoft.com/en-us/dotnet/standard/base-types/best-practices-regex,
  https://learn.microsoft.com/en-us/dotnet/standard/base-types/backtracking-in-regular-expressions),
  the `Regex` class (https://learn.microsoft.com/en-us/dotnet/api/system.text.regularexpressions.regex), and the
  .NET 7 regex improvements (https://devblogs.microsoft.com/dotnet/regular-expression-improvements-in-dotnet-7/).
- Python `re` (the dialect of the legacy patterns): https://docs.python.org/3/library/re.html
- The `ntc-templates` collection, its index and its test layout: https://github.com/networktocode/ntc-templates and
  https://ntc-templates.readthedocs.io/en/latest/
- The Apache License, Version 2.0: https://www.apache.org/licenses/LICENSE-2.0
- The text forms of the typed values (§5.1): IP Version 6 Addressing Architecture, RFC 4291 section 2.2
  (https://www.rfc-editor.org/rfc/rfc4291#section-2.2), A Recommendation for IPv6 Address Text Representation, RFC 5952
  (https://www.rfc-editor.org/rfc/rfc5952), and the standard TimeSpan format strings, the "c" format
  (https://learn.microsoft.com/en-us/dotnet/standard/base-types/standard-timespan-format-strings).
