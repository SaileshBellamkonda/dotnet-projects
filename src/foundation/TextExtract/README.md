# GoldBull.TextExtract

Turns semi-structured text, such as the output of a network device command, into records. You describe the lines in a
small template language, kept as data, instead of writing parsing code. The engine has no third-party dependencies,
is marked AOT-compatible and reports problems as numbered diagnostics.

## Install

```bash
dotnet add package GoldBull.TextExtract
```

## Usage

```csharp
using GoldBull.TextExtract;

TextExtractTemplate template = TextExtractTemplate.ParseOrThrow("""
    textextract 1

    field NAME   `\S+`      required
    field STATUS `up|down`

    state Start
      match `{{NAME}}\s+{{STATUS}}` then emit
    """);

ExtractResult result = template.Extract("Gi1 up\nGi2 down");

foreach (ExtractRecord record in result.Records)
{
    Console.WriteLine($"{record["NAME"]} {record["STATUS"]}");
}
```

`Extract` does not throw for bad data: check `result.Succeeded` and `result.Diagnostics`. `TextExtractTemplate.Parse`
returns the diagnostics of a template instead of throwing. `Extract` also reads from a `TextReader`.

`TemplateSet` joins the records of several templates on their key fields, and `TemplateCatalog` with `TemplateLibrary`
picks a template by platform and command.

## What you also need

- The command-line tool `GoldBull.Apps.Cli.TextExtract` to lint, run and test templates.
- For NetTiller device output, `GoldBull.NetTiller.Templates.TextExtract`.

## Documentation

- [TextExtract overview](https://saileshbellamkonda.github.io/dotnet-projects/textextract/index.html)
- [Template language](https://saileshbellamkonda.github.io/dotnet-projects/textextract/02a-template-language.html)
- [Public API](https://saileshbellamkonda.github.io/dotnet-projects/textextract/08a-public-api.html)
