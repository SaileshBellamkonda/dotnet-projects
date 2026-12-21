# Documentation

How the documentation of this repository is organized, linked and published.

## Layout

| Path | Audience | Published |
|---|---|---|
| `docs/guide/` | people who use the libraries and tools | yes: GitHub Pages |
| `docs/dev/` | contributors and maintainers | no, read in the repository |
| `docs/README.md` | the landing page of the folder in the repository and the index of its pages | no |
| `docs/docfx.json` | the site configuration | n/a |
| `docs/templates/goldbull/` | the site theme, `public/main.css` and `public/main.js`, layered on the `default` and `modern` templates | yes: part of the site |

Nothing else belongs under `docs/`, and the theme folder holds no Markdown. Put a page in `docs/guide/` when somebody who
only uses the packages needs it; put it in `docs/dev/` when it is about working on this repository: internals, design
reasons, tests, CI and standards. A contributor page that receives sections from a guide page takes the guide page's
name (`guide/ui/shell.md` and `dev/ui/shell.md`).

## Links

| From | To | Write |
|---|---|---|
| a guide page | another guide page | a relative link |
| a guide page | anything else: contributor docs, source, samples, tests | the repository path in backticks, not a link: `docs/dev/ci.md` |
| a package read-me | a guide page | the address of the page on the published site: `https://saileshbellamkonda.github.io/dotnet-projects/` and the page path ending in `.html` |
| the root `README.md` and `docs/README.md` | the guide or one of its pages | the published address, as for a package read-me, or a relative link |
| a contributor page or any other file | a guide or contributor page | a relative link |

The published site holds the guide only, so a relative link that leaves `docs/guide/` is broken there, and the guide
names such a file by its path instead. In code comments, scripts and build files name a page by its repository path
(`docs/dev/ci.md`) as well.

## Link labels, icons and prose

Three rules for how a page reads. They apply to the guide, the contributor pages and the read-me files.

### Link labels

The text of a link describes the page it opens, in words that make sense in the sentence around it. Take them from the
heading of the target page and from the sentence the link sits in. A file name or a path is not a label: write
`[the TextExtract guide](textextract/index.md)`, not `[textextract/index.md](textextract/index.md)`. A label may hold a
code span when the page is about that package, type or command, as in ``[`textextract`](index.md)``, but never when the
code span is only the name of the file. A link to a file that is not a page (a props file, a script, a source
file) may carry the bare file name in a code span when the name is the subject, as in a table of build files, but never
the folders in front of it. Rewriting a label leaves the link target alone: path and anchor stay as they were.

After a chapter is split, an old label can name a page the link no longer reaches (a label `04b-...md` on a link that
now points to `04c-...md`). Do not copy the old label. Open the target, read its heading, and write the label from that.

A link to a file of the repository that is not a page of the guide is no link: it is a repository path in backticks, as
[Links](#links) says.

### Icons

A small set of symbols marks status and kind. Each has one meaning, and a page uses the symbol only for that meaning.

| Icon | Meaning | Icon | Meaning |
|---|---|---|---|
| ✅ | Supported, done, available | 💡 | Tip |
| ❌ | Not supported, not available | ℹ️ | Note |
| ⚠️ | Caution, limitation | 🔒 | Security |
| ⚡ | Performance | 🧪 | Preview, experimental |
| 📦 | Package | 🔧 | Configuration |

They may appear in these places and nowhere else:

- Callout blocks use the DocFX alerts (`> [!NOTE]`, `> [!TIP]`, `> [!IMPORTANT]`, `> [!WARNING]`, `> [!CAUTION]`).
  DocFX draws an icon for each, so add none beside them.
- Status and support-matrix cells, always together with the word: `✅ Supported`, `❌ Not supported`. An icon alone
  fails for a reader with a screen reader or without colour vision.
- Labels on index and landing pages, such as the kind of a package in a list.
- The start of a bullet in an overview or a list of features, and of an "at a glance" line.

Never put an icon in a heading (heading texts are public anchors), in link text, in code or in a table of contents. A
page keeps to one icon per concept, and an icon is never repeated as decoration.

### Prose

Write the way a developer writes down what the code does: plain, direct, one fact at a time. These habits read as
machine-written and are left out:

- An em dash (`—`) as a pause. Use a comma, a colon, parentheses or two sentences.
- Shouting words in capitals, such as `CRITICAL`, `MUST NEVER` or `ALWAYS`. Say what is required and why.
- Filler openers: `Note that`, `It is worth noting`, `In order to`. Start with the fact. Likewise `simply`,
  `additionally`, `furthermore`, `moreover`, `robust`, `seamless`, `leverage` and similar words.
- A bold lead-in phrase in Title Case. Use sentence case, and bold only the term itself.
- A blockquote that says `Not covered here` and nothing else. Put the pointer in the sentence where the topic belongs.
- A list item that chains two colons (`- **Term**: what it is: detail`). Use a comma or a full stop for the second.
- A table cell that holds a paragraph. Keep a cell to a short phrase and explain below the table. A reference table
  whose rows each need a full sentence, such as a list of diagnostics, may keep its sentences.

Three exceptions stay as they are, because changing them would change a public anchor or a quotation:

- A heading, and the lines that repeat its text to link to it (a list of contents).
- Text quoted word for word from the XML documentation of the code, in quotation marks and with its source named.
- Code, comments and strings inside code fences and code spans, which show the source as it is.

## Package read-me files

Every packable project has a `README.md` in its folder. The build packs it as the read-me of the package, so it is what
nuget.org and GitHub Packages show: say what the package is for, how to install and register it, and link to its guide
page with its address on the published site (nuget.org resolves no relative link and no image).
`PackageDescriptionRuleTests` and the package content check fail for a package without one.

## The logo

The logo is one abstract mark, two nested upward chevrons in gold on indigo. It was drawn for this repository from plain
polygons: no font, no letters and no animal. The same mark is the site logo and favicon
(`docs/templates/goldbull/public/logo.svg` and `favicon.svg`, wired in `docs/docfx.json`) and, as a 128 by 128 PNG, the
icon of every package (`build/package-icon.png`). Change the mark in all three places together.

`GoldBull.Ui.Shell` does not use it. The shell links a neutral icon of its own, and an application replaces that icon
with `UiShellOptions.FaviconPath`.

Nobody has searched the trademark registers for this mark, and nothing here says it is cleared. Search the registers of
the relevant offices before a release that ships a changed mark.

## Headings and moved sections

Large documents are split by chapter, and every chapter keeps its number: `## 7.` stays `## 7.` on its own page. Prose
references ("section 7.1"), anchors and the code comments that cite section numbers and test-vector ids stay valid that
way. Do not renumber headings, and treat a heading text as a public anchor: rename it only together with every link to it.

A chapter that outgrows its page (about 600 lines) is cut at heading boundaries into pages in the same folder. The page
file names carry the chapter number and a letter in reading order (`04a`, `04b`, ...), so a number is never used twice, and the
`toc.yml` and the chapter list of the folder's `index.md` label each page with the sections it holds (`4.9-4.11`). The
first page of a split chapter keeps the chapter's opening text and a pointer for every heading that moved.
The guide chapters of NetTiller (`docs/guide/nettiller/`) are split this way; the Durable Task pages beside them use
a `-` suffix instead of a letter, as they carry no chapter numbers.

When a section moves from one page to another, the old page keeps a pointer: the identical heading line and one line
with the new place, for example:

```markdown
### 13.6 The standalone integration project (`test/nettiller/Integration/Standalone`)

Contributor material, moved to `docs/dev/nettiller/integration-tiers.md`.
```

From a contributor page, the pointer is `Moved to [page](relative/path.md#anchor).`

## Adding a page

1. Create the page with one `#` title.
2. A guide page: add it to the `toc.yml` of its folder. The site navigation is built from those
   files.
3. A contributor page: add it to the [page index](../README.md).
4. A new product or entry page of the guide: add it to the [page index](../README.md) too.

## Changelog

The changelog is `CHANGELOG.md` at the repository root: one line per release that has notes, newest first, each linking
to the notes of that release in `release-notes/<version>.md`. Both are written on the release branch. The published guide
has no changelog page. When the files are written and what they cover: [Release notes and the changelog](ci.md#release-notes-and-the-changelog).

## Building the site

DocFX is a local tool of the repository:

```bash
dotnet tool restore
dotnet tool run docfx build docs/docfx.json --warningsAsErrors
dotnet tool run docfx serve docs/obj/_site
```

The warnings-as-errors build fails on a broken file link or heading anchor between guide pages.

## Publishing

`.github/workflows/docs.yml` builds the site on every pull request and every push to `main` that touches the docs; a
broken link or anchor fails the build. It deploys to GitHub Pages only when a release is published (the build checks out
the release tag), so the site shows the guide of the latest release and no older version. A stable release always
deploys. A pre-release deploys only while the repository has no stable release, so a later pre-release never replaces
the stable guide. A change to the guide reaches the site with the next release. To publish a tag by hand, run the
workflow from that tag with `workflow_dispatch`: that always deploys, the pre-release rule aside.

The `github-pages` environment has to accept deployments from the tags `v*` (Settings, Environments, Deployment branches
and tags); by default it accepts `main` only, and a release-triggered deploy then fails on the environment rule.

## Checks

The architecture tests (`test/architecture`, `CommittedReferenceRuleTests`) check every tracked file: a relative Markdown
link has to resolve, its `#anchor` included, and any `docs/` page path in any text file, like any published-site address of
a guide page, has to name a tracked page. Neither check follows the `#anchor` of a published-site address, so check those
by hand when a heading changes. See
[Committed-content boundaries](development-process.md#committed-content-boundaries).

## Pages that code depends on

- **`docs/guide/logging.md`**: the help link of every `GBLOG` analyzer diagnostic is the published URL of its
  `## 14. Diagnostics` section, compiled into released packages. Keep the page at that path and the heading as it is. Its
  diagnostics table is also read by tests, which compare each row with the analyzer's descriptions.
- **`docs/guide/ui/design-tokens.md`**: `ShellThemeTests` reads its token tables and compares them with the shell theme.
