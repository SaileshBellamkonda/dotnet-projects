# GoldBull.Lode.Expressions

The evaluator of the full profile of Lode: expressions, references, `let`, `import`, interpolation, spread and host
functions. Evaluation always ends, and limits bound its work. It has no package dependencies.

The language is specified in the [Lode guide](https://saileshbellamkonda.github.io/dotnet-projects/lode/06-expressions.html).

## Install

```sh
dotnet add package GoldBull.Lode.Expressions
```

Only a program that trusts the author of a document should evaluate it: a registered host function or import resolver is
open to every document that is evaluated.
