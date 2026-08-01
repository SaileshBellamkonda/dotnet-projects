// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.Text;

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// A source position that compares by value, so a diagnostic can travel through the incremental pipeline without holding a
/// <see cref="SyntaxTree"/>.
/// </summary>
internal sealed record LocationInfo(string FilePath, TextSpan TextSpan, LinePositionSpan LineSpan)
{
	public static LocationInfo? From(Location? location)
	{
		if (location is null || location.Kind == LocationKind.None)
		{
			return null;
		}

		FileLinePositionSpan lineSpan = location.GetLineSpan();

		return new LocationInfo(lineSpan.Path, location.SourceSpan, lineSpan.Span);
	}

	/// <summary>
	/// Turns the position back into a <see cref="Location"/>, in the matching syntax tree when there is one so that
	/// <c>#pragma warning disable</c> works for diagnostics reported in C# source.
	/// </summary>
	public Location ToLocation(IReadOnlyDictionary<string, SyntaxTree> treesByPath)
	{
		if (treesByPath.TryGetValue(FilePath, out SyntaxTree? tree) && TextSpan.End <= tree.Length)
		{
			return Location.Create(tree, TextSpan);
		}

		return Location.Create(FilePath, TextSpan, LineSpan);
	}
}

/// <summary>
/// A diagnostic that compares by value.
/// </summary>
internal sealed record DiagnosticInfo(DiagnosticDescriptor Descriptor, LocationInfo? Location, EquatableArray<string> Arguments)
{
	public static DiagnosticInfo Create(DiagnosticDescriptor descriptor, Location? location, params string[] arguments)
		=> new(descriptor, LocationInfo.From(location), new EquatableArray<string>(arguments));

	public static DiagnosticInfo Create(DiagnosticDescriptor descriptor, LocationInfo? location, params string[] arguments)
		=> new(descriptor, location, new EquatableArray<string>(arguments));

	public Diagnostic ToDiagnostic(IReadOnlyDictionary<string, SyntaxTree> treesByPath)
	{
		Location? location = Location?.ToLocation(treesByPath);
		object?[] messageArguments = [.. Arguments];

		return Diagnostic.Create(Descriptor, location, messageArguments);
	}
}
