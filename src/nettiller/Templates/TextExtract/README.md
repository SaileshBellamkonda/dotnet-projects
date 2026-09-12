# GoldBull.NetTiller.Templates.TextExtract

Turns the text a device prints into records. It runs TextExtract templates from the vendor template packs, from a
directory of your own or from your own providers.

## Install

```shell
dotnet add package GoldBull.NetTiller.Templates.TextExtract
```

## Usage

```csharp
builder.Services
    .AddNetTiller("NetTiller")
    .ConfigureDrivers(static drivers => drivers.AddCiscoIosDriver())
    .UseSshProtocol("NetTiller:Ssh")
    .UseTextExtractTemplates(
        static templates => templates.AddCiscoIosTemplates(),                   // template pack of the vendor package
        static options => options.TemplateDirectory = "/etc/nettiller/templates");  // optional, consulted first
```

```csharp
CommandResult result = await client.SendCommandAsync(
    target, "show ip interface brief", new CommandOptions { ParseOutput = true }, cancellationToken);

IReadOnlyList<ParsedRecord>? rows = result.Parsed;   // when null, result.ParseError says why
```

This package contains no templates. Without a pack, a directory or a provider, no output is parsed.
`AddTemplateProvider` adds a provider of your own (`ITextExtractTemplateProvider`).

## You also need

- `GoldBull.NetTiller.Core` and `GoldBull.TextExtract` (installed as dependencies).
- For the shipped templates: the vendor driver packages, or `GoldBull.NetTiller.Drivers`. Frr and Nokia have none.

## Documentation

[Parsing guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/04b-parsing.md)
