---
paths:
  - "docs/**/*.md"
description: Documentation rules — full standard lives in docs/dev/documentation.md
---

# Docs rules (files: `docs/**/*.md`)

Authoritative source is [`docs/dev/documentation.md`](../../docs/dev/documentation.md) — do not restate it here.

Load-bearing checklist:

- **Guide or dev** — `docs/guide/` is published and for users of the packages; `docs/dev/` is for contributors.
- **Links** — guide → guide relative; guide → anything outside `docs/guide/` the repository path in backticks; package
  read-me, root `README.md` and `docs/README.md` → guide the published-site address; everywhere else, release notes
  included, relative. Never the repository's own GitHub address. Anchors of a published-site address are checked by nothing: check them by hand.
- **Moved sections** — the old page keeps the identical heading and one line linking the new place.
- **Numbered headings** — never renumber; rename a heading only together with every link and anchor to it.
- **Navigation** — new guide page → its folder's `toc.yml` (site navigation); new dev page →
  `docs/README.md`.
- **Code depends on two pages** — `docs/guide/logging.md` (path and `## 14. Diagnostics`, with its table) and
  `docs/guide/ui/design-tokens.md` (token tables).
- **Verify** — `CommittedReferenceRuleTests` and `dotnet tool run docfx build docs/docfx.json --warningsAsErrors`.
