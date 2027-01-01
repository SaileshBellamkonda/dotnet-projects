// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode;

internal sealed record Note(string Text, int Count);

[LodeSerializable(typeof(Note))]
internal sealed partial class NoteContext : LodeSerializerContext;
