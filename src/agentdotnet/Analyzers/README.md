# GoldBull.AgentDotNet.Analyzers

Roslyn analyzers that check the effects, ownership and refinement types that C# code declares, and how it uses
concurrent tasks.

This package is in development. `GBAG001` reports a member with an `[Effects]` declaration, its own or that of a
containing type, that directly reads the clock or uses randomness without listing it. Code without a declaration is not
checked and calls are not followed, so a quiet build proves nothing about what code does.
