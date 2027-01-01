// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Workspace;

/// <summary>
/// A place in a source file.
/// </summary>
/// <param name="File">The full path of the file.</param>
/// <param name="Line">The line, starting at one.</param>
/// <param name="Column">The column, starting at one.</param>
public sealed record SymbolLocation(string File, int Line, int Column);

/// <summary>
/// A declared type or member.
/// </summary>
/// <param name="Id">The id that picks this symbol: the assembly name, <c>|</c> and the documentation comment id.</param>
/// <param name="Name">The name with its containing types and parameters, for display.</param>
/// <param name="Kind">The kind, such as <c>Method</c> or <c>NamedType</c>.</param>
/// <param name="Declarations">Where the symbol is declared, ordered by file and position.</param>
public sealed record FoundSymbol(string Id, string Name, string Kind, IReadOnlyList<SymbolLocation> Declarations);

/// <summary>
/// The symbols that a name stands for.
/// </summary>
/// <param name="Symbols">The matches, ordered by id.</param>
/// <param name="OmittedCount">How many matches were left out to keep the list short.</param>
/// <param name="IsComplete">
/// <see langword="false"/> when the solution was not loaded whole, so that there may be more.
/// </param>
public sealed record SymbolMatches(IReadOnlyList<FoundSymbol> Symbols, int OmittedCount, bool IsComplete);

/// <summary>
/// Where a symbol is used, calls through interfaces and base members included.
/// </summary>
/// <param name="References">The uses, ordered by file and position.</param>
/// <param name="OmittedCount">How many uses were left out to keep the list short.</param>
/// <param name="IsComplete">
/// <see langword="false"/> when the solution was not loaded whole, so that an empty list does not say there is no use.
/// </param>
public sealed record SymbolReferences(IReadOnlyList<SymbolLocation> References, int OmittedCount, bool IsComplete);
