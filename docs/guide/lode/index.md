# Lode: typed configuration and data text

> **Scope**: These pages are the specification of the Lode language (`GoldBull.Lode`): its syntax, data model, profiles,
> expressions, schema and constraints, diagnostics, canonical form, HTTP and .NET binding, and conformance levels. They
> say what a document means and what a reader reports. No package has been released yet. Contributor material, such as
> the test vectors and design decisions, is under `docs/dev/lode/`.

Lode is a text format for configuration and data. It has typed values (durations, timestamps, bytes, decimals), tagged
values for polymorphic data, comments, and a schema with constraints in the same syntax. A document is data by default;
expressions are only read in the full profile. Files use the extension `.lode` and the media type
`application/vnd.goldbull.lode`. A Lode document is text; there is no binary form.

## A quick tour

Entries are written one per line, or separated by `;`. A block writes a map without the colon, and a dotted key writes
a nested one:

```lode
listen { host: "0.0.0.0"; port: 8080 }
log.level: "info"
"content type": "text/plain"
```

Values have types. A duration or a byte string is not a string that the program has to parse:

```lode
timeout: 1h30min
poll: 250ms
half: 0.5min
```

```lode
token: b"SGVsbG8="
magic: x"cafe01"
```

A tag names the type of a value, so a reader can tell shapes apart:

```lode
shape: @Circle({ r: 2.5 })
unit: @Empty
```

The compact canonical form of a document is one line:

```lode
name:"api";listen:{host:"0.0.0.0";port:8080};tags:["a","b"]
```

In the full profile, a document can derive values from other values:

```lode
%profile full

let base-port: 8000
replicas: 3
listen {
  host: "0.0.0.0"
  port: (base-port + replicas)
}
url: t"http://${listen.host}:${listen.port}/"
```

A schema is written in the same syntax and validates a document:

```lode
%lode 1

type Env: "dev" | "staging" | "prod"

type Listen: {
  host: string = "127.0.0.1"
  port: int & 1..65535
}

type Config: {
  name: string & len(1..64)
  env: Env = "dev"
  replicas: int & 1..50 = 1
  timeout: duration & 1s..5min = 30s
  started?: datetime
  listen: Listen
  tags: list<string & =~"^[a-z-]+$">
}
where (env != "prod" || replicas >= 2)
```

A complete worked example, from data to expressions, is in [the sample](sample.md).

## Chapters

- [1. Purpose and comparison](01-purpose-and-comparison.md)
- [2. Lexical rules](02-lexical-rules.md)
- [3. Grammar](03-grammar.md)
- [4. Data model](04-data-model.md)
- [5. Profiles and safety](05-profiles-and-safety.md)
- [6. Expressions](06-expressions.md)
- [7. Schema and constraints](07-schema-and-constraints.md)
- [8. Diagnostics](08-diagnostics.md)
- [9. Interoperability and canonical form](09-interop-and-canonical-form.md)
- [10. HTTP and ASP.NET Core](10-http-and-aspnetcore.md)
- [11. .NET binding and native AOT](11-dotnet-binding-and-aot.md)
- [12. Tags and polymorphism](12-tags-and-polymorphism.md)
- [13. Conformance levels and versions](13-conformance-levels.md)
- [Sample](sample.md)

The grammar as one file is `docs/guide/lode/lode.abnf`.
