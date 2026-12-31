# Lode: purpose and comparison

This chapter says what Lode is for, when not to use it, and how it differs from other formats. It is non-normative.

## 1. Goals

Lode is for configuration and data that people write and programs read, where all of these matter at once:

- values keep their type: durations, timestamps, dates, times, decimals, bytes, UUIDs, IP addresses and URIs;
- one of several shapes can be written and read back without guessing, with [tags](12-tags-and-polymorphism.md);
- a [schema with constraints](07-schema-and-constraints.md) is written in the same syntax as the data;
- reading an untrusted document is safe: the `data` [profile](05-profiles-and-safety.md) evaluates nothing, and every
  resource a document can use has a configurable [limit](05-profiles-and-safety.md#2-limits).

## 2. When to use something else

The plain alternative on .NET is JSON with comments, read by `System.Text.Json` with
`JsonSerializerOptions.ReadCommentHandling` set to `JsonCommentHandling.Skip` and
`JsonSerializerOptions.AllowTrailingCommas` set to `true`. By default a comment is an error. The alternative needs no
new package, but a standard JSON parser rejects such a file. Choose Lode only if you need typed values, polymorphism,
schema and constraints, and safe configuration in one syntax. If you need only some of these, the alternative is usually
the better choice.

Lode also does not try to win on these points:

- **Ubiquity**: JSON is read by far more software.
- **Constraint depth**: CUE is a constraint language with unification; Lode validates a document and fills in defaults.
- **Binary form**: MessagePack and CBOR are binary formats. Lode is text and has no binary form.

## 3. Comparison

Each cell below was checked against the format's own specification or documentation, listed in
[section 5](#5-sources). "Not assessed" means that the cell was not checked, not that the answer is no.

| Format | Comments | Layout by indentation | Bytes and time values | Schema or constraints in the language | Every JSON document is valid |
|---|---|---|---|---|---|
| JSON | no | no | neither | no | (is JSON) |
| JSON5 | yes | not assessed | not assessed | not assessed | yes |
| Hjson | yes | not assessed | not assessed | not assessed | not assessed |
| YAML 1.2 | yes | yes, in block style | no time type in the core schema; binary by a tag | not assessed | not assessed |
| TOML 1.0 | yes | no | date and time types; no byte type | not assessed | not assessed |
| CUE | yes | not assessed | byte literals | yes | yes |
| Pkl | yes | not assessed | a byte type and durations | yes, type constraints | not assessed |
| HCL | yes | not assessed | not assessed | the decoder takes a body schema | not assessed |
| KDL 2 | yes | not assessed | type annotations such as `date-time` and `base64` | not assessed | not assessed |
| Amazon Ion | yes, in text | no | blobs and timestamps | not assessed | not assessed |
| MessagePack | binary format | binary format | binary and timestamp types | not assessed | no, binary |
| CBOR | binary format | binary format | byte strings and date/time tags | not assessed | no, binary |
| Lode | yes | no | yes | yes | **no** |

A JSON document is not a Lode document, because Lode separates the entries of a map by a line ending or `;`, not by a
comma. A [transcoder](09-interop-and-canonical-form.md) converts JSON to Lode and back without losing data, apart from
the cases that chapter lists.

Two points that the table does not show:

- YAML decides the type of an unquoted value from its text, in its core schema, so `true` and `null` are not strings. In
  Lode an unquoted word is not a string, and a string is always quoted.
- Amazon Ion has both a text and a binary form that carry the same data. Lode has text only.

## 4. Other configuration languages

| Language | Summary | How Lode differs |
|---|---|---|
| Dhall | JSON with functions, types and imports; a total programming language | Lode has no user functions |
| Nickel | contracts validate data against a schema | Lode validates with types, not with functions |
| Jsonnet | a configuration language that extends JSON | Lode expressions are limited to the [full profile](06-expressions.md) |
| Starlark | a dialect of Python for configuration, without recursion or unbounded loops, indentation-based | Lode is data first and not indentation-sensitive |
| RON | a serialization format that looks like Rust syntax, for the Serde data model | Lode is not tied to one program language |
| NestedText | holds structured data with strings as the only scalar type | Lode values are typed |

## 5. Sources

- JSON: RFC 8259, <https://www.rfc-editor.org/rfc/rfc8259>
- JSON5: <https://spec.json5.org/>
- Hjson: <https://hjson.github.io/syntax.html>
- YAML 1.2.2: <https://yaml.org/spec/1.2.2/>
- TOML 1.0.0: <https://toml.io/en/v1.0.0>
- CUE: <https://cuelang.org/docs/reference/spec/> and <https://cuelang.org/docs/concept/configuration-use-case/>
- Pkl: <https://pkl-lang.org/main/current/language-reference/index.html>
- HCL: <https://github.com/hashicorp/hcl/blob/main/hclsyntax/spec.md> and
  <https://github.com/hashicorp/hcl/blob/main/spec.md>
- KDL 2: <https://github.com/kdl-org/kdl/blob/main/draft-marchan-kdl2.md>
- Amazon Ion: <https://amazon-ion.github.io/ion-docs/docs/spec.html>
- MessagePack: <https://github.com/msgpack/msgpack/blob/master/spec.md>
- CBOR: RFC 8949, <https://www.rfc-editor.org/rfc/rfc8949>
- Dhall: <https://dhall-lang.org/>
- Nickel: <https://nickel-lang.org/>
- Jsonnet: <https://jsonnet.org/>
- Starlark: <https://github.com/bazelbuild/starlark/blob/master/spec.md>
- RON: <https://docs.rs/ron/latest/ron/>
- NestedText: <https://nestedtext.org/en/stable/>
