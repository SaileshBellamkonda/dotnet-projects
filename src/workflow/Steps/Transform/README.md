# GoldBull.Workflow.Steps.Transform

Workflow steps that work on CSV, XML and JSON data: `Transform/Parse`, `Transform/Format`, `Transform/Convert`,
`Transform/Map` and `Transform/Template`.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Transform
```

## Usage

```csharp
using GoldBull.Workflow.Steps.Transform;

builder.Services.Configure<TransformStepOptions>(options => options.AllowedRoots.Add("/srv/workflow-data"));
builder.Services.AddWorkflowWorker(worker => worker.AddTransformSteps());
```

`AllowedRoots` holds the folders that the steps may read from and write to. With none, every local path is refused.
`MaxInputBytes` (1,048,576) limits what a step reads and `MaxOutputBytes` (262,144) what it returns or writes. A step
that would pass a limit fails and writes nothing. A step failure never quotes the data.

## Steps

| Step | Input | Result |
|------|-------|--------|
| `Transform/Parse` | `Format`, `Source`, `Csv?`, `Select?` | `Value`, `Count` |
| `Transform/Format` | `Format`, `Value`, `Csv?`, `XmlRootName?`, `Indented`, `DestinationPath?` | `Text` or `LocalPath`, `ByteCount` |
| `Transform/Convert` | `From`, `To`, `Source`, `Csv?`, `XmlRootName?`, `DestinationPath?` | `Text` or `LocalPath`, `ByteCount` |
| `Transform/Map` | `Input`, `Expression` | `Value` |
| `Transform/Template` | `Template`, `Data`, `Escaping` | `Text` |

`Source` holds either the text or the path of a file. `DestinationPath` replaces a file that exists. `Select`,
`Expression` and the template placeholders are [JMESPath](https://jmespath.org/specification.html) expressions, run
with the limits of the engine.

## CSV

`Csv` sets `Delimiter` (`,`), `HasHeader` (true), `Trim` (false) and `EscapeFormulas` (true).

- With a header each row is an object, otherwise an array. All cells are read as text.
- Writing needs an array of objects or an array of arrays, with plain values in the cells.
- With `EscapeFormulas`, text that starts like a spreadsheet formula gets an apostrophe. That includes the `@name`
  columns that come from XML attributes. Numbers are left as they are.
- A header repeats in every row object, so a table is refused when its names and values come to more than eight times
  `MaxInputBytes`.

## XML

Attributes are `@name`, text beside attributes or elements is `#text`, and repeated elements are an array. A document
type definition is refused, nothing outside the source is read, and elements may be nested 32 deep.

- Writing needs one root: `XmlRootName`, or a value that is an object with one member.
- An array below `XmlRootName` gives one `item` element for each item. CSV and JSON arrays need the name for this.
- `Convert` turns XML into CSV only when the root holds one repeated element and nothing else, not even an attribute or
  a namespace declaration. Each occurrence is a row.

## Templates

A template is text with `{{ expression }}` placeholders. There are no loops, conditions or code, and a value is never
read as a template again. Text values are inserted without quotes, other values as compact JSON, and a missing or null
value as nothing. Write `{{ '{{' }}` for two braces in the output. A template may hold 1,000 different placeholders.

`Escaping` applies to the values, not to the template:

| Escaping | Use for |
|----------|---------|
| `None` | Plain text. Do not use it for markup, JSON or addresses built from untrusted data. |
| `Html` | HTML text and quoted attribute values. Not unquoted attributes, scripts or styles. |
| `Json` | The inside of a JSON string; the template supplies the quotes. |
| `Url` | One component of a URL. Dots are not encoded, so check a value that becomes a whole path segment. |

## Guide

[Transforming data in a workflow](https://saileshbellamkonda.github.io/dotnet-projects/workflow/transform.html)
