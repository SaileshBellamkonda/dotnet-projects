# GoldBull.Lode.Schema

Schema validation for Lode: a schema is a Lode document of `type` declarations. A value is checked against one type,
defaults are filled in and every violation is reported. Schemas and documents are treated as hostile input, and limits
bound the work. It has no package dependencies.

The language is specified in the [Lode guide](https://saileshbellamkonda.github.io/dotnet-projects/lode/07-schema-and-constraints.html).

## Schema resolvers

A schema that a program loads itself needs no resolver. For a document that names its schema with `%schema`,
`LodeSchema.ValidateReferencedAsync` loads it through an `ILodeSchemaResolver`; none is registered by default, and a
request body is never validated that way.

- `FileSchemaResolver` reads files below the folders that it is given, also through links that stay in them.
- `HttpSchemaResolver` asks allowed hosts over `https`. It connects only to public addresses, unless the list names the
  address itself.

## Install

```sh
dotnet add package GoldBull.Lode.Schema
```
