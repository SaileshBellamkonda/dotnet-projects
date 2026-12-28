# Transforming data in a workflow

> **Scope**: the five `Transform` steps of `GoldBull.Workflow.Steps.Transform`, which read, write and reshape CSV, XML and
> JSON data.

| Step | What it does | Result |
|---|---|---|
| `Transform/Parse` | Reads CSV, XML or JSON into a JSON value | `Value`, `Count` |
| `Transform/Format` | Writes a JSON value as CSV, XML or JSON | `Text` or `LocalPath`, `ByteCount` |
| `Transform/Convert` | Converts CSV, XML or JSON to another of these formats | `Text` or `LocalPath`, `ByteCount` |
| `Transform/Map` | Reshapes a JSON value with a JMESPath expression | `Value` |
| `Transform/Template` | Puts values of a JSON value into a text template | `Text` |

## 1. Set up

```bash
dotnet add package GoldBull.Workflow.Steps.Transform
```

```csharp
builder.Services.Configure<TransformStepOptions>(options => options.AllowedRoots.Add("/srv/workflow-data"));
builder.Services.AddWorkflowWorker(worker => worker.AddTransformSteps());
```

`AddTransformSteps` takes an optional key. With `AddTransformSteps("reports")` the options have the name `reports`, the
steps run as `reports/Transform/Parse` and so on, and a workflow calls
`context.CreateClient<ITransformSteps>("reports")`.

| Option | Default | Meaning |
|---|---|---|
| `AllowedRoots` | empty | Folders that files are read from and written to |
| `MaxInputBytes` | 1,048,576 | The largest input of a step |
| `MaxOutputBytes` | 262,144 | The largest result of a step |

The host does not start when a limit is zero or less, or when a root is not an absolute path.

## 2. Convert and reshape data

The source of `Parse` and `Convert` is a `FileContentV1`: `new FileContentV1(text, null)` for text, or
`new FileContentV1(null, path)` for a file. Exactly one of the two is set.

```csharp
ITransformSteps transform = context.CreateClient<ITransformSteps>();

TransformParseResultV1 orders = await transform.ParseV1Async(new TransformParseRequestV1(
    TransformFormat.Csv,
    new FileContentV1(null, "/srv/workflow-data/orders.csv")));

TransformMapResultV1 open = await transform.MapV1Async(new TransformMapRequestV1(
    orders.Value!,
    "[?status == 'open'].{id: id, total: total}"));

TransformFormatResultV1 written = await transform.FormatV1Async(new TransformFormatRequestV1(
    TransformFormat.Json,
    open.Value!,
    DestinationPath: "/srv/workflow-data/open-orders.json"));
```

| Step | Members of the request |
|---|---|
| `Parse` | `Format`, `Source`, `Csv`, `Select` |
| `Format` | `Format`, `Value`, `Csv`, `XmlRootName`, `Indented`, `DestinationPath` |
| `Convert` | `From`, `To`, `Source`, `Csv`, `XmlRootName`, `DestinationPath` |
| `Map` | `Input`, `Expression` |
| `Template` | `Template`, `Data`, `Escaping` |

- `Format`, `From` and `To` are `Csv`, `Xml` or `Json`.
- `Select`, `Expression` and the template placeholders are [JMESPath](https://jmespath.org/specification.html)
  expressions. `Parse` applies `Select` to the parsed value and returns what it gives.
- `Count` is the number of items of an array, 0 for `null` and 1 for any other value.
- Without `DestinationPath`, `Format` and `Convert` return the result in `Text`. With it they write a file and return
  `LocalPath`.
- `Indented` applies to XML and JSON. `Convert` writes without indentation.
- JSON input with the same member name twice in one object is refused, as are comments and trailing commas.

## 3. CSV

`Csv` is a `CsvOptionsV1`. `Convert` uses the same options for reading and for writing.

| Member | Default | Meaning |
|---|---|---|
| `Delimiter` | `,` | One character, not a quotation mark or a line break |
| `HasHeader` | `true` | The first row names the columns |
| `Trim` | `false` | Removes spaces and tabs around unquoted fields when reading |
| `EscapeFormulas` | `true` | Marks text that a spreadsheet could run as a formula when writing |

Reading gives an array with one object for each row, or one array for each row without a header. All values are text.
A header that names a column twice, and a row with another number of fields than the header, fail the step.

Writing takes an array of objects or an array of arrays, with text, numbers, booleans or `null` in the cells. The columns
of objects are all their member names in the order they first appear, and a missing member or `null` is an empty field.
Rows end with CRLF.

### Formula escaping

With `EscapeFormulas`, text that starts with `=`, `+`, `-`, `@`, one of their full-width forms, a tab or a line break is
written with an apostrophe in front, and a field that holds a comma, a semicolon or a tab is quoted whatever the
delimiter. This also applies to the header row: an XML attribute becomes a member `@name`, so its column header
is written as `'@name`.

Numbers and booleans are left as they are. Values that come from CSV or XML are text, so `-5` converted to CSV is written
as `'-5`. Reading a CSV file does not remove the apostrophe. Set `EscapeFormulas` to `false` only when no spreadsheet
opens the file or the data is trusted.

## 4. XML

| XML | JSON |
|---|---|
| The root element | The only member of an object |
| An attribute `name` | `@name` |
| Text beside attributes or child elements | `#text` |
| Elements of the same name in one parent | An array |

All values are text. An element that occurs once is not an array, so allow for both when the number can vary. Comments
and processing instructions are dropped, and the order between elements of different names is not kept.

A document type definition (`<!DOCTYPE ...>`) is refused and no external entity is resolved. Elements may be nested 32
deep.

Writing XML needs one root element:

- Give `XmlRootName`, or a value that is an object with one member which is not an array.
- An array below `XmlRootName` gives one `item` element for each item. CSV rows and JSON arrays need the name.
- Member names become element and attribute names, so a name such as a CSV header with a space fails the step.
- The XML has no XML declaration.

```csharp
TransformFormatResultV1 xml = await transform.ConvertV1Async(new TransformConvertRequestV1(
    TransformFormat.Csv,
    TransformFormat.Xml,
    new FileContentV1("id,total\n1,9.50\n", null),
    XmlRootName: "orders"));
// <orders><item><id>1</id><total>9.50</total></item></orders>
```

### XML to CSV

`Convert` turns XML into CSV only when the root element holds one repeated element and nothing else. Each occurrence is a
row, and one occurrence gives one row. Its attributes and child elements are the columns.

```xml
<orders>
  <order id="1"><total>9.50</total></order>
  <order id="2"><total>12.00</total></order>
</orders>
```

The step fails when the root has an attribute, a namespace declaration, text of its own, elements of a second name or no
child element. It also fails when a child of a row repeats or has attributes or elements of its own. To convert such a
document, pick the values with `Parse` and `Select`, then write them with `Format`. The `id` attribute above gives the
column header `'@id`, see [formula escaping](#formula-escaping).

## 5. Templates

A template is text with `{{ expression }}` placeholders, each a JMESPath expression over `Data`. There are no loops,
conditions or code, and an inserted value is not read as a template again.

```csharp
TransformTemplateResultV1 mail = await transform.TemplateV1Async(new TransformTemplateRequestV1(
    "<p>Hello {{ customer.name }}, order {{ id }} has shipped.</p>",
    order,
    TemplateEscaping.Html));
```

Text is inserted without quotes, other values as compact JSON, and a missing or `null` value as nothing. Write
`{{ '{{' }}` to get two opening braces in the result.

`Escaping` applies to the inserted values, not to the template.

| Escaping | Use for |
|---|---|
| `None` (default) | Plain text |
| `Html` | HTML text and quoted attribute values |
| `Json` | The inside of a JSON string, with the quotes in the template |
| `Url` | One component of a URL |

Do not use `None` to build markup, JSON or addresses from untrusted data. `Html` does not make a value safe in an unquoted
attribute, a script or a style. `Url` does not encode dots, so check a value that becomes a whole path segment.

## 6. Limits

A step that would pass a limit fails. It returns no partial result and leaves the destination file as it was.

| What | Limit |
|---|---|
| Source of `Parse` and `Convert` | `MaxInputBytes`, as UTF-8 bytes of the text or as the size of the file |
| `Input` of `Map`, `Data` of `Template` | `MaxInputBytes`, as compact JSON |
| `Template` text | `MaxInputBytes` |
| Value of `Parse` and `Map` | `MaxOutputBytes`, as compact JSON |
| Text or file of `Format`, `Convert` and `Template` | `MaxOutputBytes` |
| Depth of XML that is read | 32 elements |
| Depth of JSON values | 64 levels |
| CSV columns | 1,024 |
| Different placeholders in a template | 1,000 |

- A CSV header repeats in every row object. A table whose names and values come to more than eight times
  `MaxInputBytes` is refused, even when its text is below the limit.
- If you raise `MaxInputBytes`, the limits of the CSV reader still apply: 1,048,576 characters in a field, 4,194,304 in a
  row and 1,000,000 rows.
- Expressions run with the limits of the JMESPath engine: 8,192 characters, a depth of 64 and 1,000,000 work units for
  one evaluation. All placeholders of a template share those work units. Register `JmesPathOptions` with `AddJmesPath` to
  change the limits, see [the JSON engines](../json/index.md).
- Inputs and results are kept in the workflow history. For larger data, give the source as a file and write the result to
  a file, within the limits above.

## 7. Files

- A path is absolute and below one of `AllowedRoots`, also after symbolic links are followed. With no roots, every path
  is refused. A refused path fails the step before anything is read or written.
- CSV and JSON files hold UTF-8, with or without a byte order mark. An XML file is read in the encoding it declares.
  Files are written as UTF-8 without a byte order mark.
- `DestinationPath` replaces a file that exists. Its folder has to exist, and a folder or a configured root is refused.
  The new content goes to a temporary file first and is then moved into place, so a failed step leaves no partial file.
- On Unix only the owner can read or write the temporary file. The result gets the permissions of a new file, without any
  that the source file of `Convert` or the replaced file did not give.
- Files are local to the worker that runs the step. A later step finds them only on the same worker or on a shared volume.

## 8. Failures and retries

A refused input fails the step with a `StepFailureException`. The message does not quote the data, but it can name a
path.

The steps do not retry on their own. A workflow retry, such as `CreateRetryableClient`, runs a failed step again. It
retries refusals too, although the same input fails the same way, so use the `ShouldRetry` predicate of the
[retry policy](authoring-guide-retries-entities-and-registration.md) when that matters.

A worker that stops in the middle of a step can also run it a second time. Writing the same destination again is safe
because the file is replaced. Do not use the source file of `Convert` as its destination: a second run would read the
converted file.
