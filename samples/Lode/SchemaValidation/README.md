# Lode schema validation sample

Validates documents against `order.schema.lode`, a schema written in Lode: ranges, lengths, a pattern, a union of
literals, defaults and `where` rules that compare fields. Every violation is reported, not only the first. A `where`
rule runs only when the fields of its value passed, which is why the field errors and the rule errors are in two files.
A valid document comes back with the defaults filled in.

```bash
dotnet run --project samples/Lode/SchemaValidation
```

Sample output:

```text
== good.lode
id: "A-000001"
...
currency: "EUR"
express: false
== bad-fields.lode
bad-fields.lode:3:5 GBLD0504 id: length 3 is outside 8
bad-fields.lode:4:11 GBLD0508 currency: value matches none of EUR | USD | GBP
...
== bad-rules.lode
bad-rules.lode:4:1 GBLD0507 rule failed: (deliveryDate >= orderDate)
bad-rules.lode:4:1 GBLD0507 rule failed: (!express || len(lines) <= 2)
bad-rules.lode:9:3 GBLD0507 lines[0]: rule failed: (quantity * unitPrice <= 5000)
```
