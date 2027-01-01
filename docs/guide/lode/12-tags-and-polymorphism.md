# Lode: tags and polymorphism

A tag is written `@name` or `@name(payload)`. Standard tags write typed values. User tags let a document say which of
several program types a value is. This chapter defines both, the registry that gives a user tag its meaning, the order
in which a reader picks a type and the rules for changing a registry. The syntax is in
[the grammar](03-grammar.md#4-values). The words MUST, MUST NOT, SHOULD and MAY in capitals have the meanings of
BCP 14. Examples are non-normative. Everything in this chapter is part of version 1.0.

## 1. Standard tags

A standard tag takes exactly one string argument and produces a typed value while the document is read. Where a literal
exists for that value, both give the same value and nothing records which spelling was used. `@decimal` can also give a
Number that no literal spells: `@decimal("1")` is a Number, while the literal `1` is an Integer. Standard tag names are
reserved, are matched exactly and never produce a tagged value; see [normalization](04-data-model.md#3-normalization).

| Tag | String format | Normalized value |
|---|---|---|
| `@duration` | that of the duration literal | Duration |
| `@datetime` | that of the timestamp literal | Timestamp |
| `@date` | that of the date literal | Date |
| `@time` | that of the time literal | Time |
| `@decimal` | a decimal integer, fraction or exponent form | Number |
| `@uuid` | see [the data model](04-data-model.md#3-normalization) | Uuid |
| `@ip` | see [the data model](04-data-model.md#3-normalization) | IpAddress |
| `@uri` | see [the data model](04-data-model.md#3-normalization) | Uri |
| `@hex` | an even number of hexadecimal digits, either case | Bytes |
| `@b64` | RFC 4648 section 4 base64 with padding | Bytes |
| `@f64` | see [the data model](04-data-model.md#3-normalization) | Float |

The literal forms are defined in [the lexical rules](02-lexical-rules.md). A missing argument or an argument that is not
a string is [`GBLD0303`](08-diagnostics.md#5-data-model). A string that does not have the format of the tag is
`GBLD0304`.

Each entry below has, in its comment, the canonical form of its value. For `@uuid`, `@ip`, `@uri` and `@f64` the
canonical form is the tag with its string argument. A writer writes a Number that has neither a fraction nor an exponent
as `@decimal("…")`, so that it is read back as a Number.

```lode
timeout: @duration("90min")                              // 1h30min
started: @datetime("2026-12-12T09:30:00.500+00:00")      // 2026-12-12T09:30:00.5Z
day: @date("2026-12-12")                                 // 2026-12-12
opens: @time("09:30:00.000")                             // 09:30:00
price: @decimal("1E+3")                                  // 1e3
count: @decimal("1")                                     // @decimal("1")
id: @uuid("6F1C2C4E-0A3B-4C55-9D52-1D1F0F6C9A11")        // @uuid("6f1c2c4e-0a3b-4c55-9d52-1d1f0f6c9a11")
host: @ip("2001:DB8:0:0:0:0:0:1")                        // @ip("2001:db8::1")
home: @uri("https://example.com/a")                      // @uri("https://example.com/a")
mask: @hex("0A")                                         // b"Cg=="
token: @b64("Cg==")                                      // b"Cg=="
ratio: @f64("inf")                                       // @f64("inf")
```

## 2. User tags

A tag that is not a standard tag is a user tag. Its name is one identifier or several joined by `.`, and it is
case-sensitive. It takes no payload or one payload, and reading a document gives a
[tagged value](04-data-model.md#5-tagged-values) that holds both.

When a program binds a tagged value to a registered type, the shape of that type decides which payload it takes:

| Type | Payload | Example |
|---|---|---|
| a type with named members (record) | a map | `@Circle({ r: 2.5 })` |
| a type that wraps one value (newtype) | that value | `@OrderId("A-17")` |
| a type without members (unit variant) | none | `@Off` |

A payload that does not fit the type, including any payload for a unit variant, is `GBLD0308`. `@Off` and `@Off(null)`
are different values, and `@Off(null)` has a payload. A type without members is a unit variant, so `@Empty({})` is
`GBLD0308` for such a type `Empty`.

```lode
shape: @Circle({ r: 2.5 })
order: @OrderId("A-17")
cache: @Off
```

## 3. The closed registry

A program gives user tags their meaning through a **closed registry**, declared on a base type. The registry is a list
of entries. Each entry names a derived type, the tag that writers emit for it and any read aliases, which are further
tags that readers accept (see [evolution](#6-evolution)). The registry MAY name one of its types as the default. A type
that has a registry is polymorphic.

- A registry is closed: it holds only the entries the program declares. A document cannot add to it, and a reader MUST
  NOT find types by searching the program or by loading a type that a document names.
- A tag is an alias. A syntax or binding path that selects a program type by its type name MUST NOT exist.
- Each derived type MUST be assignable to the base type.
- A derived type appears in at most one entry of a registry.
- A tag name appears at most once in a registry. Two registries MAY use the same name for different types.
- A standard tag name cannot be registered.

A registry that breaks one of these rules is an error in the program, which SHOULD be found when the program is built.
It is also such an error when a slot without a registry is declared with a unit type that no base registry holds.

A tag is registered for a slot (a place in the program that receives a value) when the registry of its declared type
holds the tag. A declared type without a registry has no registry of its own, so the tags registered for its slot are
the union of the names, read aliases included, under which the registries of all its base types hold exactly that type.

## 4. Resolution order

A reader that binds a value to a slot MUST pick its type by the first of these rules that applies:

1. The value has a tag. If the tag is registered for the slot, its type is used, even when the declared type differs.
   If the tag is not registered for the slot, the reader reports `GBLD0306`, or `GBLD0305` for an unknown tag under
   `RejectUnknownTags`.
2. The value has no tag and the declared type is concrete and has no registry. The declared type is used.
3. The value has no tag and the registry of the declared type names a default. The default is used.
4. Otherwise the reader reports `GBLD0307`.

Under rule 1, a tag that names the declared type of a slot without a registry is redundant and is accepted when a
base registry holds the type under that tag.

A reader MUST NOT infer a type from the members of a payload. The tag stands before the payload, so a reader knows the
type before it reads any member.

For a slot of type `Shape` whose registry holds `Circle` and `Rect` and names `Circle` as the default, both entries
below give a `Circle`, and `@Triangle({ a: 1 })` is `GBLD0306`:

```lode
first: @Circle({ r: 2.5 });
second: { r: 2.5 };
```

A tag is unknown when it is not a standard tag and no registry of the program holds it. A reader that keeps the document
model does not bind, so it keeps an unknown tag. With the
[`RejectUnknownTags`](05-profiles-and-safety.md#24-reader-options) option every reader, binding or not, reports
`GBLD0305` for an unknown tag, and `GBLD0306` is left for a known tag that is not registered for the slot.

## 5. Writer modes

A writer of program values has two modes for the tags of polymorphic slots.

| Mode | Rule | Use |
|---|---|---|
| Stable (default) | always writes the tag in a polymorphic slot | stored data and APIs |
| Minimal | leaves the tag out when the runtime type is the default type of the slot, except for a unit value or a payload that is itself a tagged value | documents edited by hand |

In both modes a writer writes the tag of a unit value in every slot, because a value without a tag and without a payload
cannot be written. For any other value in a slot whose declared type has no registry, a writer writes no tag. For a unit
value in such a slot it writes the emitted tag under which a base registry holds the type, and it MUST fail when no base
registry holds the type or when the base registries emit different tags for it. A writer MUST NOT leave out a tag unless
reading the result gives the same type and value. A writer MUST fail for a value whose runtime type the registry of a
polymorphic slot does not hold; it MUST NOT write a type name in place of a tag.

With the registry of the example in section 4, a `Circle` and a `Rect` are written in compact form as follows.

Stable:

```lode
first:@Circle({r:2.5});second:@Rect({w:2.5;h:3.5})
```

Minimal:

```lode
first:{r:2.5};second:@Rect({w:2.5;h:3.5})
```

## 6. Evolution

Stored documents outlive the program that wrote them, so a registry changes under these rules.

- **Namespaced tags.** A tag MAY be a dotted name such as `@acme.shapes.Circle`, so that types from different owners do
  not collide. The dots have no other meaning.
- **Adding a derived type** keeps every existing document valid. An older program that binds to the base type reports
  `GBLD0306` for the new tag (`GBLD0305` with `RejectUnknownTags`); one that keeps the document model keeps the value as
  tagged and can write it back. So a document written after the change can fail in an older typed reader: update the
  readers before the writers.
- **Renaming a tag.** Register the new name as the one that writers emit and keep the old name as a read alias. A reader
  accepts both, and a writer writes only the new name. Removing a read alias breaks documents that still use it.
- **Removing a type, or giving a tag to another type,** is a breaking change.
- **Changing or removing the default type** is a breaking change: an untagged value in an existing document then reads
  as another type, or not at all. A program SHOULD keep a committed record of its registries that its build checks, so
  that such a change cannot pass unnoticed.

## 7. Security

A document from an untrusted sender chooses which tags it uses. The closed registry limits what that choice can do:

- A tag MUST NOT select a type unless it is [registered for the slot](#3-the-closed-registry). No document can name an
  arbitrary program type, which rules out the class of attacks in which input picks the type to construct.
- Every registered type can be constructed from untrusted input, so a program SHOULD register only types for which that
  is safe.
- A tag payload counts towards [the depth limit](05-profiles-and-safety.md#2-limits), and the other limits apply to it
  as to any value.
- A tag declared in a schema type only constrains values. It does not register a program type.

See also [untrusted input](05-profiles-and-safety.md#3-untrusted-input).
