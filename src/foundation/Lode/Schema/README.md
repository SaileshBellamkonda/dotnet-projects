# GoldBull.Lode.Schema

Schema validation for Lode: a schema is a Lode document of `type` declarations. A value is checked against one type,
defaults are filled in and every violation is reported. Schemas and documents are treated as hostile input, and limits
bound the work. It has no package dependencies.

The language is specified in the [Lode guide](https://saileshbellamkonda.github.io/dotnet-projects/lode/07-schema-and-constraints.html).

## Install

```sh
dotnet add package GoldBull.Lode.Schema
```
