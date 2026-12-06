# GoldBull.Apps.Cli.TextExtract

The `textextract` command-line tool for authors of TextExtract templates: run a template against saved output, lint a
template directory, check it against recorded fixtures, get a starting template from sample output, and import a legacy
TextFSM template.

## Install

```bash
dotnet tool install --global GoldBull.Apps.Cli.TextExtract
```

The command is `textextract`.

## Usage

```bash
# Run one template against a file (or - for standard input)
textextract run interfaces.textextract output.txt --format csv

# Lint a template directory and its catalog
textextract lint --catalog my-templates

# Write a starting template from sample outputs, then review it
textextract suggest sample1.txt sample2.txt --output show_thing.textextract

# Convert one legacy template of your own
textextract import old.textfsm new.textextract
```

## Commands

| Command | Does |
|---|---|
| `run` | Extracts records from one input as JSON or CSV |
| `lint` | Reports errors and warnings of templates and catalogs |
| `test` | Checks a template directory against recorded fixtures |
| `schema` | Prints the JSON Schema of a template's records |
| `suggest` | Writes a starting template from sample outputs |
| `import` | Converts one legacy TextFSM template |
| `convert` | Converts a published template collection into a bundle, keeping its license notice |
| `lsp` | Language server that gives editors diagnostics for template and catalog files |

## What you also need

The .NET 10 runtime or SDK. To use templates in your own application, add the `GoldBull.TextExtract` package.

## Documentation

- [Command reference](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/textextract/cli.md)
- [TextExtract overview](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/textextract/index.md)
