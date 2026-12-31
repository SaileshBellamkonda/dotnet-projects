# Lode: design decisions

Why the language is the way it is. Each entry gives the decision, the reason and the alternative that was rejected. The
specification itself is in the guide chapters; an entry here adds no rule.

## C1. Text only

Lode has one textual form and no binary twin. The language exists to be written and reviewed by people, and a second
encoding would double the specification and the hostile-input surface.
Rejected: a binary form defined beside the text.

## C2. A line ending or a semicolon separates entries

A hand-written document has one entry per line and needs no punctuation, while the compact form stays on one line with
`;`. A line ending counts only after a complete entry, so a value may start on the line after its colon.
Rejected: `;` as the only separator, which puts punctuation on every line, and newlines as plain whitespace, which lets a
missing value swallow the next key.

## C3. One form of entry

An entry is `key: value`; labels and dotted keys are shorthand that a reader rewrites. One form keeps the reader, the
writer and the diagnostics simple.
Rejected: a separate `=` form for settings beside `:` for data.

## C4. A JSON document is not a Lode document

The syntax does not have to carry the quoting and comma rules of JSON. Exchange with JSON is a converter that loses nothing
for I-JSON input, except the two cases that
[the JSON mapping](../../guide/lode/09-interop-and-canonical-form.md#1-json-to-lode) names.
Rejected: a superset of JSON, which would keep commas between entries and two ways to write each structure.

## C5. Numbers keep their digits

A Number is the digits that were written, and the type it is bound to chooses `double` or `decimal`. Amounts therefore
survive a round trip.
Rejected: reading every number as binary floating point, and a suffix that marks decimals.

## C6. Equality follows the digits

`19.9` and `19.90` are different values, and so are `1` and `1.0`. Equality, hashing and the canonical form then agree
without choosing a precision.
Rejected: equality by numeric value, which needs a normalization that discards what was written.

## C7. Tags are the one way to write a typed value

Standard tags become typed values when they are read, and literals are shorthand for them, so a new type needs no new
grammar.
Rejected: a literal syntax for every type, and typing strings by their shape.

## C8. A closed registry decides what a tag selects

A tag is an alias in a registry that the program declares on a base type. Input cannot name a program type.
Rejected: type names in the document, which let input choose what to construct, and inferring a type from the members of
a map, which makes adding a member a breaking change.

## C9. Two profiles over one grammar

The `data` profile evaluates nothing, and the `full` profile adds expressions, references, imports and types without
changing the meaning of a data document. Request bodies are read as data.
Rejected: one language in which any document can compute, which makes every input a program.

## C10. Evaluation always ends

There are no user functions and no recursion, and every operation is charged against limits.
Rejected: a general expression language with a time limit as the only bound.

## C11. Interpolation only in marked strings

Only `t"…"` interpolates, so a plain string means the same in both profiles.
Rejected: interpolation in every quoted string.

## C12. A schema validates and fills defaults

A type checks a value and supplies missing fields; it does not merge or unify documents. The result of validation is easy
to predict from the two inputs.
Rejected: a lattice in which types and values unify.

## C13. A minor version only adds

A document without a header is version 1.0 for good, and a later minor never changes what a valid document means. A new
major may.
Rejected: treating a missing header as the newest version the reader knows.

## C14. References are resolved by the program

A reader records `%schema` and resolves nothing by itself; a resolver with an allow-list is something the program sets up,
and a request body never chooses its schema.
Rejected: loading what a document names, which turns every document into an outbound request and a file read.

## C15. Limits are mandatory

Every reader bounds size, depth, counts and work, and a program can only change the values.
Rejected: limits that a program has to switch on.

## C16. Errors are coded and stop the reader

Each problem has a stable `GBLDnnnn` code with a position, and a reader stops at its first error. A validator goes on and
reports every violation, because its input is already well formed.
Rejected: recovery and many errors from the reader, whose later reports depend on guesses.

## C17. No structural inference and no unification in version 1.0

Both can be added in a later version without changing a valid document, while removing them could not.
Rejected: shipping them early.

## C18. The core has no dependency and no reflection

The reader, writer and model reference no package and use no reflection, and metadata comes from a source generator, so
a program can be trimmed and published as native AOT.
Rejected: reflection-based binding, which trimming breaks.
