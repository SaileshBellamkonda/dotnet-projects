# Lode tagged values sample

Binds tagged values such as `@Circle({ r: 2.5 })` to a class hierarchy. The registry on `Shape` is closed: a document
selects only the types listed there. It shows a default type, a read alias, a newtype, a unit variant and both writer
modes.

`LodeRegistry.lode` records the registry and is committed. The build fails when it no longer matches the attributes;
after an intended change, rewrite it with `dotnet build -p:LodeUpdateRegistry=true`.

```bash
dotnet run --project samples/Lode/Polymorphism
```

Sample output:

```text
circle with radius 2.5
rectangle 4.5 by 3.5
rectangle 1.5 by 2.5
square with side 2.25
nothing
circle with radius 1.5
== written in Stable mode
title: "ground floor"
...
== unknown-tag.lode
unknown-tag.lode:5:3 GBLD0306 tag @Triangle is not registered for Shape
```
